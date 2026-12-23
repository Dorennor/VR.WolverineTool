using System.Windows;
using System.Windows.Threading;

using VR.WolverineTool.Localization;

namespace VR.WolverineTool
{
    /// <summary>The controller's serial number in the controller row: selectable, with a copy button.</summary>
    public partial class MainWindow
    {
        private static readonly TimeSpan CopiedFeedback = TimeSpan.FromSeconds(1.5);

        private void CopySerial_Click(object sender, RoutedEventArgs e)
        {
            var serial = this.SerialBox.Text;

            if (string.IsNullOrWhiteSpace(serial))
                return;

            try
            {
                Clipboard.SetText(serial);
            }
            catch (Exception ex)
            {
                // The clipboard can be locked by another program for a moment.
                this.Log("copy serial failed: " + ex.Message);

                return;
            }

            // A check mark and "Copied" for a moment, then back to the copy icon.
            this.CopySerialButton.Content = "";
            this.CopySerialButton.ToolTip = Loc.T("H.Copied");
            var timer = new DispatcherTimer { Interval = CopiedFeedback };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                this.CopySerialButton.Content = "";
                this.CopySerialButton.SetResourceReference(ToolTipProperty, "H.CopySerial");
            };
            timer.Start();
        }
    }
}