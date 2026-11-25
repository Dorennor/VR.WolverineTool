using System.Collections.Concurrent;
using ControllerAPIs;
using WolverineTool.Localization;
using WolverineTool.Model;

namespace WolverineTool.Device;

public sealed record SlotRead(int Slot, string? Name, Profile? Settings, List<string> Problems)
{
    public bool Ok => Settings != null && !string.IsNullOrWhiteSpace(Name) && Problems.Count == 0;
}

public sealed record DeviceInfo(string Id, string Name, string Firmware, int Battery, int ActiveSlot,
                                int ConnectionTypeRaw = -1, uint DockFwRaw = 0, string RadioFirmware = "0.0.0.0")
{
    /// <summary>Dongle (dock) firmware, or null when no dongle is in the path / it couldn't be read.</summary>
    public string? DongleFirmware => DockFwRaw is 0 or 0xFFFFFFFF ? null : WolverineDevice.FormatVersion((int)DockFwRaw);

    /// <summary>
    /// Same rule as Razer's updater: dock (dongle) firmware 0xFFFFFFFF = no dongle in the path → cable.
    /// 0 = could not be read.
    /// </summary>
    public string Connection => DockFwRaw switch
    {
        0xFFFFFFFF => Loc.T("Conn.Cable"),
        0 => Loc.T("Conn.Unknown"),
        _ => Loc.T("Conn.Dongle"),
    };

    public string ConnectionDebug => $"getConnectionType={ConnectionTypeRaw}, dongle FW=0x{DockFwRaw:X8}";
}

/// <summary>
/// Safe wrapper around Razer's native controller object.
///  - every native call runs on ONE dedicated thread, strictly sequentially;
///  - every read is repeated until two consecutive VALID reads agree;
///  - every write is verified by reading back; nothing is written from an unverified read.
/// </summary>
public sealed partial class WolverineDevice : IDisposable
{
    private readonly HaileyControllerObject _c;
    private readonly Action<string> _log;
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _worker;

    public string Id { get; }

    public WolverineDevice(HaileyControllerObject c, Action<string> log)
    {
        _c = c;
        _log = log;
        Id = SafeCall(() => c.getId(), "") ?? "";
        _worker = new Thread(() => { foreach (var a in _queue.GetConsumingEnumerable()) a(); })
        { IsBackground = true, Name = "WolverineDevice" };
        _worker.Start();
    }

    public void Dispose() => _queue.CompleteAdding();

