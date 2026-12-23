using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models.Settings;
using VR.WolverineTool.Models.Updates;

namespace VR.WolverineTool.Views
{
    /// <summary>Version, update check, controller firmware, licences and credits.</summary>
    public partial class AboutWindow : Window
    {
        private const string ProjectPage = "https://github.com/Dorennor/VR.WolverineTool";

        private static readonly Uri IconUri = new("pack://application:,,,/Assets/app.ico");

        private readonly ISettingsService settings;
        private readonly IAppUpdateService updates;
        private readonly IShellService shell;
        private readonly IAppLog log;
        private readonly CancellationTokenSource closed = new();

        public AboutWindow(ISettingsService settings, IAppUpdateService updates, IShellService shell, IAppLog log)
        {
            this.settings = settings;
            this.updates = updates;
            this.shell = shell;
            this.log = log;

            this.InitializeComponent();

            // The largest picture in the icon: WPF would take the smallest one.
            this.Logo.Source = BitmapDecoder.Create(IconUri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth);
            this.VersionText.Text = Loc.F("About.Version", AppVersion.Current);
            this.RenderFirmware();
            this.Closed += (_, _) => this.closed.Cancel();
        }

        /// <summary>An update found here; the main window offers it after this one has closed.</summary>
        public AppUpdate? FoundUpdate { get; private set; }

        /// <summary>"2.4.0.0  ✓  · latest": tested or not, and how it compares to Razer's latest.</summary>
        /// <summary>PC mode doesn't report the controller's name, so it may be unknown.</summary>
        private static string DescribeSeen(FirmwareRecord seen)
        {
            var time = Loc.F("Set.LastSeen", seen.SeenAt.ToString("yyyy-MM-dd HH:mm"));

            if (string.IsNullOrEmpty(seen.Name))
                return time;

            return $"{seen.Name}  ·  {time}";
        }

        private static string DescribeFirmware(string version, string tested, string? newest)
        {
            if (string.IsNullOrEmpty(version))
                return "—";

            var text = version + "  " + Loc.T("Set.Untested");

            if (version == tested)
                text = version + "  ✓";

            if (newest != null && FirmwareVersion.IsNewer(newest, version))
                text += "  " + Loc.F("Set.NewerAvailable", newest);
            else if (!string.IsNullOrEmpty(newest) && newest == version)
                text += "  · " + Loc.T("Set.IsLatest");

            return text;
        }

        /// <summary>Firmware versions as last seen on a healthy connection, compared with Razer's latest.</summary>
        private void RenderFirmware()
        {
            var seen = this.settings.Current.LastSeenFirmware();
            var latest = this.settings.Current.LatestFirmware;

            if (seen == null)
            {
                this.AddFirmwareRow(Loc.T("Set.ControllerLabel"), Loc.T("Set.NotSeen"));
            }
            else
            {
                this.AddFirmwareRow(Loc.T("Set.ControllerLabel"), DescribeSeen(seen));
                this.AddFirmwareRow(Loc.T("Set.FwController"), DescribeFirmware(seen.Controller, TestedFirmware.Controller, latest?.Controller));
                this.AddFirmwareRow(Loc.T("Set.FwRadio"), DescribeFirmware(seen.Radio, TestedFirmware.Radio, latest?.Radio));
                this.AddFirmwareRow(Loc.T("Set.FwDongle"), DescribeFirmware(seen.Dongle, TestedFirmware.Dongle, latest?.Dongle));
            }

            if (latest != null)
                this.AddFirmwareRow(Loc.T("Set.LatestFromRazer"), latest.SeenAt.ToString("yyyy-MM-dd HH:mm"));

            this.TestedWithText.Text = Loc.F("Set.TestedWith", TestedFirmware.Controller, TestedFirmware.Radio, TestedFirmware.Dongle);
        }

        private void AddFirmwareRow(string label, string value)
        {
            var row = this.FirmwareGrid.RowDefinitions.Count;
            this.FirmwareGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var labelBlock = new TextBlock { Text = label, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 2) };
            var valueBlock = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(labelBlock, row);
            Grid.SetRow(valueBlock, row);
            Grid.SetColumn(valueBlock, 1);
            this.FirmwareGrid.Children.Add(labelBlock);
            this.FirmwareGrid.Children.Add(valueBlock);
        }

        private async void Check_Click(object sender, RoutedEventArgs e)
        {
            this.CheckButton.IsEnabled = false;
            this.UpdateText.Text = Loc.T("About.Checking");

            try
            {
                this.FoundUpdate = await this.updates.FindAsync(AppVersion.Current, this.closed.Token);

                if (this.FoundUpdate != null)
                {
                    this.Close();

                    return;
                }

                this.UpdateText.Text = Loc.T("About.UpToDate");
            }
            catch (OperationCanceledException)
            {
                // The window was closed.
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                this.log.Write("app update check failed: " + ex.Message);
                this.UpdateText.Text = Loc.T("About.CheckFailed");
            }

            this.CheckButton.IsEnabled = true;
        }

        private void GitHub_Click(object sender, RoutedEventArgs e)
        {
            this.shell.OpenUrl(ProjectPage);
        }

        private void File_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string file })
                this.shell.OpenUrl(Path.Combine(AppContext.BaseDirectory, file));
        }
    }
}
