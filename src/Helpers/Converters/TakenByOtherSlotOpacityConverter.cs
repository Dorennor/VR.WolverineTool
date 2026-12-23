using System.Globalization;
using System.Windows.Data;

namespace VR.WolverineTool.Helpers.Converters
{
    /// <summary>
    /// [profile.AssignedSlot, slot.Slot] → opacity for an item in a slot's profile list:
    /// dimmed when the profile already belongs to ANOTHER slot (it can't be picked there).
    /// </summary>
    public class TakenByOtherSlotOpacityConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values.Length > 1 && values[0] is int assigned && values[1] is int slot && assigned != slot)
                return 0.4;

            return 1.0;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}