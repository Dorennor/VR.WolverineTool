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

/// <summary>App-wide log: file in &lt;data&gt;\logs plus a live feed for the log panel.</summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private static readonly List<string> Early = new();
    public static string? FilePath { get; private set; }
    public static event Action<string>? Line;

    public static bool Verbose => AppSettings.Current.VerboseLogging;

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogsDir);
            FilePath = Path.Combine(AppPaths.LogsDir, $"app_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");
            lock (Gate)
            {
                File.AppendAllLines(FilePath, Early);
                Early.Clear();
            }
            Cleanup();
        }
        catch { }
    }

    public static void Write(string s)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff}  {s}";
        lock (Gate)
        {
            if (FilePath == null) Early.Add(line);
            else try { File.AppendAllText(FilePath, line + Environment.NewLine); } catch { }
        }
        Line?.Invoke(line);
    }

    /// <summary>Keep the logs folder from growing forever (keep last 60 files).</summary>
    private static void Cleanup()
    {
        foreach (var f in new DirectoryInfo(AppPaths.LogsDir).GetFiles("app_*.log").OrderByDescending(f => f.Name).Skip(60))
            try { f.Delete(); } catch { }
    }
}
