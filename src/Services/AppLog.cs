using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Settings;

namespace VR.WolverineTool.Services
{
    /// <summary>Files older than the LogRetentionDays setting are deleted (today counts as day 1).</summary>
    public partial class AppLog : IAppLog
    {
        private readonly ISettingsService settings;
        private readonly IAppPaths paths;
        private readonly Lock gate = new();
        private readonly List<string> early = [];
        private DateTime day;
        private string? filePath;
        private bool started;

        public AppLog(ISettingsService settings, IAppPaths paths)
        {
            this.settings = settings;
            this.paths = paths;
        }

        public event Action<string>? Line;

        public bool Verbose => this.settings.Current.VerboseLogging;

        public void Start()
        {
            try
            {
                Directory.CreateDirectory(this.paths.LogsDir);

                lock (this.gate)
                {
                    this.started = true;
                    var path = this.CurrentFile();
                    File.AppendAllText(path, $"{Environment.NewLine}===== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  session start (pid {Environment.ProcessId}) ====={Environment.NewLine}");
                    File.AppendAllLines(path, this.early);
                    this.early.Clear();
                }
            }
            catch (Exception)
            {
                // Without a log file the app still works; the log panel keeps showing the lines.
            }
        }

        public void Write(string message)
        {
            var line = $"{DateTime.Now:HH:mm:ss.fff}  {message}";

            lock (this.gate)
            {
                if (this.started)
                    this.AppendToFile(line);
                else
                    this.early.Add(line);
            }

            this.Line?.Invoke(line);
        }

        public void ApplyRetention()
        {
            lock (this.gate)
                this.Cleanup();
        }

        [GeneratedRegex(@"\d{4}-\d{2}-\d{2}")]
        private static partial Regex DateInNameRegex();

        private void AppendToFile(string line)
        {
            try
            {
                File.AppendAllText(this.CurrentFile(), line + Environment.NewLine);
            }
            catch (Exception)
            {
                // A locked or full disk must not break the caller; the line still reaches the log panel.
            }
        }

        /// <summary>Today's file. On the first write of a new day (app left running overnight) it switches files and cleans up.</summary>
        private string CurrentFile()
        {
            var today = DateTime.Today;

            if (this.filePath == null || today != this.day)
            {
                this.day = today;
                this.filePath = Path.Combine(this.paths.LogsDir, $"app_{today:yyyy-MM-dd}.log");
                this.Cleanup();
            }

            return this.filePath;
        }

        /// <summary>
        /// Delete *.log files older than LogRetentionDays. The day comes from the file name (app_2026-11-27.log, also the
        /// old per-launch app_2026-11-27_10-00-00.log / probe_*.log); a name without a date falls back to the last write time.
        /// </summary>
        private void Cleanup()
        {
            try
            {
                var dir = new DirectoryInfo(this.paths.LogsDir);

                if (!dir.Exists)
                    return;

                var days = Math.Clamp(this.settings.Current.LogRetentionDays, 1, AppSettings.MaxLogRetentionDays);
                var oldestKept = DateTime.Today.AddDays(-(days - 1));

                foreach (var file in dir.GetFiles("*.log"))
                {
                    if (FileDay(file) < oldestKept)
                        TryDelete(file);
                }
            }
            catch (Exception)
            {
                // Cleanup is best effort; it runs again on the next day switch.
            }
        }

        private static DateTime FileDay(FileInfo file)
        {
            var match = DateInNameRegex().Match(file.Name);

            if (match.Success && DateTime.TryParseExact(match.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return date;

            return file.LastWriteTime.Date;
        }

        private static void TryDelete(FileInfo file)
        {
            try
            {
                file.Delete();
            }
            catch (Exception)
            {
                // Still open by another instance; it is deleted on a later cleanup.
            }
        }
    }
}