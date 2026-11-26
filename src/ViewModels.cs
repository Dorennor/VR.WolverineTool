using System.Windows.Media;
using WolverineTool.Localization;
using WolverineTool.Model;

namespace WolverineTool;

/// <summary>
/// A choice in a ComboBox. The label is a function so it follows runtime language changes
/// (the item objects stay the same, so selections bound by Key are never disturbed).
/// </summary>
public class OptionBase<TKey> : System.ComponentModel.INotifyPropertyChanged
{
    private readonly Func<string> _label;
    public OptionBase(TKey key, Func<string> label)
    {
        Key = key;
        _label = label;
        Loc.Changed += () =>
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Label)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Tip)));
        };
    }
    public TKey Key { get; }
    public string Label => _label();
    /// <summary>Optional 16×16 vector icon before the label: outline (stroked) and filled parts.</summary>
    public Geometry? IconStroke { get; init; }
    public Geometry? IconFill { get; init; }
    /// <summary>Colored part of the icon (face buttons A/B/X/Y) and its brush.</summary>
    public Geometry? IconColorFill { get; init; }
    public Brush? IconBrush { get; init; }
    /// <summary>Small letter inside the icon; dark letter for the colored face buttons.</summary>
    public string? IconText { get; init; }
    public string? IconTextDark { get; init; }
    /// <summary>Optional explanation shown as a tooltip.</summary>
    public Func<string>? TipText { get; init; }
    public string? Tip => TipText?.Invoke();
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

public sealed class Option(string key, Func<string> label) : OptionBase<string>(key, label)
{
    public Option(string key, string fixedLabel) : this(key, () => fixedLabel) { }
}

public sealed class IntOption(int key, Func<string> label) : OptionBase<int>(key, label);

/// <summary>Choice lists for the editor (labels follow the current language).</summary>
public static class Options
{
    public static readonly Option[] MappingTargets = Catalog.MappingTargets.Select(k => new Option(k, () => k switch
    {
        "NONE" => Loc.T("Opt.None"),
        "UP" => "D-pad ↑", "DOWN" => "D-pad ↓", "LEFT" => "D-pad ←", "RIGHT" => "D-pad →",
        "L3" => Loc.T("Opt.L3"), "R3" => Loc.T("Opt.R3"),
        "VIEW" => Loc.T("Opt.View"), "MENU" => Loc.T("Opt.Menu"),
        "SENSITIVITYCLUTCHLEFT" => Loc.T("Opt.ClutchL"),
        "SENSITIVITYCLUTCHRIGHT" => Loc.T("Opt.ClutchR"),
        "SENSITIVITYCLUTCHDUAL" => Loc.T("Opt.ClutchDual"),
        "VOLUMEMINUS" => Loc.T("Opt.VolDown"), "VOLUMEPLUS" => Loc.T("Opt.VolUp"),
        _ => k,
    })
    {
        IconStroke = Geo(k switch
        {
            "NONE" => "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z M3.4,12.6 L12.6,3.4",              // circle with a slash
            "LB" or "RB" => "M1.5,12.5 V8.5 Q1.5,4 6,4 H10 Q14.5,4 14.5,8.5 V12.5 Z",     // bumper
            "LT" or "RT" => "M3.5,14.5 V6 Q3.5,1.5 8,1.5 Q12.5,1.5 12.5,6 V14.5 Z",       // trigger
            "L3" or "R3" => "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z",                            // stick
            "UP" or "DOWN" or "LEFT" or "RIGHT"
                => "M6,1.5 H10 V6 H14.5 V10 H10 V14.5 H6 V10 H1.5 V6 H6 Z",                // d-pad cross
            "VIEW" => "M1.5,6.5 H9.5 V13.5 H1.5 Z M5.5,6.5 V2.5 H14.5 V9.5 H9.5",       // two overlapping squares
            "MENU" => "M2,4 H14 M2,8 H14 M2,12 H14",                                     // three lines
            "SENSITIVITYCLUTCHLEFT" or "SENSITIVITYCLUTCHRIGHT" or "SENSITIVITYCLUTCHDUAL"
                => "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z",                                     // stick outline
            "VOLUMEMINUS" => "M11,8 H15",
            "VOLUMEPLUS" => "M11,8 H15 M13,6 V10",
            _ => null,
        }),
        IconFill = Geo(k switch
        {
            "UP" => "M6,1.5 H10 V6 H6 Z", "DOWN" => "M6,10 H10 V14.5 H6 Z",               // pressed arm
            "LEFT" => "M1.5,6 H6 V10 H1.5 Z", "RIGHT" => "M10,6 H14.5 V10 H10 Z",
            "SENSITIVITYCLUTCHLEFT" => "M8,1.5 A6.5,6.5 0 0 0 8,14.5 Z",                  // left half
            "SENSITIVITYCLUTCHRIGHT" => "M8,1.5 A6.5,6.5 0 0 1 8,14.5 Z",                 // right half
            "SENSITIVITYCLUTCHDUAL" => "M8,4.5 A3.5,3.5 0 1 1 7.99,4.5 Z",                // dot in the middle
            "VOLUMEMINUS" or "VOLUMEPLUS" => "M1,6 H4 L8,2.5 V13.5 L4,10 H1 Z",           // speaker
            _ => null,
        }),
        // Xbox face buttons: colored circle with a dark letter
        IconColorFill = k is "A" or "B" or "X" or "Y" ? Geo("M8,0.5 A7.5,7.5 0 1 1 7.99,0.5 Z") : null,
        IconBrush = k switch
        {
            "A" => Frozen(0x5D, 0xBB, 0x46), "B" => Frozen(0xE2, 0x42, 0x3A),
            "X" => Frozen(0x3C, 0x8D, 0xE0), "Y" => Frozen(0xF2, 0xC2, 0x30),
            _ => null,
        },
        IconTextDark = k is "A" or "B" or "X" or "Y" ? k : null,
        IconText = k switch
        {
            "LB" or "LT" or "L3" => "L",
            "RB" or "RT" or "R3" => "R",
            _ => null,
        },
        TipText = k switch
        {
            "NONE" => () => Loc.T("Tip.None"),
            "A" => () => Loc.T("Tip.A"), "B" => () => Loc.T("Tip.B"),
            "X" => () => Loc.T("Tip.X"), "Y" => () => Loc.T("Tip.Y"),
            "LB" => () => Loc.T("Tip.LB"), "RB" => () => Loc.T("Tip.RB"),
            "LT" => () => Loc.T("Tip.LT"), "RT" => () => Loc.T("Tip.RT"),
            "UP" or "DOWN" or "LEFT" or "RIGHT" => () => Loc.T("Tip.Dpad"),
            "VIEW" => () => Loc.T("Tip.View"),
            "MENU" => () => Loc.T("Tip.Menu"),
            "L3" => () => Loc.T("Tip.L3"),
            "R3" => () => Loc.T("Tip.R3"),
            "SENSITIVITYCLUTCHLEFT" => () => Loc.T("Tip.ClutchL"),
            "SENSITIVITYCLUTCHRIGHT" => () => Loc.T("Tip.ClutchR"),
            "SENSITIVITYCLUTCHDUAL" => () => Loc.T("Tip.ClutchDual"),
            "VOLUMEMINUS" or "VOLUMEPLUS" => () => Loc.T("Tip.Volume"),
            _ => null,
        },
    }).ToArray();

