using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using WolverineTool.Dialogs;
using WolverineTool.Localization;

namespace WolverineTool;

public partial class SettingsWindow : Window
{
    private readonly bool _loading = true;
    private readonly string _languageAtOpen;

    public SettingsWindow()
    {
        InitializeComponent();
        var s = AppSettings.Current;
        _languageAtOpen = s.Language;

        LanguageCombo.ItemsSource = new[]
        {
            new Option("system", Loc.T("Set.System")),
            new Option("en", "English"),
            new Option("uk", "Українська"),
        };
        LanguageCombo.SelectedValue = s.Language;

        ThemeCombo.ItemsSource = new[]
        {
            new Option("system", Loc.T("Set.System")),
            new Option("light", Loc.T("Set.ThemeLight")),
            new Option("dark", Loc.T("Set.ThemeDark")),
        };
        ThemeCombo.SelectedValue = s.Theme;

        VerboseCheck.IsChecked = s.VerboseLogging;
        RefreshPaths();

        var v = global::Windows.ApplicationModel.Package.Current.Id.Version;
        VersionText.Text = Loc.F("Set.Version", $"{v.Major}.{v.Minor}.{v.Build}");
        _loading = false;
    }

    private void RefreshPaths()
    {
        DataFolderBox.Text = AppPaths.DataDir;
        BackupFolderBox.Text = AppPaths.BackupDir;
        LogsFolderBox.Text = AppPaths.LogsDir;
    }

    private static void OpenInExplorer(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private static string? PickFolder(Window owner, string? initial)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = initial ?? "" };
        return dlg.ShowDialog(owner) == true ? dlg.FolderName : null;
    }

    // ------------------------------------------------------------ appearance

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageCombo.SelectedValue is not string lang) return;
        AppSettings.Current.Language = lang;
        AppSettings.Save();
        AppLog.Write($"settings: language = {lang}");
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeCombo.SelectedValue is not string theme) return;
        AppSettings.Current.Theme = theme;
        AppSettings.Save();
        App.ApplyTheme(theme);
        AppLog.Write($"settings: theme = {theme}");
    }

    private void Verbose_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        AppSettings.Current.VerboseLogging = VerboseCheck.IsChecked == true;
        AppSettings.Save();
        AppLog.Write($"settings: verbose logging = {AppSettings.Current.VerboseLogging}");
    }

    // ------------------------------------------------------------ data folder

    private void BrowseDataFolder_Click(object sender, RoutedEventArgs e)
    {
        var picked = PickFolder(this, AppPaths.DataDir);
        if (picked != null) ChangeDataFolder(picked);
    }

    private void DefaultDataFolder_Click(object sender, RoutedEventArgs e) => ChangeDataFolder(AppPaths.DefaultDataDir);

    private void ChangeDataFolder(string newDir)
    {
        newDir = Path.GetFullPath(newDir);
        if (string.Equals(newDir.TrimEnd('\\'), AppPaths.DataDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        if (App.CanRestart?.Invoke() == false) return;

        var newProfiles = Path.Combine(newDir, "profiles");
        bool hasData = Directory.Exists(Path.Combine(newProfiles, "library"));
        var answer = hasData
            ? MessageDialog.Show(this, Loc.F("Set.DataExists", newDir), DialogButtons.OkCancel, DialogKind.Question, primaryText: Loc.T("Set.UseBtn"))
            : MessageDialog.Show(this, Loc.F("Set.MoveData", newDir), DialogButtons.OkCancel, DialogKind.Question, primaryText: Loc.T("Set.MoveDataBtn"));
        if (answer != DialogAnswer.Ok) return;

        try
        {
            if (!hasData && Directory.Exists(AppPaths.ProfilesDir))
                DataTools.CopyDirectory(AppPaths.ProfilesDir, newProfiles);
            AppLog.Write($"settings: data folder {AppPaths.DataDir} -> {newDir} (copied: {!hasData})");
            AppSettings.Current.DataDir = string.Equals(newDir, AppPaths.DefaultDataDir, StringComparison.OrdinalIgnoreCase) ? null : newDir;
            AppSettings.Save();
            App.Restart();
        }
        catch (Exception ex)
        {
            MessageDialog.Show(this, ex.Message, kind: DialogKind.Error);
        }
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => OpenInExplorer(AppPaths.DataDir);

    // ------------------------------------------------------------ backup

    private void BrowseBackupFolder_Click(object sender, RoutedEventArgs e)
    {
        var picked = PickFolder(this, AppPaths.BackupDir);
        if (picked == null) return;
        AppSettings.Current.BackupDir = picked;
        AppSettings.Save();
        AppLog.Write($"settings: backup folder = {picked}");
        RefreshPaths();
    }

    private void DefaultBackupFolder_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.BackupDir = null;
        AppSettings.Save();
        RefreshPaths();
    }

    private void OpenBackupFolder_Click(object sender, RoutedEventArgs e) => OpenInExplorer(AppPaths.BackupDir);

    private void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var zip = DataTools.CreateBackup(AppPaths.BackupDir);
            AppLog.Write($"backup created: {zip}");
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

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (AppSettings.Current.Language != _languageAtOpen &&
            Loc.Resolve(AppSettings.Current.Language) != Loc.Current &&
            MessageDialog.Show(Owner, Loc.T("Set.RestartForLanguage"), DialogButtons.OkCancel, DialogKind.Question,
                primaryText: Loc.T("Set.RestartNow")) == DialogAnswer.Ok &&
            App.CanRestart?.Invoke() != false)
            App.Restart();
    }
}
