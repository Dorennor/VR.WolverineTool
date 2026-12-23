using System.Text;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Services.Device
{
    /// <summary>
    /// Talks to the controller in both modes: the commands are the same, only the transport differs (docs/pc-mode-protocol.md,
    /// docs/xbox-mode-protocol.md). Safety rules: commands run one at a time, a slot read counts only when two consecutive valid reads
    /// agree, and a write counts only when reading the slot back matches. Only profile settings are ever written
    /// (<see cref="RazerCommands.Writable"/>).
    /// </summary>
    public partial class ControllerSession : IControllerSession, ICalibrationDevice, IPollingDevice
    {
        public static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromMilliseconds(300);

        private const int MaxReadAttempts = 5;
        private const int MaxWriteAttempts = 2;
        private const byte NormalLayer = 0;
        private const byte LastMotor = 8;
        private const byte SpectrumEffect = 0x03;
        private const byte NoEffect = 0x00;
        private const byte CustomColorMode = 1;
        private const int PresetColorCount = 8;
        private const byte LeftId = 1;
        private const byte RightId = 2;
        private const byte FirstMotor = 5;
        private const byte LightingRegion = 0;
        private const byte StaticEffect = 0x0D;
        private const int NameBytes = 64;
        private const int NameHeaderBytes = 5;

        private readonly IRazerTransport transport;
        private readonly RazerProtocol protocol;
        private readonly IAppLog log;
        private readonly TimeSpan retryDelay;
        private readonly object gate = new();
        private string id = string.Empty;

        /// <summary>Connected through the HyperSpeed dongle (from the last info read): no 1000 Hz there.</summary>
        private bool onDongle;

        private (ConnectionPath Path, string? DongleFirmware)? connectionPath;

        private bool disposed;

        public ControllerSession(IRazerTransport transport, IAppLog log)
            : this(transport, log, ControllerMode.Pc, TimeSpan.FromMilliseconds(15), DefaultRetryDelay)
        {
        }

        /// <summary>Tests pass zero delays.</summary>
        public ControllerSession(IRazerTransport transport, IAppLog log, ControllerMode mode, TimeSpan pollDelay, TimeSpan retryDelay, IForegroundGate? gate = null)
        {
            this.Mode = mode;
            this.transport = transport;
            this.protocol = new RazerProtocol(transport, pollDelay, gate);
            this.log = log;
            this.retryDelay = retryDelay;
        }

        /// <summary>The serial number.</summary>
        public string Id
        {
            get
            {
                if (this.id.Length == 0)
                    this.id = this.Locked(this.ReadSerial);

                return this.id;
            }
        }

        public ControllerMode Mode { get; }

        public bool NeedsForeground => this.Mode == ControllerMode.Xbox;

        public bool CanWrite => true;

        public Task<HealthCheckResult> HealthCheckAsync()
        {
            return Task.Run(() => this.Locked(this.HealthCheck));
        }

        public Task<DeviceInfo> ReadInfoAsync()
        {
            return Task.Run(() => this.Locked(this.ReadInfo));
        }

        public Task<SlotRead> ReadSlotAsync(int slot)
        {
            return Task.Run(() => this.Locked(() => this.ReadSlotStable(slot)));
        }

        public Task<List<string>> WriteSlotAsync(int slot, Profile profile, IList<uint> customColorsBgr, IProgress<string>? progress = null)
        {
            return Task.Run(() => this.Locked(() => this.WriteSlotVerified(slot, profile, customColorsBgr, progress)));
        }

        public Task<int?> ReadGlobalPollingAsync()
        {
            return Task.Run(() => this.Locked(this.ReadGlobalPolling));
        }

        public Task<bool> WriteGlobalPollingAsync(int hz)
        {
            return Task.Run(() => this.Locked(() =>
            {
                var ok = this.Set(RazerCommands.SetPollingRate, PollingRates.ToCode(hz));
                var readBack = this.ReadGlobalPolling();
                this.log.Write($"global polling write {hz} Hz -> {ok}; read back {readBack}");

                return ok && readBack == hz;
            }));
        }

        public Task SyncProfilePollingAsync(IReadOnlyList<int> slots)
        {
            return Task.Run(() => this.Locked(() =>
            {
                foreach (var slot in slots)
                    this.WriteProfilePolling((byte)slot, PollingRates.Global);

                return true;
            }));
        }

        public Task<int?> ReadActiveSlotAsync()
        {
            return Task.Run(() => this.Locked<int?>(() =>
            {
                // Asked every few seconds, so neither logged nor retried.
                if (this.protocol.Get(RazerCommands.ActiveProfile) is { Ok: true, Data: [>= 1 and <= Catalog.SlotCount, ..] } reply)
                    return reply.Data[0];

                return null;
            }));
        }

        public Task<bool> SetActiveSlotAsync(int slot)
        {
            return Task.Run(() => this.Locked(() => this.SetActiveSlot(slot)));
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (this.disposed)
                return;

            if (disposing)
            {
                // First: an action waiting for the foreground would hold the lock.
                this.protocol.Stop();

                lock (this.gate)
                    this.transport.Dispose();
            }

            this.disposed = true;
        }

        private static byte Flag(bool value)
        {
            if (value)
                return 1;

            return 0;
        }

        private static int Percent(byte value)
        {
            return (int)Math.Round(value * 100 / 255.0);
        }

        /// <summary>UTF-16LE text, zero-terminated.</summary>
        private static string DecodeName(ReadOnlySpan<byte> text)
        {
            var length = 0;

            while (length + 1 < text.Length && (text[length] != 0 || text[length + 1] != 0))
                length += 2;

            return Encoding.Unicode.GetString(text[..length]);
        }

        /// <summary>
        /// Name bytes in one packet (whole UTF-16 characters): 64 in PC mode, 44 in Xbox mode. Always a single packet: the
        /// firmware ignores the offset and answers with the start of the name again (seen 2026-12-23).
        /// </summary>
        private int NameBlock => Math.Min(NameBytes, (this.transport.MaxData - NameHeaderBytes) / 2 * 2);

        private T Locked<T>(Func<T> action)
        {
            lock (this.gate)
            {
                ObjectDisposedException.ThrowIf(this.disposed, this);

                return action();
            }
        }

        /// <summary>The reply data, or null (logged) when the controller refused or didn't answer.</summary>
        private byte[]? Get(RazerCommand command, params byte[] arguments)
        {
            var response = this.protocol.Get(command, arguments);

            if (response == null)
            {
                this.log.Write($"! {command} ({string.Join(" ", arguments.Select(a => a.ToString("X2")))}): no answer");

                return null;
            }

            if (this.log.Verbose)
                this.log.Write($"  · {command} ({string.Join(" ", arguments.Select(a => a.ToString("X2")))}) -> {response.StatusText} {Convert.ToHexString(response.Data)}");

            if (!response.Ok)
            {
                this.log.Write($"! {command}: {response.StatusText}");

                return null;
            }

            return response.Data;
        }

        private string ReadSerial()
        {
            var data = this.Get(RazerCommands.Serial);

            if (data == null)
                return string.Empty;

            return Encoding.ASCII.GetString(data).TrimEnd('\0', ' ');
        }

        private DeviceInfo ReadInfo()
        {
            if (this.id.Length == 0)
                this.id = this.ReadSerial();

            var firmware = FirmwareVersion.Zero;

            // Major, minor: 02 04 = 2.4.0.0.
            if (this.Get(RazerCommands.Firmware) is { Length: >= 2 } version)
                firmware = $"{version[0]}.{version[1]}.0.0";

            var battery = -1;

            if (this.Get(RazerCommands.BatteryLevel) is { Length: >= 2 } level)
                battery = Percent(level[1]);

            var charging = BatteryText.Unknown;

            if (this.Get(RazerCommands.ChargingStatus) is { Length: >= 2 } status)
                charging = status[1];

            var active = -1;

            if (this.Get(RazerCommands.ActiveProfile) is { Length: >= 1 } profile)
                active = profile[0];

            var (path, dock) = this.ReadConnectionPath(firmware != FirmwareVersion.Zero);
            this.onDongle = path == ConnectionPath.Dongle;

            return new DeviceInfo(this.id, this.ReadControllerName(), firmware, battery, active, Path: path, DongleFirmware: dock, Mode: this.Mode, Serial: this.id, Charging: charging);
        }

        /// <summary>
        /// The cable and the dongle have the same USB id; the dongle firmware query tells them apart. PC mode: only the dongle
        /// answers it. Xbox mode: the cable answers "not supported", through the dongle nothing comes back (seen 2026-12-23),
        /// which takes 1.5 s to find out, so it is asked once per session: changing the path always opens a new one.
        /// </summary>
        private (ConnectionPath Path, string? DongleFirmware) ReadConnectionPath(bool controllerAnswers)
        {
            // Silence says something only when the other questions are answered.
            if (!controllerAnswers)
                return (ConnectionPath.Unknown, null);

            if (this.connectionPath is { } known)
                return known;

            var reply = this.protocol.Get(RazerCommands.DockExtendedFirmware);
            (ConnectionPath, string?) result = (ConnectionPath.Cable, null);

            if (reply is { Ok: true, Data.Length: >= 4 } && reply.Data.Any(b => b != 0))
                result = (ConnectionPath.Dongle, string.Join(".", reply.Data.Take(4)));
            else if (reply == null && this.Mode == ControllerMode.Xbox)
                result = (ConnectionPath.Dongle, null);

            this.connectionPath = result;

            return result;
        }

        private HealthCheckResult HealthCheck()
        {
            var info = this.ReadInfo();

            if (info.Firmware == FirmwareVersion.Zero)
                return new HealthCheckResult(false, info, Loc.T("R.FwZero"));

            var ids = this.Get(RazerCommands.ProfileIdList);

            if (ids == null || ids.Length < 1 + Catalog.SlotCount || ids[0] != Catalog.SlotCount)
                return new HealthCheckResult(false, info, Loc.T("R.PcProfiles"));

            if (info.ActiveSlot is < 1 or > Catalog.SlotCount)
                return new HealthCheckResult(false, info, Loc.F("R.PcActiveSlot", info.ActiveSlot));

            for (var slot = 1; slot <= Catalog.SlotCount; slot++)
            {
                var first = this.ReadName(slot);
                var second = this.ReadName(slot);

                if (first != second)
                    return new HealthCheckResult(false, info, Loc.F("R.SlotUnstable", slot, first, second));

                if (string.IsNullOrEmpty(first))
                    return new HealthCheckResult(false, info, Loc.F("R.SlotEmpty", slot));
            }

            return new HealthCheckResult(true, info, string.Empty);
        }

        /// <summary>
        /// The slot's own rate, as Synapse sets it for this controller (its "isObm.pollingRate" option). Global = the
        /// controller-wide rate, so the slot follows it whichever of the two the firmware uses. Nothing on the dongle: it
        /// reports 250 Hz for everything there and 1000 Hz can't work.
        /// </summary>
        private void WriteProfilePolling(byte profileId, int hz)
        {
            if (this.onDongle)
                return;

            if (hz == PollingRates.Global && this.ReadGlobalPolling() is int global)
                hz = global;

            if (hz != PollingRates.Global)
                this.Set(RazerCommands.SetProfilePollingRate, profileId, PollingRates.ToCode(hz));
        }

        private int? ReadGlobalPolling()
        {
            var data = this.Get(RazerCommands.PollingRate);

            if (data == null)
                return null;

            return PollingRates.ToHz(data[0]);
        }

        private string? ReadName(int slot)
        {
            var data = this.Get(RazerCommands.ProfileName, (byte)slot, 0, 0, 0, NameBytes);

            // Profile, offset (2), size (2), then the text.
            if (data == null || data.Length < NameHeaderBytes)
                return null;

            return DecodeName(data.AsSpan(NameHeaderBytes, Math.Min(data.Length - NameHeaderBytes, this.NameBlock)));
        }

        private SlotRead ReadSlotStable(int slot)
        {
            SlotReadAttempt? previous = null;
            List<string> lastProblems = [];

            for (var attempt = 1; attempt <= MaxReadAttempts; attempt++)
            {
                var read = this.ReadSlotOnce(slot);

                if (read.Problems.Count > 0)
                {
                    lastProblems = read.Problems;
                    this.log.Write($"slot {slot} read #{attempt}: invalid ({string.Join("; ", read.Problems)})");
                    previous = null;
                    Thread.Sleep(this.retryDelay);

                    continue;
                }

                if (previous != null && previous.Name == read.Name && previous.Settings.DiffOnDevice(read.Settings).Count == 0)
                {
                    read.Settings.Name = read.Name!;

                    return new SlotRead(slot, read.Name, read.Settings, []);
                }

                if (previous != null)
                    this.log.Write($"slot {slot} read #{attempt}: differs from previous read, retrying");

                previous = read;
            }

            if (lastProblems.Count == 0)
                lastProblems = ["reads did not stabilize"];

            return new SlotRead(slot, previous?.Name, null, lastProblems);
        }

        private SlotReadAttempt ReadSlotOnce(int slot)
        {
            var problems = new List<string>();
            var profileId = (byte)slot;
            var name = this.ReadName(slot);

            if (string.IsNullOrWhiteSpace(name))
                problems.Add("empty name");

            var profile = new Profile { Name = name ?? string.Empty, Source = $"controller slot {slot}" };

            this.ReadMappings(profile, profileId, problems);
            this.ReadClutch(profile, profileId, problems);
            this.ReadSticks(profile, profileId, problems);
            this.ReadTrigger(profile.LeftTrigger, profileId, LeftId, problems);
            this.ReadTrigger(profile.RightTrigger, profileId, RightId, problems);

            if (this.Need(RazerCommands.VibrationScaling, problems, profileId, FirstMotor) is { } vibration)
                profile.VibrationLevel = (int)Math.Round(vibration[2] * 6 / 100.0);

            if (this.Need(RazerCommands.IgnoreDiagonals, problems, profileId) is { } diagonals)
                profile.IgnoreDiagonals = diagonals[1] != 0;

            // Not per profile: one timer for the controller, little-endian seconds.
            var sleepSeconds = 0;

            if (this.Need(RazerCommands.TimeToSleep, problems) is { } sleep)
                sleepSeconds = sleep[0] | (sleep[1] << 8);

            profile.SleepMinutes = sleepSeconds / 60;

            // On the dongle the controller reports 250 Hz for everything: not the slot's own setting, so not compared.
            if (this.Need(RazerCommands.ProfilePollingRate, problems, profileId) is { } polling && !this.onDongle)
                profile.PollingHz = PollingRates.ToHz(polling[1]) ?? PollingRates.Global;

            this.ReadLighting(profile.Lighting, profileId, problems);

            if (profile.DeadzoneLeft == 0 && profile.DeadzoneRight == 0 && sleepSeconds == 0)
                problems.Add("deadzones and sleep timer = 0");

            profile.HookChildren();

            return new SlotReadAttempt(name, profile, problems);
        }

        /// <summary>Like <see cref="Get"/>, but a missing or short reply is a problem of this read.</summary>
        private byte[]? Need(RazerCommand command, List<string> problems, params byte[] arguments)
        {
            var data = this.Get(command, arguments);

            if (data == null || data.Length < command.Size)
            {
                problems.Add($"{command} failed");

                return null;
            }

            return data;
        }

        private void ReadMappings(Profile profile, byte profileId, List<string> problems)
        {
            foreach (var entry in profile.Mapping)
            {
                var data = this.Need(RazerCommands.ButtonAssignment, problems, profileId, PcMapping.ButtonId(entry.Button), 0);

                if (data == null)
                    continue;

                if (PcMapping.Decode(data, entry) is { } problem)
                    problems.Add($"{entry.Button}: {problem}");
            }
        }

        /// <summary>The controller stores 0..100 per stick, profiles 0..10 like Razer's apps.</summary>
        private void ReadClutch(Profile profile, byte profileId, List<string> problems)
        {
            if (this.Need(RazerCommands.ClutchSensitivity, problems, profileId, LeftId) is { } left)
                profile.ClutchLeft = (int)Math.Round(left[2] / 10.0);

            if (this.Need(RazerCommands.ClutchSensitivity, problems, profileId, RightId) is { } right)
                profile.ClutchRight = (int)Math.Round(right[2] / 10.0);
        }

        private void ReadSticks(Profile profile, byte profileId, List<string> problems)
        {
            // Profile, stick, deadzone (2, big-endian), soft bumper (2), delta threshold (2), prevent double deadzone.
            if (this.Need(RazerCommands.Deadzone, problems, profileId, LeftId) is { } left)
            {
                profile.DeadzoneLeft = (left[2] << 8) | left[3];
                profile.PreventDoubleDeadzone = left[8] != 0;
            }

            if (this.Need(RazerCommands.Deadzone, problems, profileId, RightId) is { } right)
            {
                profile.DeadzoneRight = (right[2] << 8) | right[3];
                profile.PreventDoubleDeadzone |= right[8] != 0;
            }

            // Per stick on the controller; the profile keeps one value like Razer's apps.
            if (this.Need(RazerCommands.Circularity, problems, profileId, LeftId) is { } circularity)
            {
                if (circularity[2] == 0)
                    profile.Circularity = "standard";
                else
                    profile.Circularity = "circular";
            }
        }

        private void ReadTrigger(TriggerSettings trigger, byte profileId, byte triggerId, List<string> problems)
        {
            if (this.Need(RazerCommands.TriggerMode, problems, profileId, triggerId) is { } mode)
            {
                if (mode[2] == 0)
                    trigger.Mode = "analog";
                else
                    trigger.Mode = "digital";
            }

            if (this.Need(RazerCommands.TriggerRange, problems, profileId, triggerId) is { } range)
            {
                trigger.RangeFrom = range[2];
                trigger.RangeTo = range[3];

                if (range[2] == 0 && range[3] == 0)
                    problems.Add($"trigger {triggerId}: range 0-0");
            }

            if (this.Need(RazerCommands.DigitalTrigger, problems, profileId, triggerId) is { } digital)
            {
                trigger.ActuationPoint = digital[2];
                trigger.RapidTrigger = digital[3] != 0;
            }
        }

        /// <summary>
        /// Effect 0x0D = static color: profile, region, effect, color index (0-7 preset, 8-15 custom), mode, color count,
        /// custom colors; 0x03 = spectrum (speed in byte 4); 0x00 = none. Other effect ids are kept as unknown (never
        /// written back).
        /// </summary>
        private void ReadLighting(Lighting lighting, byte profileId, List<string> problems)
        {
            if (this.Need(RazerCommands.ChromaBrightness, problems, profileId, LightingRegion) is { } brightness)
                lighting.Brightness = Percent(brightness[2]);

            var effect = this.Get(RazerCommands.ChromaEffect, profileId, LightingRegion);

            if (effect is { Length: >= 5 } && effect[2] == SpectrumEffect)
            {
                lighting.Effect = "spectrum";
                lighting.Speed = effect[4];

                return;
            }

            if (effect is { Length: >= 3 } && effect[2] == NoEffect)
            {
                lighting.Effect = "none";

                return;
            }

            // The color index only comes back when asked for in Synapse's way (effect, 0, mode 1).
            var detail = this.Get(RazerCommands.ChromaEffect, profileId, LightingRegion, StaticEffect, 0, CustomColorMode);

            if (effect is not { Length: >= 3 } || effect[2] != StaticEffect || detail is not { Length: >= 5 } || detail[2] != StaticEffect)
            {
                lighting.Effect = Lighting.Unknown;

                return;
            }

            lighting.Effect = "static";
            var index = (int)detail[3];

            if (index > 7)
            {
                lighting.StaticMode = 1;
                lighting.StaticIndex = index - 8;
            }
            else
            {
                lighting.StaticMode = 0;
                lighting.StaticIndex = index;
            }
        }

        private bool SetActiveSlot(int slot)
        {
            this.Set(RazerCommands.SetActiveProfile, (byte)slot);
            var active = this.Get(RazerCommands.ActiveProfile);

            return active is { Length: >= 1 } && active[0] == slot;
        }

        /// <summary>True when the controller accepted the write (failures are logged; the read-back decides).</summary>
        private bool Set(RazerCommand command, params byte[] arguments)
        {
            var response = this.protocol.Set(command, arguments);
            var text = Convert.ToHexString(arguments);

            if (response == null)
            {
                this.log.Write($"! set {command} ({text}): no answer");

                return false;
            }

            if (this.log.Verbose)
                this.log.Write($"  · set {command} ({text}) -> {response.StatusText}");

            if (!response.Ok)
                this.log.Write($"! set {command} ({text}): {response.StatusText}");

            return response.Ok;
        }

        private List<string> WriteSlotVerified(int slot, Profile profile, IList<uint> customColorsBgr, IProgress<string>? progress)
        {
            var name = Profile.Sanitize(profile.Name);

            if (name.Length == 0)
                return [Loc.T("E.EmptyProfileName")];

            List<string> differences = ["not verified"];

            for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
            {
                progress?.Report(Loc.F("Slot.WriteProgress", slot, attempt));
                this.log.Write($"slot {slot}: write attempt {attempt} ('{name}')");
                var refused = this.WriteSlotOnce((byte)slot, profile, customColorsBgr);

                progress?.Report(Loc.F("Slot.VerifyProgress", slot));
                var back = this.ReadSlotStable(slot);

                if (back.Settings == null)
                {
                    differences = back.Problems;
                    this.log.Write($"slot {slot}: verify read failed: {string.Join("; ", differences)}");

                    continue;
                }

                differences = profile.DiffOnDevice(back.Settings);
                differences.InsertRange(0, refused);

                if (back.Name != name)
                    differences.Insert(0, Loc.F("Slot.NameDiff", back.Name) + $" ≠ '{name}'");

                if (differences.Count == 0)
                {
                    this.log.Write($"slot {slot}: write verified OK");

                    return differences;
                }

                this.log.Write($"slot {slot}: verify mismatch: {string.Join("; ", differences)}");
            }

            return differences;
        }

        /// <summary>Writes every setting; returns what the controller can't store (e.g. a binding it has no code for).</summary>
        private List<string> WriteSlotOnce(byte profileId, Profile profile, IList<uint> customColorsBgr)
        {
            var refused = new List<string>();

            if (!this.WriteName(profileId, Profile.Sanitize(profile.Name)))
                refused.Add(Loc.F("E.XboxNameTooLong", this.NameBlock / 2));

            foreach (var entry in profile.Mapping)
            {
                if (PcMapping.Encode(entry) is not { } binding)
                {
                    refused.Add(Loc.F("E.PcCantStore", entry.Button, entry.DeviceValue));

                    continue;
                }

                this.Set(RazerCommands.SetButtonAssignment, [profileId, PcMapping.ButtonId(entry.Button), NormalLayer, .. binding]);
            }

            this.WriteStick(profileId, LeftId, profile.DeadzoneLeft, profile.ClutchLeft, profile);
            this.WriteStick(profileId, RightId, profile.DeadzoneRight, profile.ClutchRight, profile);
            this.WriteTrigger(profileId, LeftId, profile.LeftTrigger);
            this.WriteTrigger(profileId, RightId, profile.RightTrigger);

            var vibration = (byte)Catalog.VibrationPercent[Math.Clamp(profile.VibrationLevel, 0, Catalog.VibrationPercent.Length - 1)];

            for (var motor = FirstMotor; motor <= LastMotor; motor++)
                this.Set(RazerCommands.SetVibrationScaling, profileId, motor, vibration);

            this.Set(RazerCommands.SetIgnoreDiagonals, profileId, Flag(profile.IgnoreDiagonals));
            this.WriteLighting(profileId, profile.Lighting, customColorsBgr);

            // One timer for the whole controller (little-endian seconds).
            var seconds = profile.SleepMinutes * 60;
            this.Set(RazerCommands.SetTimeToSleep, (byte)seconds, (byte)(seconds >> 8));

            this.WriteProfilePolling(profileId, profile.PollingHz);

            return refused;
        }

        /// <summary>
        /// UTF-16LE like Xbox mode and Synapse (05/08: profile, offset, total size, bytes). Written as one zero-padded
        /// block so no letters of a longer old name remain. Names are at most 24 ASCII characters.
        /// False when the name doesn't fit the packet (nothing is written then).
        /// </summary>
        private bool WriteName(byte profileId, string name)
        {
            if (this.ReadName(profileId) == name)
                return true;

            var text = Encoding.Unicode.GetBytes(name);
            var block = new byte[this.NameBlock];

            if (text.Length > block.Length)
                return false;

            text.CopyTo(block, 0);
            this.Set(RazerCommands.SetProfileName, [profileId, 0, 0, 0, NameBytes, .. block]);

            return true;
        }

        private void WriteStick(byte profileId, byte stick, int deadzone, int clutch, Profile profile)
        {
            // Keep the two values the app doesn't edit (soft bumper, delta threshold) as the controller has them.
            var current = this.Get(RazerCommands.Deadzone, profileId, stick);
            byte[] kept = [0, 0, 0, 0];

            if (current is { Length: >= 8 })
                kept = current[4..8];

            this.Set(RazerCommands.SetDeadzone, [profileId, stick, (byte)(deadzone >> 8), (byte)deadzone, .. kept, Flag(profile.PreventDoubleDeadzone)]);
            this.Set(RazerCommands.SetClutchSensitivity, profileId, stick, (byte)Math.Clamp(clutch * 10, 0, 100));

            byte circularity = 1;

            if (profile.Circularity == "standard")
                circularity = 0;

            this.Set(RazerCommands.SetCircularity, profileId, stick, circularity);
        }

        private void WriteTrigger(byte profileId, byte triggerId, TriggerSettings trigger)
        {
            byte mode = 0;

            if (trigger.Mode == "digital")
                mode = 1;

            this.Set(RazerCommands.SetTriggerMode, profileId, triggerId, mode);
            this.Set(RazerCommands.SetTriggerRange, profileId, triggerId, (byte)trigger.RangeFrom, (byte)trigger.RangeTo);
            this.Set(RazerCommands.SetDigitalTrigger, profileId, triggerId, (byte)trigger.ActuationPoint, Flag(trigger.RapidTrigger));
        }

        /// <summary>Same as Xbox mode: one continuous color index (0-7 preset, 8-15 custom) plus the custom colors.</summary>
        private void WriteLighting(byte profileId, Lighting lighting, IList<uint> customColorsBgr)
        {
            switch (lighting.Effect)
            {
                case "static":
                    var index = lighting.StaticIndex;

                    if (lighting.StaticMode == 1)
                        index += PresetColorCount;

                    var custom = customColorsBgr.Take(PresetColorCount).ToList();
                    byte[] colors = [.. custom.SelectMany(c => new[] { (byte)c, (byte)(c >> 8), (byte)(c >> 16) })];
                    this.Set(RazerCommands.SetChromaEffect, [profileId, LightingRegion, StaticEffect, (byte)index, CustomColorMode, (byte)custom.Count, .. colors]);
                    this.WriteBrightness(profileId, lighting.Brightness);
                    break;

                case "spectrum":
                    this.Set(RazerCommands.SetChromaEffect, profileId, LightingRegion, SpectrumEffect, 0, (byte)lighting.Speed, 0);
                    this.WriteBrightness(profileId, lighting.Brightness);
                    break;

                case "none":
                    this.Set(RazerCommands.SetChromaEffect, profileId, LightingRegion, NoEffect, 0, 0, 0);
                    break;

                default:
                    // Unknown: never write a color we don't actually know.
                    break;
            }
        }

        private void WriteBrightness(byte profileId, int percent)
        {
            // Rounded down like Razer's apps (25 % = 63).
            this.Set(RazerCommands.SetChromaBrightness, profileId, LightingRegion, (byte)(Math.Clamp(percent, 0, 100) * 255 / 100));
        }
    }
}