    public static readonly Option[] TriggerModes = [new("analog", () => Loc.T("Opt.Analog")), new("digital", () => Loc.T("Opt.Digital"))];
    public static readonly Option[] Circularity = [new("standard", () => Loc.T("Opt.CircStandard")), new("circular", () => Loc.T("Opt.CircCircular"))];
    public static readonly Option[] LightingEffects = [new("static", () => Loc.T("Opt.FxStatic")), new("spectrum", () => Loc.T("Opt.FxSpectrum")), new("none", () => Loc.T("Opt.FxNone"))];
    private static Brush Frozen(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }

    private static Geometry? Geo(string? path)
    {
        if (path == null) return null;
        var g = Geometry.Parse(path);
        g.Freeze();
        return g;
    }

    public static readonly IntOption[] SpectrumSpeeds = [new(1, () => Loc.T("Opt.Slow")), new(0, () => Loc.T("Opt.Medium")), new(2, () => Loc.T("Opt.Fast"))];

    /// <summary>Preset colors (mode 0). Firmware colors are 0x00BBGGRR (BGR): idx 4 = red, idx 2 = blue.</summary>
    public static IEnumerable<ColorItem> PresetColors() =>
        Catalog.StaticPalette.Select((c, i) => new ColorItem(0, i, Color.FromRgb((byte)c, (byte)(c >> 8), (byte)(c >> 16)), false));

    /// <summary>Custom colors (mode 1), "#RRGGBB".</summary>
    public static IEnumerable<ColorItem> CustomColors(IEnumerable<string> hex) =>
        hex.Select((h, i) => new ColorItem(1, i, (Color)ColorConverter.ConvertFromString(h), true));
}

public sealed record ColorItem(int Mode, int Index, Color Color, bool IsCustom)
{
    public SolidColorBrush Brush { get; } = new(Color);
    public string Hex => $"#{Color.R:X2}{Color.G:X2}{Color.B:X2}";
    public string Tooltip => IsCustom ? Loc.F("Color.CustomTip", Index + 1, Hex) : Loc.F("Color.PresetTip", Index + 1);
}

public enum SlotState { Unknown, Reading, Synced, Different, NotAssigned, ReadFailed, Writing }

public sealed class SlotVM : Observable
{
    private string? _deviceName;
    private Profile? _deviceSettings;
    private string? _assignedId;
    private SlotState _state = SlotState.Unknown;
    private string _detail = "";
    private bool _isActive;

    public SlotVM() => Loc.Changed += () => { Raise(nameof(Header)); Raise(nameof(StateText)); };

    public int Slot { get; init; }
    public string Shortcut { get; init; } = "";
    public string Header => Loc.F("Slot.Header", Slot);

    public string? DeviceName { get => _deviceName; set { Set(ref _deviceName, value); Raise(nameof(DeviceNameText)); } }
    public string DeviceNameText => DeviceName is { Length: > 0 } n ? n : "—";
    public Profile? DeviceSettings { get => _deviceSettings; set => Set(ref _deviceSettings, value); }
    public string? AssignedId { get => _assignedId; set => Set(ref _assignedId, value); }
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    public SlotState State
    {
        get => _state;
        set { Set(ref _state, value); Raise(nameof(StateText)); Raise(nameof(StateBrush)); }
    }
    public string Detail { get => _detail; set => Set(ref _detail, value); }

    public string StateText => Loc.T("SlotState." + State);

    public Brush StateBrush => State switch
    {
        SlotState.Synced => new SolidColorBrush(Color.FromRgb(0x3F, 0xB9, 0x50)),
        SlotState.Different => new SolidColorBrush(Color.FromRgb(0xE0, 0x9A, 0x20)),
        SlotState.ReadFailed => new SolidColorBrush(Color.FromRgb(0xE8, 0x4A, 0x4A)),
        SlotState.Reading or SlotState.Writing => new SolidColorBrush(Color.FromRgb(0x4C, 0x9E, 0xF0)),
        _ => new SolidColorBrush(Color.FromRgb(0x90, 0x90, 0x90)),
    };
}
