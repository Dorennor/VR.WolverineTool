using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace WolverineTool.Model;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        Changed?.Invoke();
        return true;
    }
    /// <summary>Fires on any property change (used for "unsaved changes").</summary>
    [JsonIgnore] public Action? Changed;
}

public static class Catalog
{
    public static readonly string[] ExtraButtons = ["M1", "M2", "M3", "M4", "M5", "M6"];

    /// <summary>What an extra button can be mapped to (same list as Razer's page for this controller).</summary>
    public static readonly string[] MappingTargets =
    [
        "NONE", "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "L3", "R3",
        "UP", "DOWN", "LEFT", "RIGHT", "VIEW", "MENU",
        "SENSITIVITYCLUTCHLEFT", "SENSITIVITYCLUTCHRIGHT", "SENSITIVITYCLUTCHDUAL",
        "VOLUMEMINUS", "VOLUMEPLUS",
    ];

    public static bool IsClutch(string t) => t.StartsWith("SENSITIVITYCLUTCH", StringComparison.Ordinal);

    public static readonly string[] TriggerModes = ["analog", "digital"];
    public static readonly string[] Circularity = ["standard", "circular"];
    public static readonly string[] LightingEffects = ["static", "spectrum", "none"];

    /// <summary>Spectrum speed values used by the firmware: 1 = slow, 0 = medium, 2 = fast.</summary>
    public static readonly int[] SpectrumSpeeds = [1, 0, 2];

    public const int MaxCustomColors = 8;

    /// <summary>"#RRGGBB" -> firmware 0x00BBGGRR (same as Razer's hexColorToDec).</summary>
    public static uint HexToBgr(string hex)
    {
        var v = Convert.ToUInt32(hex.TrimStart('#'), 16);
        uint r = (v >> 16) & 0xFF, g = (v >> 8) & 0xFF, b = v & 0xFF;
        return r | (g << 8) | (b << 16);
    }

    public static bool IsHexColor(string? s) =>
        s != null && System.Text.RegularExpressions.Regex.IsMatch(s.Trim(), "^#?[0-9A-Fa-f]{6}$");

    /// <summary>
    /// Preset static colors of the controller (index 0-7), as read from firmware, in BGR (0x00BBGGRR):
    /// green, cyan, blue, purple, red, orange, yellow, white.
    /// </summary>
    public static readonly uint[] StaticPalette = [0x00FF00, 0xFFFF00, 0xFF0000, 0x800080, 0x0000FF, 0x00A5FF, 0x00FFFF, 0xFFFFFF];

    /// <summary>Firmware vibration percent for levels 0..6 (same steps as Razer's app).</summary>
    public static readonly int[] VibrationPercent = [0, 17, 33, 50, 67, 83, 100];

    public const int MaxNameLength = 24;
}

public sealed class TriggerSettings : Observable
{
    private string _mode = "analog";
    private int _rangeFrom;
    private int _rangeTo = 100;
    private int _actuation = 10;
    private bool _rapid;

    public string Mode { get => _mode; set => Set(ref _mode, value); }
    public int RangeFrom { get => _rangeFrom; set => Set(ref _rangeFrom, Math.Clamp(value, 0, 100)); }
    public int RangeTo { get => _rangeTo; set => Set(ref _rangeTo, Math.Clamp(value, 0, 100)); }
    public int ActuationPoint { get => _actuation; set => Set(ref _actuation, Math.Clamp(value, 0, 100)); }
    public bool RapidTrigger { get => _rapid; set => Set(ref _rapid, value); }
}

public sealed class Lighting : Observable
{
    /// <summary>Effect could not be read (slot was not the active one).</summary>
    public const string Unknown = "?";

    private string _effect = "static";
    private int _staticMode;
    private int _staticIndex;
    private int _speed;
    private int _brightness = 25;

    public string Effect { get => _effect; set => Set(ref _effect, value); }
    /// <summary>0 = preset palette.</summary>
    public int StaticMode { get => _staticMode; set => Set(ref _staticMode, value); }
    public int StaticIndex { get => _staticIndex; set => Set(ref _staticIndex, Math.Clamp(value, 0, 15)); }
    public int Speed { get => _speed; set => Set(ref _speed, value); }
    public int Brightness { get => _brightness; set => Set(ref _brightness, Math.Clamp(value, 0, 100)); }
}

public sealed class MappingEntry : Observable
{
    private string _target = "NONE";
    public string Button { get; init; } = "";
    public string Target { get => _target; set => Set(ref _target, value); }
}

/// <summary>
/// One on-board profile: everything the controller stores per slot.
/// This is the unit that lives in profiles\library\*.json.
/// </summary>
public sealed class Profile : Observable
{
    private string _name = "New profile";
    private int _clutchLeft = 5, _clutchRight = 5;
    private int _dzLeft = 7, _dzRight = 7;
    private bool _preventDouble = true;
    private string _circularity = "standard";
    private bool _ignoreDiagonals;
    private int _vibrationLevel;
    private int _sleepMinutes = 15;

