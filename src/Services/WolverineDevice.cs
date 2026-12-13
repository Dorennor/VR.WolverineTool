using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;

using ControllerAPIs;

using WolverineTool.Helpers;
using WolverineTool.Interfaces;
using WolverineTool.Localization;
using WolverineTool.Models;
using WolverineTool.Models.Device;
using WolverineTool.Models.Enums;

namespace WolverineTool.Services
{
    /// <summary>
    /// Safe wrapper around Razer's native controller object.
    ///  - every native call runs on ONE dedicated thread, strictly sequentially;
    ///  - every read is repeated until two consecutive VALID reads agree;
    ///  - every write is verified by reading back; nothing is written from an unverified read.
    /// </summary>
    public partial class WolverineDevice : IControllerSession, ICalibrationDevice
    {
        private const int MaxReadAttempts = 5;
        private const int MaxWriteAttempts = 3;
        private const byte LeftId = 1;
        private const byte RightId = 2;

        /// <summary>Vibration motors: left/right grip and left/right trigger.</summary>
        private static readonly byte[] Motors = [1, 2, 4, 8];

        private readonly HaileyControllerObject controller;
        private readonly IAppLog log;
        private readonly BlockingCollection<Action> queue = [];
        private readonly Thread worker;
        private bool disposed;

        public WolverineDevice(HaileyControllerObject controller, IAppLog log)
        {
            this.controller = controller;
            this.log = log;
            this.Id = this.SafeCall(controller.getId, string.Empty) ?? string.Empty;
            this.worker = new Thread(this.WorkerLoop) { IsBackground = true, Name = "WolverineDevice" };
            this.worker.Start();
        }

        public string Id { get; }

        public ControllerMode Mode => ControllerMode.Xbox;

        public bool NeedsForeground => true;

        public bool CanWrite => true;