    private Task<T> Run<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() => { try { tcs.SetResult(f()); } catch (Exception ex) { tcs.SetException(ex); } });
        return tcs.Task;
    }

    private T? SafeCall<T>(Func<T> f, T? fallback, string? what = null)
    {
        var sw = AppLog.Verbose ? System.Diagnostics.Stopwatch.StartNew() : null;
        try
        {
            var r = f();
            if (sw != null) _log($"  · {what ?? "call"} -> {Describe(r)} ({sw.ElapsedMilliseconds} ms)");
            return r;
        }
        catch (Exception ex) { _log($"! {what ?? "call"} failed: {ex.Message}"); return fallback; }
    }

    private static string Describe(object? o) => o switch
    {
        null => "null",
        string s => $"'{s}'",
        System.Collections.IEnumerable e => "[" + string.Join(",", e.Cast<object>().Take(16)) + "]",
        _ when o.GetType().FullName?.StartsWith("ControllerAPIs.") == true => o.GetType().Name,
        _ => o.ToString() ?? "",
    };

    private bool Do(string what, Func<bool> f)
    {
        var ok = SafeCall(f, false, what);
        if (!ok) _log($"! {what} returned false");
        return ok;
    }

    // ------------------------------------------------------------------ info

    public static bool IsSaneName(string? s) =>
        !string.IsNullOrWhiteSpace(s) && s.Length >= 3 && s.All(ch => ch >= 0x20 && ch < 0x7F);

    public static string FormatVersion(int v) => $"{(v >> 24) & 0xFF}.{(v >> 16) & 0xFF}.{(v >> 8) & 0xFF}.{v & 0xFF}";

    private DeviceInfo ReadInfoOnce() => new(
        Id,
        SafeCall(() => _c.getName(), "", "getName") ?? "",
        FormatVersion(SafeCall(() => _c.getFWVer(true), 0, "getFWVer")),
        SafeCall(() => _c.GetBatteryLevel(), -1, "GetBatteryLevel"),
        SafeCall(() => _c.GetOBMActiveProfile(), -1, "GetOBMActiveProfile"),
        SafeCall(() => _c.getConnectionType(), -1, "getConnectionType"),
        SafeCall(() => _c.getDockFWVer(true), 0u, "getDockFWVer"),
        FormatVersion(SafeCall(() => _c.getRFFWVer(true), 0, "getRFFWVer")));

    /// <summary>
    /// Is this session trustworthy? Firmware version non-zero, controller name sane,
    /// and the 4 slot names read twice identically. Bad sessions return garbage
    /// silently, so nothing may be written in one.
    /// </summary>
    public Task<(bool Healthy, DeviceInfo Info, string Reason)> HealthCheckAsync() => Run(() =>
    {
        // If the app (or Windows) died between SetTempProfile and ClearTempProfile, the controller
        // may still be in "temporary slot" mode. Clearing it is harmless when nothing is set.
        SafeCall(() => _c.ClearTempProfile(), false, "ClearTempProfile (startup)");
        var info = ReadInfoOnce();
        if (info.Firmware == "0.0.0.0") return (false, info, Loc.T("R.FwZero"));
        if (!IsSaneName(info.Name))
        {
            var again = SafeCall(() => _c.getName(), "", "getName") ?? "";
            if (!IsSaneName(again)) return (false, info, Loc.F("R.BadName", info.Name));
            info = info with { Name = again };
        }
        for (int s = 1; s <= 4; s++)
        {
            var a = SafeCall(() => _c.GetProfileName((uint)s), null, "GetProfileName");
            var b = SafeCall(() => _c.GetProfileName((uint)s), null, "GetProfileName");
            if (a != b) return (false, info, Loc.F("R.SlotUnstable", s, a, b));
            if (string.IsNullOrEmpty(a)) return (false, info, Loc.F("R.SlotEmpty", s));
        }
        return (true, info, "");
    });

    public Task<DeviceInfo> ReadInfoAsync() => Run(ReadInfoOnce);

    // ------------------------------------------------------------------ slot read

    private (string? Name, Profile Settings, List<string> Problems) ReadSlotOnce(int slot)
    {
        var problems = new List<string>();
        var name = SafeCall(() => _c.GetProfileName((uint)slot), null, "GetProfileName");
        if (string.IsNullOrWhiteSpace(name)) problems.Add("empty name");

        var p = new Profile { Name = name ?? "", Source = $"controller slot {slot}" };
        // GetEffect() returns the ACTIVE slot's effect/color no matter which slot is selected
        // with SetTempProfile (brightness, however, is per-slot). So effect/color are only
        // trustworthy for the active slot.
        var active = SafeCall(() => _c.GetOBMActiveProfile(), -1, "GetOBMActiveProfile");
        if (!SafeCall(() => _c.SetTempProfile(slot), false, "SetTempProfile")) problems.Add("SetTempProfile=false");
        try
        {
            // lighting
            var fx = active == slot ? SafeCall(() => _c.GetEffect(), null, "GetEffect") : null;
            var bright = SafeCall(() => _c.GetBrightness(), -1, "GetBrightness");
            if (active != slot)
            {
                p.Lighting.Effect = Lighting.Unknown;
            }
            else if (fx != null)
            {
                var id = SafeCall(() => fx.GetEffectId(), "", "GetEffectId") ?? "";
                p.Lighting.Effect = id is "static" or "staticex" ? "static" : id is "spectrum" ? "spectrum" : id is "none" ? "none" : id;
                int mode = (int)SafeCall(() => fx.GetMode1(), 0u);
                int idx = (int)SafeCall(() => fx.GetMode2(), 0u);
                if (idx > 7) { idx -= 8; mode = 1; }
                p.Lighting.StaticMode = mode;
                p.Lighting.StaticIndex = idx;
                p.Lighting.Speed = (int)SafeCall(() => fx.GetSpeed(), 0u);
            }
            else problems.Add("GetEffect=null");
            if (bright < 0) problems.Add("brightness -1");
            else p.Lighting.Brightness = bright;

            int circ = 0;
            SafeCall(() => _c.GetAnalogStickCircularity(out circ), false, "GetAnalogStickCircularity");
            p.Circularity = circ == 0 ? "standard" : "circular";

            int dzL = 0, dzR = 0; bool pdL = false, pdR = false;
            SafeCall(() => _c.GetCenterDeadZoneSizeByJoystick(out dzL, 1, out pdL), false, "GetDeadzone L");
            SafeCall(() => _c.GetCenterDeadZoneSizeByJoystick(out dzR, 2, out pdR), false, "GetDeadzone R");
            p.DeadzoneLeft = dzL; p.DeadzoneRight = dzR; p.PreventDoubleDeadzone = pdL || pdR;

            var vib = SafeCall(() => _c.GetVibrationScale(1), 0, "GetVibrationScale");
            p.VibrationLevel = vib > 0 ? (int)Math.Round(vib * 6 / 100.0) : 0;

            var sleep = SafeCall(() => _c.GetTimeToSleep(), 0, "GetTimeToSleep");
            p.SleepMinutes = sleep / 60;

            bool ign = false;
            SafeCall(() => _c.GetDPadIgnoreDiagonals(out ign), false, "GetDPadIgnoreDiagonals");
            p.IgnoreDiagonals = ign;

            foreach (var (t, id) in new[] { (p.LeftTrigger, (byte)1), (p.RightTrigger, (byte)2) })
            {
                byte mode = 0, from = 0, to = 0, act = 0; bool rapid = false;
                SafeCall(() => _c.GetTriggerMode(id, out mode), false, "GetTriggerMode");
                SafeCall(() => _c.GetAnalogTriggerRange(id, out from, out to), false, "GetAnalogTriggerRange");
                SafeCall(() => _c.GetDigitalTrigger(id, out act, out rapid), false, "GetDigitalTrigger");
                t.Mode = mode == 0 ? "analog" : "digital";
                t.RangeFrom = from; t.RangeTo = to; t.ActuationPoint = act; t.RapidTrigger = rapid;
                if (from == 0 && to == 0) problems.Add($"trigger {(id == 1 ? "L" : "R")}: range 0-0");
            }

            foreach (var m in p.Mapping)
            {
                var mi = SafeCall(() => _c.GetMapping2(m.Button), null, "GetMapping2");
                var key = mi == null ? "" : SafeCall(() => mi.GetMappingKey(), "") ?? "";
                if (key == "") { problems.Add($"{m.Button}: empty mapping"); m.Target = "NONE"; continue; }
                m.Target = key;
                if (key is "SENSITIVITYCLUTCHLEFT" or "SENSITIVITYCLUTCHDUAL") p.ClutchLeft = (int)SafeCall(() => mi!.GetParam1(), 5u);
                if (key is "SENSITIVITYCLUTCHRIGHT" or "SENSITIVITYCLUTCHDUAL") p.ClutchRight = (int)SafeCall(() => mi!.GetParam2(), 5u);
            }

            if (dzL == 0 && dzR == 0 && sleep == 0) problems.Add("deadzones and sleep timer = 0");
        }
        finally
        {
            SafeCall(() => _c.ClearTempProfile(), false, "ClearTempProfile");
        }
        p.HookChildren();
        return (name, p, problems);
    }

    /// <summary>Read a slot until two consecutive valid reads agree (max 5 attempts).</summary>
    public Task<SlotRead> ReadSlotAsync(int slot) => Run(() => ReadSlotStable(slot));

    private SlotRead ReadSlotStable(int slot)
    {
        (string? Name, Profile Settings, List<string> Problems)? prev = null;
        List<string> lastProblems = new();
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            var r = ReadSlotOnce(slot);
            if (r.Problems.Count > 0)
            {
                lastProblems = r.Problems;
                _log($"slot {slot} read #{attempt}: invalid ({string.Join("; ", r.Problems)})");
                prev = null;
                Thread.Sleep(1000); // let the controller recover before asking again
                continue;
            }
            if (prev is { } pv && pv.Name == r.Name && pv.Settings.DiffOnDevice(r.Settings).Count == 0)
            {
                r.Settings.Name = r.Name!;
                return new SlotRead(slot, r.Name, r.Settings, new());
            }
            if (prev != null) _log($"slot {slot} read #{attempt}: differs from previous read, retrying");
            prev = r;
            Thread.Sleep(300);
        }
        return new SlotRead(slot, prev?.Name, null,
            lastProblems.Count > 0 ? lastProblems : new List<string> { "reads did not stabilize" });
    }

    // ------------------------------------------------------------------ slot write

    private void WriteSlotOnce(int slot, Profile p, IList<uint> customColorsBgr)
    {
        Do("SetTempProfile", () => _c.SetTempProfile(slot));
        try
        {
            switch (p.Lighting.Effect)
            {
                case Lighting.Unknown:
                    break; // never write a color we don't actually know
                case "static":
                    // Wolverine V3 Pro: always mode 1 with a continuous index
                    // (0-7 = preset colors, 8-15 = custom colors) — same as Razer's lighting page.
                    var colorIndex = (uint)(p.Lighting.StaticIndex + (p.Lighting.StaticMode == 1 ? 8 : 0));
                    Do("SetStaticEx", () => _c.SetStaticEx(1, colorIndex, customColorsBgr));
                    Do("SetBrightness", () => _c.SetBrightness(p.Lighting.Brightness));
                    break;
                case "spectrum":
                    Do("SetSpectrum", () => _c.SetSpectrum((uint)p.Lighting.Speed));
                    Do("SetBrightness", () => _c.SetBrightness(p.Lighting.Brightness));
                    break;
                case "none":
                    Do("SetNone", () => _c.SetNone());
                    break;
            }

            foreach (var m in p.Mapping)
            {
                uint p1 = 0, p2 = 0;
                if (Catalog.IsClutch(m.Target)) { p1 = (uint)p.ClutchLeft; p2 = (uint)p.ClutchRight; }
                Do($"SetMapping {m.Button}={m.Target}", () => _c.SetMapping(m.Button, m.Target, p1, p2));
            }

            Do("SetAnalogStickCircularity", () => _c.SetAnalogStickCircularity(p.Circularity == "standard" ? 0 : 1));
            Do("SetDeadzone L", () => _c.SetCenterDeadZoneSizeByJoystick(p.DeadzoneLeft, 1, p.PreventDoubleDeadzone));
            Do("SetDeadzone R", () => _c.SetCenterDeadZoneSizeByJoystick(p.DeadzoneRight, 2, p.PreventDoubleDeadzone));

            foreach (var (t, id) in new[] { (p.LeftTrigger, (byte)1), (p.RightTrigger, (byte)2) })
            {
                Do("SetTriggerMode", () => _c.SetTriggerMode(id, (byte)(t.Mode == "analog" ? 0 : 1)));
                Do("SetAnalogTriggerRange", () => _c.SetAnalogTriggerRange(id, (byte)t.RangeFrom, (byte)t.RangeTo));
                Do("SetDigitalTrigger", () => _c.SetDigitalTrigger(id, (byte)t.ActuationPoint, t.RapidTrigger));
            }

            Do("SetDPadIgnoreDiagonals", () => _c.SetDPadIgnoreDiagonals(p.IgnoreDiagonals));

            var vib = Catalog.VibrationPercent[Math.Clamp(p.VibrationLevel, 0, 6)];
            foreach (byte motor in new byte[] { 1, 2, 4, 8 })
                Do($"SetVibrationScale {motor}", () => _c.SetVibrationScale(motor, vib));

            Do("SetTimeToSleep", () => _c.SetTimeToSleep(p.SleepMinutes * 60));
        }
        finally
        {
            SafeCall(() => _c.ClearTempProfile(), false, "ClearTempProfile");
        }
    }

    /// <summary>
    /// Write a profile to a slot and verify by reading back (up to 3 write attempts).
    /// Returns the list of remaining differences (empty = success).
    /// </summary>
    public Task<List<string>> WriteSlotAsync(int slot, Profile profile, IList<uint> customColorsBgr, IProgress<string>? progress = null) => Run(() =>
    {
        var name = Profile.Sanitize(profile.Name);
        if (name.Length == 0) return new List<string> { Loc.T("E.EmptyProfileName") };

        List<string> diff = new() { "not verified" };
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            progress?.Report(Loc.F("Slot.WriteProgress", slot, attempt));
            _log($"slot {slot}: write attempt {attempt} ('{name}')");
            WriteSlotOnce(slot, profile, customColorsBgr);

            var current = SafeCall(() => _c.GetProfileName((uint)slot), null, "GetProfileName");
            if (current != name) Do($"SetOBMProfileName({slot})", () => _c.SetOBMProfileName((uint)slot, name));

            progress?.Report(Loc.F("Slot.VerifyProgress", slot));
            Thread.Sleep(200);
            var back = ReadSlotStable(slot);
            if (back.Settings == null) { diff = back.Problems; _log($"slot {slot}: verify read failed: {string.Join("; ", diff)}"); continue; }

            diff = profile.DiffOnDevice(back.Settings);
            if (back.Name != name) diff.Insert(0, Loc.F("Slot.NameDiff", back.Name) + $" ≠ '{name}'");
            if (diff.Count == 0) { _log($"slot {slot}: write verified OK"); return diff; }
            _log($"slot {slot}: verify mismatch: {string.Join("; ", diff)}");
        }
        return diff;
    });

    // ------------------------------------------------------------------ misc

    public Task<bool> SetActiveSlotAsync(int slot) => Run(() => Do("SetOBMActiveProfile", () => _c.SetOBMActiveProfile(slot)));

    /// <summary>Rename the controller (sanitized, never empty, verified).</summary>
    public Task<string?> SetControllerNameAsync(string name) => Run(() =>
    {
        var n = Profile.Sanitize(name);
        if (!IsSaneName(n)) return Loc.T("E.ControllerNameRule");
        if (!Do("setName", () => _c.setName(n))) return Loc.T("E.ControllerRejected");
        Thread.Sleep(200);
        var back = SafeCall(() => _c.getName(), "") ?? "";
        return back == n ? null : Loc.F("E.NameReadsAs", back);
    });
}
