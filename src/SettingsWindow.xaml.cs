using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WolverineTool.Dialogs;
using WolverineTool.Localization;

namespace WolverineTool;

/// <summary>
/// Language and theme apply immediately (live preview). Everything else — paths (typed, pasted or
/// picked), numbers and options — is applied with «Save» (or Enter in a field).
/// </summary>
public partial class SettingsWindow : Window
{
    private bool _loading = true;

    public SettingsWindow()
    {
        InitializeComponent();
        var s = AppSettings.Current;

        LanguageCombo.ItemsSource = new[]
        {
            new Option("system", () => Loc.T("Set.System")),
            new Option("en", "English"),
            new Option("uk", "Українська"),
        };
        LanguageCombo.SelectedValue = s.Language;

        ThemeCombo.ItemsSource = new[]
        {
            new Option("system", () => Loc.T("Set.System")),
            new Option("light", () => Loc.T("Set.ThemeLight")),
            new Option("dark", () => Loc.T("Set.ThemeDark")),
        };
        ThemeCombo.SelectedValue = s.Theme;

        LoadFields();

        RenderVersion();
        Loc.Changed += RenderVersion;
        Closed += (_, _) => Loc.Changed -= RenderVersion;
        Closing += SettingsWindow_Closing;
        _loading = false;
        UpdateDirty();
    }

    private void LoadFields()
    {
        var s = AppSettings.Current;
        _loading = true;
        AutoReconnectCheck.IsChecked = s.AutoReconnect;
        VerboseCheck.IsChecked = s.VerboseLogging;
        DataFolderBox.Text = AppPaths.DataDir;
        BackupFolderBox.Text = AppPaths.BackupDir;
        LogsFolderBox.Text = AppPaths.LogsDir;
        LogDaysBox.Text = Math.Clamp(s.LogRetentionDays, 1, 365).ToString();
        KeepBox.Text = s.BackupKeepCount.ToString();
        AutoBackupCheck.IsChecked = s.AutoBackup;
        AutoBackupDaysBox.Text = Math.Max(1, s.AutoBackupDays).ToString();
        RenderLastBackup();
        _loading = false;
    }

    private void RenderVersion()
    {
        var v = global::Windows.ApplicationModel.Package.Current.Id.Version;
        var app = $"{v.Major}.{v.Minor}.{v.Build}";
        VersionText.Text = Loc.F("Set.Version", app);
        RenderAbout(app);
        RenderLastBackup();
    }

    private void RenderLastBackup() =>
        LastBackupText.Text = AppSettings.Current.LastBackupAt is { } t
            ? Loc.F("Set.LastBackup", t.ToString("yyyy-MM-dd HH:mm"))
            : Loc.T("Set.LastBackupNever");

    /// <summary>App + firmware versions (last seen on a healthy connect), latest from Razer, and what the app was tested with.</summary>
    private void RenderAbout(string appVersion)
    {
        AboutGrid.Children.Clear();
        AboutGrid.RowDefinitions.Clear();
        void Row(string label, string value)
        {
            int r = AboutGrid.RowDefinitions.Count;
            AboutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = new TextBlock { Text = label, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 2) };
            var t = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(l, r); Grid.SetRow(t, r); Grid.SetColumn(t, 1);
            AboutGrid.Children.Add(l); AboutGrid.Children.Add(t);
        }

