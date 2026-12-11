using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using Microsoft.Win32;

using Windows.ApplicationModel;

using WolverineTool.Helpers;
using WolverineTool.Interfaces;
using WolverineTool.Localization;
using WolverineTool.Models.Enums;
using WolverineTool.Models.Settings;
using WolverineTool.ViewModels;

namespace WolverineTool.Views
{
    /// <summary>
    /// Language and theme apply immediately (live preview). Everything else — paths (typed, pasted or
    /// picked), numbers and options — is applied with «Save» (or Enter in a field).
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private readonly ISettingsService settings;
        private readonly IAppPaths paths;
        private readonly IAppLog log;
        private readonly IThemeService theme;
        private readonly IBackupService backup;
        private readonly IDataMoveService dataMove;
        private readonly IAppRestartService restart;
        private readonly IShellService shell;
        private bool loading = true;

        public SettingsWindow(
            ISettingsService settings,
            IAppPaths paths,
            IAppLog log,
            IThemeService theme,
            IBackupService backup,
            IDataMoveService dataMove,
            IAppRestartService restart,
            IShellService shell)
        {
            this.settings = settings;
            this.paths = paths;
            this.log = log;
            this.theme = theme;
            this.backup = backup;
            this.dataMove = dataMove;
            this.restart = restart;
            this.shell = shell;

            this.InitializeComponent();

            this.LanguageCombo.ItemsSource = new[]
            {
                new Option("system", () => Loc.T("Set.System")),
                new Option("en", "English"),
                new Option("uk", "Українська"),
            };

            this.LanguageCombo.SelectedValue = settings.Current.Language;

            this.ThemeCombo.ItemsSource = new[]
            {
                new Option("system", () => Loc.T("Set.System")),
                new Option("light", () => Loc.T("Set.ThemeLight")),
                new Option("dark", () => Loc.T("Set.ThemeDark")),
            };

            this.ThemeCombo.SelectedValue = settings.Current.Theme;

            this.LoadFields();
            this.RenderVersion();
            Loc.Changed += this.RenderVersion;
            this.Closed += (_, _) => Loc.Changed -= this.RenderVersion;
            this.Closing += this.SettingsWindow_Closing;
            this.loading = false;
            this.UpdateDirty();
        }

        private static string? PickFolder(Window owner, string initial)
        {
            var dialog = new OpenFolderDialog();

            if (Directory.Exists(initial))
                dialog.InitialDirectory = initial;

            if (dialog.ShowDialog(owner) == true)
                return dialog.FolderName;

            return null;
        }

        private void LoadFields()
        {
            var current = this.settings.Current;
            this.loading = true;
            this.AutoReconnectCheck.IsChecked = current.AutoReconnect;
            this.VerboseCheck.IsChecked = current.VerboseLogging;
            this.DataFolderBox.Text = this.paths.DataDir;
            this.BackupFolderBox.Text = this.paths.BackupDir;
            this.LogsFolderBox.Text = this.paths.LogsDir;
            this.LogDaysBox.Text = current.LogRetentionDays.ToString();
            this.KeepBox.Text = current.BackupKeepCount.ToString();
            this.AutoBackupCheck.IsChecked = current.AutoBackup;
            this.AutoBackupDaysBox.Text = current.AutoBackupDays.ToString();
            this.RenderLastBackup();
            this.loading = false;
        }

        private void RenderVersion()
        {
            var version = Package.Current.Id.Version;
            var app = $"{version.Major}.{version.Minor}.{version.Build}";
            this.VersionText.Text = Loc.F("Set.Version", app);
            this.RenderAbout(app);
            this.RenderLastBackup();
        }

        private void RenderLastBackup()
        {
            if (this.settings.Current.LastBackupAt is { } last)
                this.LastBackupText.Text = Loc.F("Set.LastBackup", last.ToString("yyyy-MM-dd HH:mm"));
            else
                this.LastBackupText.Text = Loc.T("Set.LastBackupNever");
        }

