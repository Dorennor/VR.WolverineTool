using System.IO;
using System.Net.Http;
using System.Windows;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Models.Updates;

namespace VR.WolverineTool
{
    /// <summary>New versions of the app: check on start, offer, download, install.</summary>
    public partial class MainWindow
    {
        private const int BusyCheckMs = 200;

        private AppUpdate? appUpdate;

        private async Task CheckAppUpdateAsync()
        {
            this.appUpdates.DeleteDownloads();

            if (!this.settings.Current.CheckForUpdates)
                return;

            try
            {
                this.ShowAppUpdate(await this.appUpdates.FindAsync(AppVersion.Current, CancellationToken.None));
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                // Nobody asked for this check, so it fails quietly.
                this.Log("app update check failed: " + ex.Message);
            }
        }

        private void ShowAppUpdate(AppUpdate? update)
        {
            this.appUpdate = update;

            if (update == null)
            {
                this.UpdateButton.Visibility = Visibility.Collapsed;

                return;
            }

            this.UpdateButton.Content = Loc.F("Upd.Button", update.Version);
            this.UpdateButton.Visibility = Visibility.Visible;
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            var window = this.windows.CreateAboutWindow();
            window.Owner = this;
            window.ShowDialog();

            if (window.FoundUpdate is not { } update)
                return;

            this.ShowAppUpdate(update);
            this.Update_Click(sender, e);
        }

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            // Disabled: it is being downloaded already.
            if (this.appUpdate is not { } update || !this.UpdateButton.IsEnabled)
                return;

            // A copied folder has no installer to update it: the release page is all that can be offered.
            if (!this.appUpdates.CanInstall)
            {
                if (this.Ask(Loc.F("Upd.Manual", update.Version, update.Notes), primary: Loc.T("Upd.OpenPage")) == DialogAnswer.Ok)
                    this.shell.OpenUrl(update.Page.AbsoluteUri);

                return;
            }

            if (this.Ask(Loc.F("Upd.Ask", update.Version, update.Notes), primary: Loc.T("Upd.Install")) != DialogAnswer.Ok)
                return;

            this.UpdateButton.IsEnabled = false;

            try
            {
                var progress = new Progress<int>(percent => this.UpdateButton.Content = Loc.F("Upd.Downloading", percent));
                var setup = await this.appUpdates.DownloadAsync(update, progress, CancellationToken.None);

                // The installer must not close the app while it works with the controller.
                while (this.IsBusy)
                    await Task.Delay(BusyCheckMs);

                this.InstallAppUpdate(update, setup);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
            {
                this.Log("app update download failed: " + ex.Message);
                this.Tell(Loc.F("Upd.DownloadFailed", ex.Message), DialogKind.Warning);
            }
            finally
            {
                this.UpdateButton.IsEnabled = true;
                this.UpdateButton.Content = Loc.F("Upd.Button", update.Version);
            }
        }

        private void InstallAppUpdate(AppUpdate update, string setup)
        {
            if (!this.appUpdates.TryInstall(update, setup))
            {
                this.Tell(Loc.T("Upd.InstallFailed"), DialogKind.Warning);

                return;
            }

            // Unsaved edits come back as a draft in the new version.
            this.SaveSession();
            Application.Current.Shutdown();
        }
    }
}