        Row(Loc.T("Set.AppVersionLabel"), appVersion);
        var rec = AppSettings.Current.KnownFirmware.Values.OrderByDescending(x => x.SeenAt).FirstOrDefault();
        var latest = AppSettings.Current.LatestFirmware;
        if (rec == null)
        {
            Row(Loc.T("Set.ControllerLabel"), Loc.T("Set.NotSeen"));
        }
        else
        {
            string Mark(string v, string tested, string? newest)
            {
                if (string.IsNullOrEmpty(v)) return "—";
                var s = v == tested ? v + "  ✓" : v + "  " + Loc.T("Set.Untested");
                if (newest != null && Services.FirmwareUpdates.IsNewer(newest, v)) s += "  " + Loc.F("Set.NewerAvailable", newest);
                else if (!string.IsNullOrEmpty(newest) && newest == v) s += "  · " + Loc.T("Set.IsLatest");
                return s;
            }
            Row(Loc.T("Set.ControllerLabel"), $"{rec.Name}  ·  {Loc.F("Set.LastSeen", rec.SeenAt.ToString("yyyy-MM-dd HH:mm"))}");
            Row(Loc.T("Set.FwController"), Mark(rec.Controller, TestedFirmware.Controller, latest?.Controller));
            Row(Loc.T("Set.FwRadio"), Mark(rec.Radio, TestedFirmware.Radio, latest?.Radio));
            Row(Loc.T("Set.FwDongle"), Mark(rec.Dongle, TestedFirmware.Dongle, latest?.Dongle));
        }
        if (latest != null)
            Row(Loc.T("Set.LatestFromRazer"), Loc.F("Set.LatestFromRazerValue", latest.SeenAt.ToString("yyyy-MM-dd HH:mm")));
        TestedWithText.Text = Loc.F("Set.TestedWith", TestedFirmware.Controller, TestedFirmware.Radio, TestedFirmware.Dongle);
    }

    private static void OpenInExplorer(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private static string? PickFolder(Window owner, string? initial)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = Directory.Exists(initial) ? initial : "" };
        return dlg.ShowDialog(owner) == true ? dlg.FolderName : null;
    }

    // ------------------------------------------------------------ appearance (live)

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageCombo.SelectedValue is not string lang) return;
        AppSettings.Current.Language = lang;
        AppSettings.Save();
        AppLog.Write($"settings: language = {lang}");
        Loc.Apply(lang); // switches the whole UI live, no restart
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeCombo.SelectedValue is not string theme) return;
        AppSettings.Current.Theme = theme;
        AppSettings.Save();
        App.ApplyTheme(theme);
        AppLog.Write($"settings: theme = {theme}");
    }

    // ------------------------------------------------------------ pending changes + Save

    private static string Norm(string path)
    {
        var p = path.Trim().Trim('"');
        try { return Path.GetFullPath(p).TrimEnd('\\'); } catch { return p.TrimEnd('\\'); }
    }

    private static bool SamePath(string a, string b) => string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);

    private bool IsDirty()
    {
        var s = AppSettings.Current;
        return AutoReconnectCheck.IsChecked != s.AutoReconnect
            || VerboseCheck.IsChecked != s.VerboseLogging
            || LogDaysBox.Text.Trim() != Math.Clamp(s.LogRetentionDays, 1, 365).ToString()
            || AutoBackupCheck.IsChecked != s.AutoBackup
            || KeepBox.Text.Trim() != s.BackupKeepCount.ToString()
            || AutoBackupDaysBox.Text.Trim() != Math.Max(1, s.AutoBackupDays).ToString()
            || !SamePath(BackupFolderBox.Text, AppPaths.BackupDir)
            || !SamePath(DataFolderBox.Text, AppPaths.DataDir);
    }

    private void UpdateDirty()
    {
        var dirty = IsDirty();
        SaveButton.IsEnabled = dirty;
        UnsavedText.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Field_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        UpdateDirty();
    }

    private void Field_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (IsDirty()) TrySave();
    }

    private void Digits_PreviewTextInput(object sender, TextCompositionEventArgs e) => e.Handled = !e.Text.All(char.IsDigit);

    private void Digits_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(typeof(string)) is not string t || !t.Trim().All(char.IsDigit)) e.CancelCommand();
    }

    private void Save_Click(object sender, RoutedEventArgs e) => TrySave();

    private void Error(string text) => MessageDialog.Show(this, text, kind: DialogKind.Error);

    /// <summary>Validate and apply all pending changes. Returns false if something is wrong (nothing applied then).</summary>
    private bool TrySave()
    {
        if (!int.TryParse(KeepBox.Text.Trim(), out var keep) || keep < 0 || keep > 9999)
        { Error(Loc.T("Set.KeepInvalid")); KeepBox.Focus(); return false; }
        if (!int.TryParse(AutoBackupDaysBox.Text.Trim(), out var days) || days < 1 || days > 365)
        { Error(Loc.T("Set.DaysInvalid")); AutoBackupDaysBox.Focus(); return false; }
        if (!int.TryParse(LogDaysBox.Text.Trim(), out var logDays) || logDays < 1 || logDays > 365)
        { Error(Loc.T("Set.LogDaysInvalid")); LogDaysBox.Focus(); return false; }

        // backup folder: must exist (offer to create it)
        var backup = Norm(BackupFolderBox.Text);
        if (string.IsNullOrWhiteSpace(backup) || !Path.IsPathFullyQualified(backup))
        { Error(Loc.T("Set.PathInvalid")); BackupFolderBox.Focus(); return false; }
        if (!SamePath(backup, AppPaths.BackupDir) && !Directory.Exists(backup))
        {
            if (MessageDialog.Show(this, Loc.F("Set.CreateFolder", backup), DialogButtons.OkCancel, DialogKind.Question,
                    primaryText: Loc.T("Set.CreateFolderBtn")) != DialogAnswer.Ok) return false;
            try { Directory.CreateDirectory(backup); }
            catch (Exception ex) { Error(Loc.F("Set.CreateFolderFailed", ex.Message)); return false; }
        }

        var data = Norm(DataFolderBox.Text);
        if (string.IsNullOrWhiteSpace(data) || !Path.IsPathFullyQualified(data))
        { Error(Loc.T("Set.PathInvalid")); DataFolderBox.Focus(); return false; }

        var s = AppSettings.Current;
        s.AutoReconnect = AutoReconnectCheck.IsChecked == true;
        s.VerboseLogging = VerboseCheck.IsChecked == true;
        var logDaysChanged = s.LogRetentionDays != logDays;
        s.LogRetentionDays = logDays;
        s.BackupKeepCount = keep;
        s.AutoBackup = AutoBackupCheck.IsChecked == true;
        s.AutoBackupDays = days;
        if (!SamePath(backup, AppPaths.BackupDir))
            s.BackupDir = SamePath(backup, AppPaths.DefaultBackupDir) ? null : backup;
        AppSettings.Save();
        AppLog.Write($"settings saved: auto-reconnect={s.AutoReconnect}, verbose={s.VerboseLogging}, logs {logDays} d, keep={keep}, " +
                     $"auto-backup={s.AutoBackup} every {days} d, backup folder={AppPaths.BackupDir}");

        if (logDaysChanged) AppLog.ApplyRetention();
        LoadFields();          // re-render normalized values (keeps the typed data folder below)
        if (!SamePath(data, AppPaths.DataDir))
        {
            DataFolderBox.Text = data;
            ChangeDataFolder(data); // copies the data and restarts the app (asks first)
        }
        UpdateDirty();
        return true;
    }

    private void SettingsWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!IsDirty()) return;
        var answer = MessageDialog.Show(this, Loc.T("Set.SaveChangesQ"), DialogButtons.YesNoCancel, DialogKind.Question,
            primaryText: Loc.T("Set.Save"), secondaryText: Loc.T("Set.DontSave"));
        if (answer == DialogAnswer.Cancel || (answer == DialogAnswer.Yes && !TrySave())) e.Cancel = true;
    }

    // ------------------------------------------------------------ data folder

    private void BrowseDataFolder_Click(object sender, RoutedEventArgs e)
    {
        var picked = PickFolder(this, Norm(DataFolderBox.Text));
        if (picked != null) DataFolderBox.Text = picked;
    }

    private void DefaultDataFolder_Click(object sender, RoutedEventArgs e) => DataFolderBox.Text = AppPaths.DefaultDataDir;

    private void ChangeDataFolder(string newDir)
    {
        newDir = Path.GetFullPath(newDir);
        if (string.Equals(newDir.TrimEnd('\\'), AppPaths.DataDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        if (App.CanRestart?.Invoke() == false) return;

        if (Storage.DataMove.IsInside(newDir, AppPaths.DataDir))
        {
            Error(Loc.T("Set.MoveInside"));
            return;
        }

        var newProfiles = Path.Combine(newDir, "profiles");
        bool hasData = Directory.Exists(Path.Combine(newProfiles, "library"));
        bool move = false;
        if (hasData)
        {
            if (MessageDialog.Show(this, Loc.F("Set.DataExists", newDir), DialogButtons.OkCancel, DialogKind.Question,
                    primaryText: Loc.T("Set.UseBtn")) != DialogAnswer.Ok) return;
        }
        else
        {
            var a = MessageDialog.Show(this, Loc.F("Set.MoveData", newDir), DialogButtons.YesNoCancel, DialogKind.Question,
                primaryText: Loc.T("Set.MoveDataBtn"), secondaryText: Loc.T("Set.CopyDataBtn"));
            if (a == DialogAnswer.Cancel) return;
            move = a == DialogAnswer.Yes;
        }

        try
        {
            if (move)
            {
                Directory.CreateDirectory(newDir);
                Mouse.OverrideCursor = Cursors.Wait;
                string? error;
                try { error = Storage.DataMove.CopyAndVerify(AppPaths.DataDir, newDir, AppLog.Write); }
                finally { Mouse.OverrideCursor = null; }
                if (error != null)
                {
                    AppLog.Write("data move aborted: " + error);
                    Error(Loc.F("Set.MoveFailed", error));
                    return;
                }
            }
            else if (!hasData && Directory.Exists(AppPaths.ProfilesDir))
                DataTools.CopyDirectory(AppPaths.ProfilesDir, newProfiles);
            AppLog.Write($"settings: data folder {AppPaths.DataDir} -> {newDir} ({(hasData ? "existing data" : move ? "moved" : "copied")})");
            AppSettings.Current.DataDir = string.Equals(newDir, AppPaths.DefaultDataDir, StringComparison.OrdinalIgnoreCase) ? null : newDir;
            AppSettings.Save();
            App.Restart();
        }
        catch (Exception ex)
        {
            Error(ex.Message);
        }
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => OpenInExplorer(AppPaths.DataDir);

    // ------------------------------------------------------------ backup

    private void BrowseBackupFolder_Click(object sender, RoutedEventArgs e)
    {
        var picked = PickFolder(this, Norm(BackupFolderBox.Text));
        if (picked != null) BackupFolderBox.Text = picked;
    }

    private void DefaultBackupFolder_Click(object sender, RoutedEventArgs e) => BackupFolderBox.Text = AppPaths.DefaultBackupDir;

    private void OpenBackupFolder_Click(object sender, RoutedEventArgs e) => OpenInExplorer(AppPaths.BackupDir);

    private void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        if (IsDirty() && !TrySave()) return; // back up into the folder that is shown
        try
        {
            var zip = DataTools.BackupNow(AppLog.Write);
            RenderLastBackup();
            MessageDialog.Show(this, Loc.F("Set.BackupDone", zip), kind: DialogKind.Success);
        }
        catch (Exception ex)
        {
            AppLog.Write("backup failed: " + ex);
            MessageDialog.Show(this, Loc.F("Set.BackupFailed", ex.Message), kind: DialogKind.Error);
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = $"{Loc.T("Set.BackupFileType")} (*.zip)|*.zip",
            InitialDirectory = Directory.Exists(AppPaths.BackupDir) ? AppPaths.BackupDir : "",
        };
        if (dlg.ShowDialog(this) != true) return;
        if (App.CanRestart?.Invoke() == false) return;
        if (MessageDialog.Show(this, Loc.F("Set.RestoreConfirm", dlg.FileName), DialogButtons.OkCancel, DialogKind.Warning,
                primaryText: Loc.T("Set.RestoreBtn")) != DialogAnswer.Ok) return;
        try
        {
            var safety = DataTools.RestoreBackup(dlg.FileName);
            AppLog.Write($"restored from {dlg.FileName}; previous data in {safety}");
            MessageDialog.Show(this, Loc.F("Set.RestoreDone", safety), kind: DialogKind.Success);
            App.Restart();
        }
        catch (Exception ex)
        {
            AppLog.Write("restore failed: " + ex);
            MessageDialog.Show(this, Loc.F("Set.RestoreFailed", ex.Message), kind: DialogKind.Error);
        }
    }

    // ------------------------------------------------------------ misc

    private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenInExplorer(AppPaths.LogsDir);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