        public static bool IsSaneName(string? name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length >= 3 && name.All(ch => ch >= 0x20 && ch < 0x7F);
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Is this session trustworthy? Firmware version non-zero, controller name sane,
        /// and the 4 slot names read twice identically. Bad sessions return garbage
        /// silently, so nothing may be written in one.
        /// </summary>
        public Task<HealthCheckResult> HealthCheckAsync()
        {
            return this.Run(this.HealthCheck);
        }

        public Task<DeviceInfo> ReadInfoAsync()
        {
            return this.Run(this.ReadInfoOnce);
        }

        /// <summary>Read a slot until two consecutive valid reads agree (max 5 attempts).</summary>
        public Task<SlotRead> ReadSlotAsync(int slot)
        {
            return this.Run(() => this.ReadSlotStable(slot));
        }

        /// <summary>
        /// Write a profile to a slot and verify by reading back (up to 3 write attempts).
        /// Returns the list of remaining differences (empty = success).
        /// </summary>
        public Task<List<string>> WriteSlotAsync(int slot, Profile profile, IList<uint> customColorsBgr, IProgress<string>? progress = null)
        {
            return this.Run(() => this.WriteSlotVerified(slot, profile, customColorsBgr, progress));
        }

        public Task<bool> SetActiveSlotAsync(int slot)
        {
            return this.Run(() => this.Do("SetOBMActiveProfile", () => this.controller.SetOBMActiveProfile(slot)));
        }

        /// <summary>Rename the controller (sanitized, never empty, verified). Returns null on success, otherwise the error.</summary>
        public Task<string?> SetControllerNameAsync(string name)
        {
            return this.Run(() => this.SetControllerName(name));
        }

        protected virtual void Dispose(bool disposing)
        {
            if (this.disposed)
                return;

            if (disposing)
                this.queue.CompleteAdding();

            this.disposed = true;
        }

        private static string Describe(object? value)
        {
            if (value == null)
                return "null";

            if (value is string text)
                return $"'{text}'";

            if (value is IEnumerable items)
                return "[" + string.Join(",", items.Cast<object>().Take(16)) + "]";

            if (value.GetType().FullName?.StartsWith("ControllerAPIs.", StringComparison.Ordinal) == true)
                return value.GetType().Name;

            return value.ToString() ?? string.Empty;
        }

        private static string SideName(byte id)
        {
            if (id == LeftId)
                return "L";

            return "R";
        }

        /// <summary>Razer's effect ids; "staticex" is the same static effect. Unknown ids are kept as they are.</summary>
        private static string EffectFromDevice(string id)
        {
            if (id is "static" or "staticex")
                return "static";

            return id;
        }

        private void WorkerLoop()
        {
            foreach (var action in this.queue.GetConsumingEnumerable())
                action();
        }

        private Task<T> Run<T>(Func<T> function)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

            this.queue.Add(() =>
            {
                try
                {
                    completion.SetResult(function());
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            });

            return completion.Task;
        }

        private T? SafeCall<T>(Func<T> call, T? fallback, string? what = null)
        {
            Stopwatch? watch = null;

            if (this.log.Verbose)
                watch = Stopwatch.StartNew();

            try
            {
                var result = call();

                if (watch != null)
                    this.log.Write($"  · {what ?? "call"} -> {Describe(result)} ({watch.ElapsedMilliseconds} ms)");

                return result;
            }
            catch (Exception ex)
            {
                this.log.Write($"! {what ?? "call"} failed: {ex.Message}");

                return fallback;
            }
        }

        private bool Do(string what, Func<bool> call)
        {
            var ok = this.SafeCall(call, false, what);

            if (!ok)
                this.log.Write($"! {what} returned false");

            return ok;
        }

        private DeviceInfo ReadInfoOnce()
        {
            return new DeviceInfo(
                this.Id,
                this.SafeCall(this.controller.getName, string.Empty, "getName") ?? string.Empty,
                FirmwareVersion.Format(this.SafeCall(() => this.controller.getFWVer(true), 0, "getFWVer")),
                this.SafeCall(this.controller.GetBatteryLevel, -1, "GetBatteryLevel"),
                this.SafeCall(this.controller.GetOBMActiveProfile, -1, "GetOBMActiveProfile"),
                this.SafeCall(this.controller.getConnectionType, -1, "getConnectionType"),
                this.SafeCall(() => this.controller.getDockFWVer(true), 0u, "getDockFWVer"),
                FirmwareVersion.Format(this.SafeCall(() => this.controller.getRFFWVer(true), 0, "getRFFWVer")),
                Serial: this.SafeCall(this.controller.getSerialNumber, string.Empty, "getSerialNumber") ?? string.Empty,
                Charging: this.SafeCall(this.controller.GetChargingStatus, BatteryText.Unknown, "GetChargingStatus"));
        }

        private HealthCheckResult HealthCheck()
        {
            // If the app (or Windows) died between SetTempProfile and ClearTempProfile, the controller
            // may still be in "temporary slot" mode. Clearing it is harmless when nothing is set.
            this.SafeCall(this.controller.ClearTempProfile, false, "ClearTempProfile (startup)");
            var info = this.ReadInfoOnce();

            if (info.Firmware == FirmwareVersion.Zero)
                return new HealthCheckResult(false, info, Loc.T("R.FwZero"));

            if (!IsSaneName(info.Name))
            {
                var again = this.SafeCall(this.controller.getName, string.Empty, "getName") ?? string.Empty;

                if (!IsSaneName(again))
                    return new HealthCheckResult(false, info, Loc.F("R.BadName", info.Name));

                info = info with { Name = again };
            }

            for (var slot = 1; slot <= Catalog.SlotCount; slot++)
            {
                var number = (uint)slot;
                var first = this.SafeCall(() => this.controller.GetProfileName(number), null, "GetProfileName");
                var second = this.SafeCall(() => this.controller.GetProfileName(number), null, "GetProfileName");

                if (first != second)
                    return new HealthCheckResult(false, info, Loc.F("R.SlotUnstable", slot, first, second));

                if (string.IsNullOrEmpty(first))
                    return new HealthCheckResult(false, info, Loc.F("R.SlotEmpty", slot));
            }

            return new HealthCheckResult(true, info, string.Empty);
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

                    // Let the controller recover before asking again.
                    Thread.Sleep(1000);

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
                Thread.Sleep(300);
            }

            if (lastProblems.Count == 0)
                lastProblems = ["reads did not stabilize"];

            return new SlotRead(slot, previous?.Name, null, lastProblems);
        }

