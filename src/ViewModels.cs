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
    /// <summary>Optional glyph shown before the label (Segoe Fluent Icons / Segoe UI Symbol).</summary>
    public string? Icon { get; init; }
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
        Icon = k switch
        {
            "VIEW" => "⧉", "MENU" => "≡",
            "SENSITIVITYCLUTCHLEFT" => "◐", "SENSITIVITYCLUTCHRIGHT" => "◑", "SENSITIVITYCLUTCHDUAL" => "◉",
            "VOLUMEMINUS" => "\uE993", "VOLUMEPLUS" => "\uE995",
            _ => null,
        },
        TipText = k switch
        {
            "NONE" => () => Loc.T("Tip.None"),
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
