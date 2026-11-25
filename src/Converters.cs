using System.Globalization;
using System.Windows.Data;

namespace WolverineTool;

/// <summary>
/// [profile.AssignedSlot, slot.Slot] → opacity for an item in a slot's profile list:
/// dimmed when the profile already belongs to ANOTHER slot (it can't be picked there).
/// </summary>
public sealed class TakenByOtherSlotOpacityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var assigned = values.Length > 0 ? values[0] as int? : null;
        var slot = values.Length > 1 && values[1] is int s ? s : 0;
        return assigned is int a && a != slot ? 0.4 : 1.0;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