    public int Version { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get => _name; set => Set(ref _name, value); }
    public DateTime Modified { get; set; } = DateTime.Now;
    public string? Source { get; set; }

    /// <summary>M1..M6 -> target</summary>
    public ObservableCollection<MappingEntry> Mapping { get; set; } =
        new(Catalog.ExtraButtons.Select(b => new MappingEntry { Button = b }));

    public int ClutchLeft { get => _clutchLeft; set => Set(ref _clutchLeft, Math.Clamp(value, 0, 10)); }
    public int ClutchRight { get => _clutchRight; set => Set(ref _clutchRight, Math.Clamp(value, 0, 10)); }

    public TriggerSettings LeftTrigger { get; set; } = new();
    public TriggerSettings RightTrigger { get; set; } = new();

    public int DeadzoneLeft { get => _dzLeft; set => Set(ref _dzLeft, Math.Clamp(value, 0, 100)); }
    public int DeadzoneRight { get => _dzRight; set => Set(ref _dzRight, Math.Clamp(value, 0, 100)); }
    public bool PreventDoubleDeadzone { get => _preventDouble; set => Set(ref _preventDouble, value); }
    public string Circularity { get => _circularity; set => Set(ref _circularity, value); }
    public bool IgnoreDiagonals { get => _ignoreDiagonals; set => Set(ref _ignoreDiagonals, value); }

    /// <summary>0..6</summary>
    public int VibrationLevel { get => _vibrationLevel; set => Set(ref _vibrationLevel, Math.Clamp(value, 0, 6)); }
    public int SleepMinutes { get => _sleepMinutes; set => Set(ref _sleepMinutes, Math.Clamp(value, 0, 240)); }

    public Lighting Lighting { get; set; } = new();

    public string GetMapping(string button) => Mapping.FirstOrDefault(m => m.Button == button)?.Target ?? "NONE";

    private int? _assignedSlot;
    /// <summary>UI-only: the controller slot this profile is assigned to (one profile = one slot).</summary>
    [JsonIgnore]
    public int? AssignedSlot
    {
        get => _assignedSlot;
        set { if (_assignedSlot == value) return; _assignedSlot = value; Raise(); Raise(nameof(SlotBadge)); } // no Changed: not an edit
    }
    [JsonIgnore] public string SlotBadge => AssignedSlot is int s ? Localization.Loc.F("Lib.SlotBadge", s) : "";
    public void RefreshTexts() => Raise(nameof(SlotBadge));

    /// <summary>Wire Changed of nested objects to this profile's Changed.</summary>
    public void HookChildren()
    {
        foreach (var m in Mapping) m.Changed = () => Changed?.Invoke();
        LeftTrigger.Changed = () => Changed?.Invoke();
        RightTrigger.Changed = () => Changed?.Invoke();
        Lighting.Changed = () => Changed?.Invoke();
    }

