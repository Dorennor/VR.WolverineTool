using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VR.WolverineTool.Helpers
{
    /// <summary>
    /// The mouse wheel over a CLOSED ComboBox must scroll the page, not change the selection
    /// (scrolling the slot list once silently reassigned a slot to the neighbouring profile).
    /// </summary>
    public static class ComboBoxWheelFix
    {
        public static void Register()
        {
            EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnPreviewMouseWheel));
        }

        private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var combo = (ComboBox)sender;

            if (combo.IsDropDownOpen)
                return;

            e.Handled = true;

            if (VisualTreeHelper.GetParent(combo) is UIElement parent)
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = combo });
        }
    }
}