        private SlotReadAttempt ReadSlotOnce(int slot)
        {
            var problems = new List<string>();
            var name = this.SafeCall(() => this.controller.GetProfileName((uint)slot), null, "GetProfileName");

            if (string.IsNullOrWhiteSpace(name))
                problems.Add("empty name");

            var profile = new Profile { Name = name ?? string.Empty, Source = $"controller slot {slot}" };

            // GetEffect() returns the ACTIVE slot's effect/color no matter which slot is selected with SetTempProfile
            // (brightness, however, is per-slot). So effect/color are only trustworthy for the active slot.
            var active = this.SafeCall(this.controller.GetOBMActiveProfile, -1, "GetOBMActiveProfile");

            if (!this.SafeCall(() => this.controller.SetTempProfile(slot), false, "SetTempProfile"))
                problems.Add("SetTempProfile=false");

            try
            {
                this.ReadLighting(profile, active == slot, problems);
                this.ReadSticks(profile);

                var vibration = this.SafeCall(() => this.controller.GetVibrationScale(1), 0, "GetVibrationScale");

                if (vibration > 0)
                    profile.VibrationLevel = (int)Math.Round(vibration * 6 / 100.0);
                else
                    profile.VibrationLevel = 0;

                var sleepSeconds = this.SafeCall(this.controller.GetTimeToSleep, 0, "GetTimeToSleep");
                profile.SleepMinutes = sleepSeconds / 60;

                // Xbox mode has no polling setting.
                profile.PollingHz = PollingRates.Global;

                var ignoreDiagonals = false;
                this.SafeCall(() => this.controller.GetDPadIgnoreDiagonals(out ignoreDiagonals), false, "GetDPadIgnoreDiagonals");
                profile.IgnoreDiagonals = ignoreDiagonals;

                this.ReadTrigger(profile.LeftTrigger, LeftId, problems);
                this.ReadTrigger(profile.RightTrigger, RightId, problems);
                this.ReadMappings(profile, problems);

                if (profile.DeadzoneLeft == 0 && profile.DeadzoneRight == 0 && sleepSeconds == 0)
                    problems.Add("deadzones and sleep timer = 0");
            }
            finally
            {
                this.SafeCall(this.controller.ClearTempProfile, false, "ClearTempProfile");
            }

            profile.HookChildren();

            return new SlotReadAttempt(name, profile, problems);
        }

        private void ReadLighting(Profile profile, bool isActiveSlot, List<string> problems)
        {
            HaileyLightingInfo? effect = null;

            if (isActiveSlot)
                effect = this.SafeCall(this.controller.GetEffect, null, "GetEffect");

            var brightness = this.SafeCall(this.controller.GetBrightness, -1, "GetBrightness");

            if (!isActiveSlot)
            {
                profile.Lighting.Effect = Lighting.Unknown;
            }
            else if (effect != null)
            {
                profile.Lighting.Effect = EffectFromDevice(this.SafeCall(effect.GetEffectId, string.Empty, "GetEffectId") ?? string.Empty);
                var mode = (int)this.SafeCall(effect.GetMode1, 0u);
                var index = (int)this.SafeCall(effect.GetMode2, 0u);

                // Indexes 8-15 are the custom colors (see WriteLighting).
                if (index > 7)
                {
                    index -= 8;
                    mode = 1;
                }

                profile.Lighting.StaticMode = mode;
                profile.Lighting.StaticIndex = index;
                profile.Lighting.Speed = (int)this.SafeCall(effect.GetSpeed, 0u);
            }
            else
            {
                problems.Add("GetEffect=null");
            }

            if (brightness < 0)
                problems.Add("brightness -1");
            else
                profile.Lighting.Brightness = brightness;
        }

        private void ReadSticks(Profile profile)
        {
            var circularity = 0;
            this.SafeCall(() => this.controller.GetAnalogStickCircularity(out circularity), false, "GetAnalogStickCircularity");

            if (circularity == 0)
                profile.Circularity = "standard";
            else
                profile.Circularity = "circular";

            var deadzoneLeft = 0;
            var deadzoneRight = 0;
            var preventLeft = false;
            var preventRight = false;
            this.SafeCall(() => this.controller.GetCenterDeadZoneSizeByJoystick(out deadzoneLeft, LeftId, out preventLeft), false, "GetDeadzone L");
            this.SafeCall(() => this.controller.GetCenterDeadZoneSizeByJoystick(out deadzoneRight, RightId, out preventRight), false, "GetDeadzone R");
            profile.DeadzoneLeft = deadzoneLeft;
            profile.DeadzoneRight = deadzoneRight;
            profile.PreventDoubleDeadzone = preventLeft || preventRight;
        }