        /// <summary>App + firmware versions (last seen on a healthy connect), latest from Razer, and what the app was tested with.</summary>
        private void RenderAbout(string appVersion)
        {
            this.AboutGrid.Children.Clear();
            this.AboutGrid.RowDefinitions.Clear();
            this.AddAboutRow(Loc.T("Set.AppVersionLabel"), appVersion);

            var seen = this.settings.Current.LastSeenFirmware();
            var latest = this.settings.Current.LatestFirmware;

            if (seen == null)
            {
                this.AddAboutRow(Loc.T("Set.ControllerLabel"), Loc.T("Set.NotSeen"));
            }
            else
            {
                this.AddAboutRow(Loc.T("Set.ControllerLabel"), $"{seen.Name}  ·  {Loc.F("Set.LastSeen", seen.SeenAt.ToString("yyyy-MM-dd HH:mm"))}");
                this.AddAboutRow(Loc.T("Set.FwController"), DescribeFirmware(seen.Controller, TestedFirmware.Controller, latest?.Controller));
                this.AddAboutRow(Loc.T("Set.FwRadio"), DescribeFirmware(seen.Radio, TestedFirmware.Radio, latest?.Radio));
                this.AddAboutRow(Loc.T("Set.FwDongle"), DescribeFirmware(seen.Dongle, TestedFirmware.Dongle, latest?.Dongle));
            }

            if (latest != null)
                this.AddAboutRow(Loc.T("Set.LatestFromRazer"), Loc.F("Set.LatestFromRazerValue", latest.SeenAt.ToString("yyyy-MM-dd HH:mm")));

            this.TestedWithText.Text = Loc.F("Set.TestedWith", TestedFirmware.Controller, TestedFirmware.Radio, TestedFirmware.Dongle);
        }

        /// <summary>"2.4.0.0  ✓  · latest" — tested or not, and how it compares to Razer's latest.</summary>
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