    public Profile Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this, Json.Options);
        var p = System.Text.Json.JsonSerializer.Deserialize<Profile>(json, Json.Options)!;
        p.HookChildren();
        return p;
    }

    /// <summary>
    /// Compares only what is stored on the controller (used to verify a write).
    /// Returns a list of human-readable differences; empty = identical.
    /// </summary>
    public List<string> DiffOnDevice(Profile other)
    {
        var d = new List<string>();
        void Cmp<T>(string what, T a, T b) { if (!EqualityComparer<T>.Default.Equals(a, b)) d.Add($"{what}: {a} ≠ {b}"); }
        static string L(string key, params object[] a) => Localization.Loc.F(key, a);

        foreach (var b in Catalog.ExtraButtons) Cmp(b, GetMapping(b), other.GetMapping(b));
        if (Mapping.Any(m => m.Target is "SENSITIVITYCLUTCHLEFT" or "SENSITIVITYCLUTCHDUAL")) Cmp(L("F.ClutchL"), ClutchLeft, other.ClutchLeft);
        if (Mapping.Any(m => m.Target is "SENSITIVITYCLUTCHRIGHT" or "SENSITIVITYCLUTCHDUAL")) Cmp(L("F.ClutchR"), ClutchRight, other.ClutchRight);
        foreach (var (n, a, b) in new[] { ("LT", LeftTrigger, other.LeftTrigger), ("RT", RightTrigger, other.RightTrigger) })
        {
            Cmp(L("F.TrigMode", n), a.Mode, b.Mode);
            Cmp(L("F.TrigFrom", n), a.RangeFrom, b.RangeFrom);
            Cmp(L("F.TrigTo", n), a.RangeTo, b.RangeTo);
            Cmp(L("F.TrigAct", n), a.ActuationPoint, b.ActuationPoint);
            Cmp(L("F.TrigRapid", n), a.RapidTrigger, b.RapidTrigger);
        }
        Cmp(L("F.DzL"), DeadzoneLeft, other.DeadzoneLeft);
        Cmp(L("F.DzR"), DeadzoneRight, other.DeadzoneRight);
        Cmp(L("F.PreventDouble"), PreventDoubleDeadzone, other.PreventDoubleDeadzone);
        Cmp(L("F.Circularity"), Circularity, other.Circularity);
        Cmp(L("F.Diagonals"), IgnoreDiagonals, other.IgnoreDiagonals);
        Cmp(L("F.Vibration"), VibrationLevel, other.VibrationLevel);
        Cmp(L("F.Sleep"), SleepMinutes, other.SleepMinutes);
        // Effect/color can only be read for the active slot; skip when either side is unknown.
        bool knownFx = Lighting.Effect != Model.Lighting.Unknown && other.Lighting.Effect != Model.Lighting.Unknown;
        if (knownFx)
        {
            Cmp(L("F.Effect"), Lighting.Effect, other.Lighting.Effect);
            if (Lighting.Effect == "static")
                Cmp(L("F.Color"), $"{Lighting.StaticMode}:{Lighting.StaticIndex}", $"{other.Lighting.StaticMode}:{other.Lighting.StaticIndex}");
        }
        if (Lighting.Effect != "none" && other.Lighting.Effect != "none") Cmp(L("F.Brightness"), Lighting.Brightness, other.Lighting.Brightness);
        return d;
    }

    /// <summary>Build from a Razer-app payload (onboard-slots.json / cloud-profiles.json).</summary>
    public static Profile FromRazerPayload(string name, JsonNode? payload, string source)
    {
        var p = new Profile { Name = Sanitize(name), Source = source };
        if (payload == null) { p.HookChildren(); return p; }

        var km = payload["keymapping"] as JsonObject;
        foreach (var m in p.Mapping)
        {
            var v = km?[m.Button]?.GetValue<string>();
            m.Target = string.IsNullOrEmpty(v) ? "NONE" : v;
        }
        var clutch = payload["sensitivity"]?["clutch"];
        p.ClutchLeft = Int(clutch?["left"], 5);
        p.ClutchRight = Int(clutch?["right"], 5);

        void Trig(TriggerSettings t, JsonNode? n)
        {
            if (n == null) return;
            t.Mode = n["mode"]?.GetValue<string>() ?? "analog";
            t.RangeFrom = Int(n["rangeFrom"], 0);
            t.RangeTo = Int(n["rangeTo"], 100);
            t.ActuationPoint = Int(n["actuationPoint"], 10);
            t.RapidTrigger = Bool(n["rapidTrigger"], false);
        }
        Trig(p.LeftTrigger, payload["triggerSettings"]?["left"]);
        Trig(p.RightTrigger, payload["triggerSettings"]?["right"]);

        var dz = payload["deadzone"];
        p.DeadzoneLeft = Int(dz?["left"], 7);
        p.DeadzoneRight = Int(dz?["right"], 7);
        p.PreventDoubleDeadzone = Bool(dz?["preventDoubleDeadzone"], true);
        p.Circularity = payload["circularityMode"]?.GetValue<string>() ?? "standard";
        p.IgnoreDiagonals = Bool(payload["ignoreDiagonals"], false);
        p.VibrationLevel = Int(payload["vibrationHaptics"], 0);
        p.SleepMinutes = Int(payload["powersaving"]?["enterSleepAfterMinutes"], 15);

        var l = payload["lighting"];
        if (l != null)
        {
            var cur = l["current"]?.GetValue<string>() ?? "static";
            p.Lighting.Effect = cur is "static" or "staticex" ? "static" : cur is "spectrum" ? "spectrum" : cur is "none" ? "none" : "static";
            p.Lighting.Brightness = Int(l["brightness"], 25);
            p.Lighting.Speed = Int(l["speed"], 0);
            p.Lighting.StaticMode = Int(l["static"]?["mode"], 0);
            p.Lighting.StaticIndex = Int(l["static"]?["index"], 0);
        }
        p.HookChildren();
        return p;
    }

    public static string Sanitize(string? name)
    {
        var s = new string((name ?? "").Where(ch => ch >= 0x20 && ch < 0x7F).ToArray()).Trim();
        if (s.Length > Catalog.MaxNameLength) s = s[..Catalog.MaxNameLength].TrimEnd();
        return s;
    }

    private static int Int(JsonNode? n, int def)
    {
        try { return n == null ? def : (int)Math.Round(n.GetValue<double>()); } catch { return def; }
    }
    private static bool Bool(JsonNode? n, bool def)
    {
        try { return n?.GetValue<bool>() ?? def; } catch { return def; }
    }
}

public static class Json
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
