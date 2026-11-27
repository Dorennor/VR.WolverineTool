using System.IO;
using System.Windows;
using System.Windows.Threading;
using WolverineTool.Localization;

namespace WolverineTool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppSettings.Load();
        AppSettings.MigrateLegacyData(AppLog.Write);
        AppLog.Start();

        ApplyTheme(AppSettings.Current.Theme);
        Loc.Apply(AppSettings.Current.Language);

        // Mouse wheel over a CLOSED ComboBox must scroll the page, not change the selection
        // (scrolling the slot list once silently reassigned a slot to the neighbouring profile).
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ComboBox), UIElement.PreviewMouseWheelEvent,
            new System.Windows.Input.MouseWheelEventHandler((sender, ev) =>
            {
                var cb = (System.Windows.Controls.ComboBox)sender;
                if (cb.IsDropDownOpen) return;
                ev.Handled = true;
                if (System.Windows.Media.VisualTreeHelper.GetParent(cb) is UIElement parent)
                    parent.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(ev.MouseDevice, ev.Timestamp, ev.Delta)
                    { RoutedEvent = UIElement.MouseWheelEvent, Source = cb });
            }));

        // never lose an error silently
        DispatcherUnhandledException += (_, ev) => { AppLog.Write("UNHANDLED (UI): " + ev.Exception); ev.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) => AppLog.Write("UNHANDLED: " + ev.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, ev) => { AppLog.Write("UNOBSERVED TASK: " + ev.Exception); ev.SetObserved(); };

        new MainWindow().Show();
    }

    /// <summary>Set by MainWindow: returns false if the user cancelled (unsaved edits).</summary>
    public static Func<bool>? CanRestart;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>
    /// Restart the app. The new instance starts ~3 s after this one has exited: launching it
    /// while the old process still holds the controller makes the new connection stall.
    /// The main window saves its session (placement, selection, unsaved draft) first.
    /// </summary>
    public static void Restart()
    {
        try
        {
            var pfn = global::Windows.ApplicationModel.Package.Current.Id.FamilyName;
            AppLog.Write("restarting app");
            (Current.MainWindow as MainWindow)?.SaveSession();
            // the new instance must come to the front: the controller only talks to the foreground app
            AllowSetForegroundWindow(-1);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                $"/c ping -n 4 127.0.0.1 >nul & start \"\" explorer.exe shell:AppsFolder\\{pfn}!App")
            { CreateNoWindow = true, UseShellExecute = false, WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden });
            Current.Shutdown();
        }
        catch (Exception ex)
        {
            AppLog.Write("restart failed: " + ex.Message);
            Dialogs.MessageDialog.Show(Current.MainWindow, Loc.F("M.RestartFailed", ex.Message), kind: Dialogs.DialogKind.Error);
        }
    }

#pragma warning disable WPF0001 // ThemeMode is marked experimental
    public static void ApplyTheme(string theme)
    {
        Current.ThemeMode = theme switch
        {
            "light" => ThemeMode.Light,
            "dark" => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
    }
#pragma warning restore WPF0001
}

/// <summary>
/// App-wide log: one file per day in &lt;data&gt;\logs (app_yyyy-MM-dd.log; every launch that day appends to it)
/// plus a live feed for the log panel. Files older than LogRetentionDays are deleted.
/// </summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private static readonly List<string> Early = new();
    private static DateTime _day;
    private static bool _started;
    public static string? FilePath { get; private set; }
    public static event Action<string>? Line;

    public static bool Verbose => AppSettings.Current.VerboseLogging;

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogsDir);
            lock (Gate)
            {
                _started = true;
                var path = CurrentFile();
                File.AppendAllText(path, $"{Environment.NewLine}===== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  session start (pid {Environment.ProcessId}) ====={Environment.NewLine}");
                File.AppendAllLines(path, Early);
                Early.Clear();
            }
        }
        catch { }
    }

    public static void Write(string s)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff}  {s}";
        lock (Gate)
        {
            if (!_started) Early.Add(line);
            else try { File.AppendAllText(CurrentFile(), line + Environment.NewLine); } catch { }
        }
        Line?.Invoke(line);
    }

    /// <summary>Today's file. On the first write of a new day (app left running overnight) it switches files and cleans up.</summary>
    private static string CurrentFile()
    {
        var today = DateTime.Today;
        if (FilePath == null || today != _day)
        {
            _day = today;
            FilePath = Path.Combine(AppPaths.LogsDir, $"app_{today:yyyy-MM-dd}.log");
            Cleanup();
        }
        return FilePath;
    }

    /// <summary>Apply the retention setting right away (e.g. after it was lowered in Settings).</summary>
    public static void ApplyRetention()
    {
        lock (Gate) Cleanup();
    }

    /// <summary>
    /// Delete *.log files older than LogRetentionDays (today counts as day 1). The day comes from the
    /// file name (app_2026-11-27.log, also the old per-launch app_2026-11-27_10-00-00.log / probe_*.log);
    /// a name without a date falls back to the last write time.
    /// </summary>
    private static void Cleanup()
    {
        try
        {
            var dir = new DirectoryInfo(AppPaths.LogsDir);
            if (!dir.Exists) return;
            var days = Math.Clamp(AppSettings.Current.LogRetentionDays, 1, 365);
            var oldestKept = DateTime.Today.AddDays(-(days - 1));
            foreach (var f in dir.GetFiles("*.log"))
            {
                var m = System.Text.RegularExpressions.Regex.Match(f.Name, @"\d{4}-\d{2}-\d{2}");
                var date = m.Success && DateTime.TryParseExact(m.Value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                               System.Globalization.DateTimeStyles.None, out var d)
                    ? d : f.LastWriteTime.Date;
                if (date < oldestKept)
                    try { f.Delete(); } catch { }
            }
        }
        catch { }
    }
}