        private void AddAboutRow(string label, string value)
        {
            var row = this.AboutGrid.RowDefinitions.Count;
            this.AboutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var labelBlock = new TextBlock { Text = label, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 2) };
            var valueBlock = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(labelBlock, row);
            Grid.SetRow(valueBlock, row);
            Grid.SetColumn(valueBlock, 1);
            this.AboutGrid.Children.Add(labelBlock);
            this.AboutGrid.Children.Add(valueBlock);
        }

        private void Language_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (this.loading || this.LanguageCombo.SelectedValue is not string language)
                return;

            this.settings.Current.Language = language;
            this.settings.Save();
            this.log.Write($"settings: language = {language}");

            // Switches the whole UI live, no restart.
            Loc.Apply(language);
        }

        private void Theme_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (this.loading || this.ThemeCombo.SelectedValue is not string selected)
                return;

            this.settings.Current.Theme = selected;
            this.settings.Save();
            this.theme.Apply(selected);
            this.log.Write($"settings: theme = {selected}");
        }

        private bool IsDirty()
        {
            var current = this.settings.Current;

            return this.AutoReconnectCheck.IsChecked != current.AutoReconnect
                || this.VerboseCheck.IsChecked != current.VerboseLogging
                || this.LogDaysBox.Text.Trim() != current.LogRetentionDays.ToString()
                || this.AutoBackupCheck.IsChecked != current.AutoBackup
                || this.KeepBox.Text.Trim() != current.BackupKeepCount.ToString()
                || this.AutoBackupDaysBox.Text.Trim() != current.AutoBackupDays.ToString()
                || !PathHelper.SamePath(this.BackupFolderBox.Text, this.paths.BackupDir)
                || !PathHelper.SamePath(this.DataFolderBox.Text, this.paths.DataDir);
        }

        private void UpdateDirty()
        {
            var dirty = this.IsDirty();
            this.SaveButton.IsEnabled = dirty;

            if (dirty)
                this.UnsavedText.Visibility = Visibility.Visible;
            else
                this.UnsavedText.Visibility = Visibility.Collapsed;
        }

        private void Field_Changed(object sender, RoutedEventArgs e)
        {
            if (!this.loading)
                this.UpdateDirty();
        }

        private void Field_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            e.Handled = true;

            if (this.IsDirty())
                this.TrySave();
        }

        private void Digits_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private void Digits_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetData(typeof(string)) is not string text || !text.Trim().All(char.IsDigit))
                e.CancelCommand();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            this.TrySave();
        }

        private void ShowError(string text)
        {
            MessageDialog.Show(this, text, kind: DialogKind.Error);
        }

        /// <summary>Shows the error and puts the cursor into the field; always returns false.</summary>
        private bool Reject(string text, Control field)
        {
            this.ShowError(text);
            field.Focus();

            return false;
        }

        /// <summary>Validate and apply all pending changes. Returns false if something is wrong (nothing applied then).</summary>
        private bool TrySave()
        {
            if (!int.TryParse(this.KeepBox.Text.Trim(), out var keep) || keep < 0 || keep > AppSettings.MaxBackupKeepCount)
                return this.Reject(Loc.T("Set.KeepInvalid"), this.KeepBox);

            if (!int.TryParse(this.AutoBackupDaysBox.Text.Trim(), out var days) || days < 1 || days > AppSettings.MaxAutoBackupDays)
                return this.Reject(Loc.T("Set.DaysInvalid"), this.AutoBackupDaysBox);

            if (!int.TryParse(this.LogDaysBox.Text.Trim(), out var logDays) || logDays < 1 || logDays > AppSettings.MaxLogRetentionDays)
                return this.Reject(Loc.T("Set.LogDaysInvalid"), this.LogDaysBox);

            var backupDir = PathHelper.NormalizeTyped(this.BackupFolderBox.Text);

            if (string.IsNullOrWhiteSpace(backupDir) || !Path.IsPathFullyQualified(backupDir))
                return this.Reject(Loc.T("Set.PathInvalid"), this.BackupFolderBox);

            if (!this.EnsureBackupFolder(backupDir))
                return false;

            var dataDir = PathHelper.NormalizeTyped(this.DataFolderBox.Text);

            if (string.IsNullOrWhiteSpace(dataDir) || !Path.IsPathFullyQualified(dataDir))
                return this.Reject(Loc.T("Set.PathInvalid"), this.DataFolderBox);

            var current = this.settings.Current;
            current.AutoReconnect = this.AutoReconnectCheck.IsChecked == true;
            current.VerboseLogging = this.VerboseCheck.IsChecked == true;
            var logDaysChanged = current.LogRetentionDays != logDays;
            current.LogRetentionDays = logDays;
            current.BackupKeepCount = keep;
            current.AutoBackup = this.AutoBackupCheck.IsChecked == true;
            current.AutoBackupDays = days;

            if (!PathHelper.SamePath(backupDir, this.paths.BackupDir))
                current.BackupDir = CustomOrNull(backupDir, this.paths.DefaultBackupDir);

            this.settings.Save();
            this.log.Write($"settings saved: auto-reconnect={current.AutoReconnect}, verbose={current.VerboseLogging}, logs {logDays} d, keep={keep}, auto-backup={current.AutoBackup} every {days} d, backup folder={this.paths.BackupDir}");

            if (logDaysChanged)
                this.log.ApplyRetention();

            // Re-render normalized values; the typed data folder is put back below.
            this.LoadFields();

            if (!PathHelper.SamePath(dataDir, this.paths.DataDir))
            {
                this.DataFolderBox.Text = dataDir;

                // Copies the data and restarts the app (asks first).
                this.ChangeDataFolder(dataDir);
            }

            this.UpdateDirty();

            return true;
        }

        /// <summary>A changed backup folder must exist: offer to create it.</summary>
        private bool EnsureBackupFolder(string backupDir)
        {
            if (PathHelper.SamePath(backupDir, this.paths.BackupDir) || Directory.Exists(backupDir))
                return true;

            var answer = MessageDialog.Show(this, Loc.F("Set.CreateFolder", backupDir), DialogButtons.OkCancel, DialogKind.Question, primaryText: Loc.T("Set.CreateFolderBtn"));

            if (answer != DialogAnswer.Ok)
                return false;

            try
            {
                Directory.CreateDirectory(backupDir);

                return true;
            }
            catch (Exception ex)
            {
                this.ShowError(Loc.F("Set.CreateFolderFailed", ex.Message));

                return false;
            }
        }

        /// <summary>Settings keep null for the default folder, so it follows the data folder.</summary>
        private static string? CustomOrNull(string path, string defaultPath)
        {
            if (PathHelper.SamePath(path, defaultPath))
                return null;

            return path;
        }

        private void SettingsWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (!this.IsDirty())
                return;

            var answer = MessageDialog.Show(this, Loc.T("Set.SaveChangesQ"), DialogButtons.YesNoCancel, DialogKind.Question, primaryText: Loc.T("Set.Save"), secondaryText: Loc.T("Set.DontSave"));

            if (answer == DialogAnswer.Cancel || (answer == DialogAnswer.Yes && !this.TrySave()))
                e.Cancel = true;
        }

        private void BrowseDataFolder_Click(object sender, RoutedEventArgs e)
        {
            var picked = PickFolder(this, PathHelper.NormalizeTyped(this.DataFolderBox.Text));

            if (picked != null)
                this.DataFolderBox.Text = picked;
        }

        private void DefaultDataFolder_Click(object sender, RoutedEventArgs e)
        {
            this.DataFolderBox.Text = this.paths.DefaultDataDir;
        }

        private void ChangeDataFolder(string newDir)
        {
            newDir = Path.GetFullPath(newDir);

            if (PathHelper.SamePath(newDir, this.paths.DataDir) || !this.restart.CanRestart())
                return;

            if (PathHelper.IsInside(newDir, this.paths.DataDir))
            {
                this.ShowError(Loc.T("Set.MoveInside"));

                return;
            }

            var newProfiles = Path.Combine(newDir, "profiles");
            var hasData = Directory.Exists(Path.Combine(newProfiles, "library"));
            var move = false;

            if (hasData)
            {
                if (MessageDialog.Show(this, Loc.F("Set.DataExists", newDir), DialogButtons.OkCancel, DialogKind.Question, primaryText: Loc.T("Set.UseBtn")) != DialogAnswer.Ok)
                    return;
            }
            else
            {
                var answer = MessageDialog.Show(this, Loc.F("Set.MoveData", newDir), DialogButtons.YesNoCancel, DialogKind.Question, primaryText: Loc.T("Set.MoveDataBtn"), secondaryText: Loc.T("Set.CopyDataBtn"));

                if (answer == DialogAnswer.Cancel)
                    return;

                move = answer == DialogAnswer.Yes;
            }

            try
            {
                if (move && !this.MoveData(newDir))
                    return;

                if (!move && !hasData && Directory.Exists(this.paths.ProfilesDir))
                    DirectoryCopy.Copy(this.paths.ProfilesDir, newProfiles);

                this.log.Write($"settings: data folder {this.paths.DataDir} -> {newDir} ({DescribeDataChange(hasData, move)})");
                this.settings.Current.DataDir = CustomOrNull(newDir, this.paths.DefaultDataDir);
                this.settings.Save();
                this.restart.Restart();
            }
            catch (Exception ex)
            {
                this.ShowError(ex.Message);
            }
        }

        private static string DescribeDataChange(bool hasData, bool move)
        {
            if (hasData)
                return "existing data";

            if (move)
                return "moved";

            return "copied";
        }

        /// <summary>Copy + verify into the new folder; the old copy is removed after the restart.</summary>
        private bool MoveData(string newDir)
        {
            Directory.CreateDirectory(newDir);
            Mouse.OverrideCursor = Cursors.Wait;
            string? error;

            try
            {
                error = this.dataMove.CopyAndVerify(this.paths.DataDir, newDir);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }

            if (error == null)
                return true;

            this.log.Write("data move aborted: " + error);
            this.ShowError(Loc.F("Set.MoveFailed", error));

            return false;
        }

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            this.shell.OpenFolder(this.paths.DataDir);
        }

        private void BrowseBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            var picked = PickFolder(this, PathHelper.NormalizeTyped(this.BackupFolderBox.Text));

            if (picked != null)
                this.BackupFolderBox.Text = picked;
        }

        private void DefaultBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            this.BackupFolderBox.Text = this.paths.DefaultBackupDir;
        }

        private void OpenBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            this.shell.OpenFolder(this.paths.BackupDir);
        }

        private void BackupNow_Click(object sender, RoutedEventArgs e)
        {
            // Back up into the folder that is shown.
            if (this.IsDirty() && !this.TrySave())
                return;

            try
            {
                var zip = this.backup.BackupNow();
                this.RenderLastBackup();
                MessageDialog.Show(this, Loc.F("Set.BackupDone", zip), kind: DialogKind.Success);
            }
            catch (Exception ex)
            {
                this.log.Write("backup failed: " + ex);
                MessageDialog.Show(this, Loc.F("Set.BackupFailed", ex.Message), kind: DialogKind.Error);
            }
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = $"{Loc.T("Set.BackupFileType")} (*.zip)|*.zip" };

            if (Directory.Exists(this.paths.BackupDir))
                dialog.InitialDirectory = this.paths.BackupDir;

            if (dialog.ShowDialog(this) != true || !this.restart.CanRestart())
                return;

            if (MessageDialog.Show(this, Loc.F("Set.RestoreConfirm", dialog.FileName), DialogButtons.OkCancel, DialogKind.Warning, primaryText: Loc.T("Set.RestoreBtn")) != DialogAnswer.Ok)
                return;

            try
            {
                var safety = this.backup.RestoreBackup(dialog.FileName);
                this.log.Write($"restored from {dialog.FileName}; previous data in {safety}");
                MessageDialog.Show(this, Loc.F("Set.RestoreDone", safety), kind: DialogKind.Success);
                this.restart.Restart();
            }
            catch (Exception ex)
            {
                this.log.Write("restore failed: " + ex);
                MessageDialog.Show(this, Loc.F("Set.RestoreFailed", ex.Message), kind: DialogKind.Error);
            }
        }

        private void OpenLogs_Click(object sender, RoutedEventArgs e)
        {
            this.shell.OpenFolder(this.paths.LogsDir);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}