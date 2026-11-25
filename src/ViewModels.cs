using System.Collections.ObjectModel;
using System.Windows.Media;
using WolverineTool.Model;

namespace WolverineTool;

public sealed record Option(string Key, string Label);

public static class Options
{
    public static readonly Option[] MappingTargets = Catalog.MappingTargets.Select(k => new Option(k, k switch
    {
        "NONE" => "— нічого —",
        "UP" => "D-pad ↑", "DOWN" => "D-pad ↓", "LEFT" => "D-pad ←", "RIGHT" => "D-pad →",
        "L3" => "L3 (натиск лівого стіка)", "R3" => "R3 (натиск правого стіка)",
        "VIEW" => "View", "MENU" => "Menu",
        "SENSITIVITYCLUTCHLEFT" => "Clutch: лівий стік",
        "SENSITIVITYCLUTCHRIGHT" => "Clutch: правий стік",
        "SENSITIVITYCLUTCHDUAL" => "Clutch: обидва стіки",
        "VOLUMEMINUS" => "Гучність −", "VOLUMEPLUS" => "Гучність +",
        _ => k,
    })).ToArray();

    public static readonly Option[] TriggerModes = [new("analog", "Аналоговий"), new("digital", "Цифровий (hair trigger)")];
    public static readonly Option[] Circularity = [new("standard", "Стандартна (квадрат)"), new("circular", "Кругла")];
    public static readonly Option[] LightingEffects = [new("static", "Статичний колір"), new("spectrum", "Спектр"), new("none", "Вимкнено")];

    public static readonly ObservableCollection<SwatchVM> Palette = new(
        // Firmware colors are 0x00BBGGRR (BGR): index 4 = 0x0000FF = red, index 2 = 0xFF0000 = blue.
        Catalog.StaticPalette.Select((c, i) => new SwatchVM(i, Color.FromRgb((byte)c, (byte)(c >> 8), (byte)(c >> 16)))));
}

public sealed record SwatchVM(int Index, Color Color)
{
    public SolidColorBrush Brush { get; } = new(Color);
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

    public int Slot { get; init; }
    public string Shortcut { get; init; } = "";
    public string Header => $"Слот {Slot}";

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

    public string StateText => State switch
    {
        SlotState.Reading => "читаю…",
        SlotState.Writing => "записую…",
        SlotState.Synced => "✓ збігається з файлом",
        SlotState.Different => "≠ відрізняється від файлу",
        SlotState.NotAssigned => "профіль не призначено",
        SlotState.ReadFailed => "✗ не вдалося прочитати",
        _ => "не прочитано",
    };

    public Brush StateBrush => State switch
    {
        SlotState.Synced => new SolidColorBrush(Color.FromRgb(0x5E, 0xD0, 0x6A)),
        SlotState.Different => new SolidColorBrush(Color.FromRgb(0xF0, 0xB4, 0x3C)),
        SlotState.ReadFailed => new SolidColorBrush(Color.FromRgb(0xF0, 0x5A, 0x5A)),
        SlotState.Reading or SlotState.Writing => new SolidColorBrush(Color.FromRgb(0x6C, 0xB6, 0xFF)),
        _ => new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)),
    };
}