        private void ReadTrigger(TriggerSettings trigger, byte id, List<string> problems)
        {
            byte mode = 0;
            byte from = 0;
            byte to = 0;
            byte actuation = 0;
            var rapid = false;
            this.SafeCall(() => this.controller.GetTriggerMode(id, out mode), false, "GetTriggerMode");
            this.SafeCall(() => this.controller.GetAnalogTriggerRange(id, out from, out to), false, "GetAnalogTriggerRange");
            this.SafeCall(() => this.controller.GetDigitalTrigger(id, out actuation, out rapid), false, "GetDigitalTrigger");

            if (mode == 0)
                trigger.Mode = "analog";
            else
                trigger.Mode = "digital";

            trigger.RangeFrom = from;
            trigger.RangeTo = to;
            trigger.ActuationPoint = actuation;
            trigger.RapidTrigger = rapid;

            if (from == 0 && to == 0)
                problems.Add($"trigger {SideName(id)}: range 0-0");
        }

        private void ReadMappings(Profile profile, List<string> problems)
        {
            foreach (var entry in profile.Mapping)
            {
                var mapping = this.SafeCall(() => this.controller.GetMapping2(entry.Button), null, "GetMapping2");

                if (mapping == null)
                {
                    problems.Add($"{entry.Button}: empty mapping");
                    entry.Target = Catalog.NoMapping;

                    continue;
                }

                var key = this.SafeCall(mapping.GetMappingKey, string.Empty) ?? string.Empty;

                if (key.Length == 0)
                {
                    problems.Add($"{entry.Button}: empty mapping");
                    entry.Target = Catalog.NoMapping;

                    continue;
                }

                entry.Target = key;

                if (Catalog.UsesLeftClutch(key))
                    profile.ClutchLeft = (int)this.SafeCall(mapping.GetParam1, 5u);

                if (Catalog.UsesRightClutch(key))
                    profile.ClutchRight = (int)this.SafeCall(mapping.GetParam2, 5u);
            }
        }

        private List<string> WriteSlotVerified(int slot, Profile profile, IList<uint> customColorsBgr, IProgress<string>? progress)
        {
            var name = Profile.Sanitize(profile.Name);

            if (name.Length == 0)
                return [Loc.T("E.EmptyProfileName")];

            // Keyboard / media keys exist only in PC mode: writing would silently drop them.
            var pcOnly = profile.Mapping.Where(m => m.NeedsPcMode).Select(m => m.Button).ToList();

            if (pcOnly.Count > 0)
                return [Loc.F("E.XboxCantStore", string.Join(", ", pcOnly))];

            List<string> differences = ["not verified"];

            for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
            {
                progress?.Report(Loc.F("Slot.WriteProgress", slot, attempt));
                this.log.Write($"slot {slot}: write attempt {attempt} ('{name}')");
                this.WriteSlotOnce(slot, profile, customColorsBgr);

                var current = this.SafeCall(() => this.controller.GetProfileName((uint)slot), null, "GetProfileName");

                if (current != name)
                    this.Do($"SetOBMProfileName({slot})", () => this.controller.SetOBMProfileName((uint)slot, name));

                progress?.Report(Loc.F("Slot.VerifyProgress", slot));
                Thread.Sleep(200);
                var back = this.ReadSlotStable(slot);

                if (back.Settings == null)
                {
                    differences = back.Problems;
                    this.log.Write($"slot {slot}: verify read failed: {string.Join("; ", differences)}");

                    continue;
                }

                differences = profile.DiffOnDevice(back.Settings);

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

        private void WriteSlotOnce(int slot, Profile profile, IList<uint> customColorsBgr)
        {
            this.Do("SetTempProfile", () => this.controller.SetTempProfile(slot));

            try
            {
                this.WriteLighting(profile.Lighting, customColorsBgr);

                foreach (var entry in profile.Mapping)
                    this.WriteMapping(profile, entry);

                var circularity = 1;

                if (profile.Circularity == "standard")
                    circularity = 0;

                this.Do("SetAnalogStickCircularity", () => this.controller.SetAnalogStickCircularity(circularity));
                this.Do("SetDeadzone L", () => this.controller.SetCenterDeadZoneSizeByJoystick(profile.DeadzoneLeft, LeftId, profile.PreventDoubleDeadzone));
                this.Do("SetDeadzone R", () => this.controller.SetCenterDeadZoneSizeByJoystick(profile.DeadzoneRight, RightId, profile.PreventDoubleDeadzone));
                this.WriteTrigger(profile.LeftTrigger, LeftId);
                this.WriteTrigger(profile.RightTrigger, RightId);
                this.Do("SetDPadIgnoreDiagonals", () => this.controller.SetDPadIgnoreDiagonals(profile.IgnoreDiagonals));

                var vibration = Catalog.VibrationPercent[Math.Clamp(profile.VibrationLevel, 0, 6)];

                foreach (var motor in Motors)
                    this.Do($"SetVibrationScale {motor}", () => this.controller.SetVibrationScale(motor, vibration));

                this.Do("SetTimeToSleep", () => this.controller.SetTimeToSleep(profile.SleepMinutes * 60));
            }
            finally
            {
                this.SafeCall(this.controller.ClearTempProfile, false, "ClearTempProfile");
            }
        }

        private void WriteLighting(Lighting lighting, IList<uint> customColorsBgr)
        {
            switch (lighting.Effect)
            {
                case Lighting.Unknown:
                    // Never write a color we don't actually know.
                    break;

                case "static":
                    // Wolverine V3 Pro: always mode 1 with a continuous index (0-7 = preset colors, 8-15 = custom colors),
                    // same as Razer's lighting page.
                    var colorIndex = (uint)lighting.StaticIndex;

                    if (lighting.StaticMode == 1)
                        colorIndex += 8;

                    this.Do("SetStaticEx", () => this.controller.SetStaticEx(1, colorIndex, customColorsBgr));
                    this.Do("SetBrightness", () => this.controller.SetBrightness(lighting.Brightness));
                    break;

                case "spectrum":
                    this.Do("SetSpectrum", () => this.controller.SetSpectrum((uint)lighting.Speed));
                    this.Do("SetBrightness", () => this.controller.SetBrightness(lighting.Brightness));
                    break;

                case "none":
                    this.Do("SetNone", this.controller.SetNone);
                    break;

                default:
                    break;
            }
        }

        private void WriteMapping(Profile profile, MappingEntry entry)
        {
            uint left = 0;
            uint right = 0;

            if (Catalog.IsClutch(entry.Target))
            {
                left = (uint)profile.ClutchLeft;
                right = (uint)profile.ClutchRight;
            }

            this.Do($"SetMapping {entry.Button}={entry.Target}", () => this.controller.SetMapping(entry.Button, entry.Target, left, right));
        }

        private void WriteTrigger(TriggerSettings trigger, byte id)
        {
            byte mode = 1;

            if (trigger.Mode == "analog")
                mode = 0;

            this.Do("SetTriggerMode", () => this.controller.SetTriggerMode(id, mode));
            this.Do("SetAnalogTriggerRange", () => this.controller.SetAnalogTriggerRange(id, (byte)trigger.RangeFrom, (byte)trigger.RangeTo));
            this.Do("SetDigitalTrigger", () => this.controller.SetDigitalTrigger(id, (byte)trigger.ActuationPoint, trigger.RapidTrigger));
        }

        private string? SetControllerName(string name)
        {
            var sanitized = Profile.Sanitize(name);

            if (!IsSaneName(sanitized))
                return Loc.T("E.ControllerNameRule");

            if (!this.Do("setName", () => this.controller.setName(sanitized)))
                return Loc.T("E.ControllerRejected");

            Thread.Sleep(200);
            var back = this.SafeCall(this.controller.getName, string.Empty) ?? string.Empty;

            if (back == sanitized)
                return null;

            return Loc.F("E.NameReadsAs", back);
        }
    }
}