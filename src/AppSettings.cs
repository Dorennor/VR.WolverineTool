using System.IO;
using System.Text.Json;
using WolverineTool.Model;

namespace WolverineTool;

public static class AppPaths
{
    /// <summary>&lt;project&gt;\layout\WolverineTool.exe → &lt;project&gt; (legacy data location).</summary>
    public static readonly string ProjectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));

    /// <summary>
    /// Documents *library* location (follows folder redirection, e.g. to D:) + "Wolverine Tool".
    /// config.json always lives here, so it survives reinstalls and data-folder changes.
    /// </summary>
    public static readonly string DefaultDataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Wolverine Tool");

    public static readonly string ConfigFile = Path.Combine(DefaultDataDir, "config.json");

    public static string DataDir => string.IsNullOrWhiteSpace(AppSettings.Current.DataDir) ? DefaultDataDir : AppSettings.Current.DataDir!;
    public static string ProfilesDir => Path.Combine(DataDir, "profiles");
    public static string LogsDir => Path.Combine(DataDir, "logs");
    public static string DefaultBackupDir => Path.Combine(DataDir, "backups");
    public static string BackupDir => string.IsNullOrWhiteSpace(AppSettings.Current.BackupDir) ? DefaultBackupDir : AppSettings.Current.BackupDir!;
}

/// <summary>App preferences (not profiles). Stored in Documents\Wolverine Tool\config.json.</summary>
public sealed class AppSettings
{
    /// <summary>"en" (default), "uk" or "system".</summary>
    public string Language { get; set; } = "en";
    /// <summary>"system" (default), "light" or "dark".</summary>
    public string Theme { get; set; } = "system";
    /// <summary>Log every native controller call with its result and duration.</summary>
    public bool VerboseLogging { get; set; }
    /// <summary>How many days of logs to keep (one file per day, today included).</summary>
    public int LogRetentionDays { get; set; } = 7;
    /// <summary>Where profiles, snapshots and logs live; null = Documents\Wolverine Tool.</summary>
    public string? DataDir { get; set; }
    /// <summary>Where "Backup now" puts zip files (e.g. a Google Drive folder); null = &lt;data&gt;\backups.</summary>
    public string? BackupDir { get; set; }
    /// <summary>Restart the app by itself when the connection breaks (off by default: the user decides).</summary>
    public bool AutoReconnect { get; set; }
    /// <summary>How many backup zips to keep in the backup folder (0 = keep all).</summary>
    public int BackupKeepCount { get; set; } = 5;
    /// <summary>Back up on start when the last backup is older than AutoBackupDays and the data changed.</summary>
    public bool AutoBackup { get; set; }
    public int AutoBackupDays { get; set; } = 7;
    /// <summary>Last successful backup (manual or automatic) and the fingerprint of the data it contained.</summary>
    public DateTime? LastBackupAt { get; set; }
    public string? LastBackupHash { get; set; }
    /// <summary>Latest firmware versions published by Razer (last successful check).</summary>
    public FirmwareRecord? LatestFirmware { get; set; }

    /// <summary>Last firmware versions seen per controller id (to notice firmware updates).</summary>
    public Dictionary<string, FirmwareRecord> KnownFirmware { get; set; } = new();

    public static AppSettings Current { get; private set; } = new();

    public static void Load()
    {
        try
        {
            if (File.Exists(AppPaths.ConfigFile))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.ConfigFile), Json.Options) ?? new();
        }
        catch { Current = new(); }
    }

    public static void Save()
    {
        try
        {
            SafeFile.WriteAllText(AppPaths.ConfigFile, JsonSerializer.Serialize(Current, Json.Options));
        }
        catch { }
    }

    /// <summary>
    /// First run with the new data location: copy profiles from the old project folder
    /// (&lt;project&gt;\profiles) if the data folder has none yet.
    /// </summary>
    public static void MigrateLegacyData(Action<string> log)
    {
        try
        {
            var legacy = Path.Combine(AppPaths.ProjectRoot, "profiles");
            if (Directory.Exists(AppPaths.ProfilesDir) || !Directory.Exists(legacy)) return;
            DataTools.CopyDirectory(legacy, AppPaths.ProfilesDir);
            log($"migrated profiles from {legacy} to {AppPaths.ProfilesDir}");
        }
        catch (Exception ex) { log("migration failed: " + ex.Message); }
    }
}

public sealed class FirmwareRecord
{
    public string Name { get; set; } = "";
    public string Controller { get; set; } = "";
    public string Radio { get; set; } = "";
    /// <summary>Last known dongle firmware (only readable while connected through the dongle).</summary>
    public string Dongle { get; set; } = "";
    public DateTime SeenAt { get; set; }
}

/// <summary>Firmware versions Wolverine Tool was developed and verified against.</summary>
public static class TestedFirmware
{
    public const string Controller = "2.4.0.0";
    public const string Radio = "2.0.2.0";
    public const string Dongle = "2.0.3.0";
}

/// <summary>
/// Crash-safe file writes: write to a temp file, flush it to disk, then atomically replace
/// the target. A crash / power loss leaves either the old or the new file, never a torn one.
/// </summary>
public static class SafeFile
{
    public static void WriteAllText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        using (var w = new StreamWriter(fs, new System.Text.UTF8Encoding(false)))
        {
            w.Write(text);
            w.Flush();
            fs.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
    }
}

public static class DataTools
{
    public static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var dir in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(dir.Replace(src, dst));
        foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            File.Copy(file, file.Replace(src, dst), overwrite: true);
    }

    /// <summary>Zip the profiles folder (library, slots, custom colors, snapshots) into backupDir.</summary>
    public static string CreateBackup(string backupDir)
    {
        Directory.CreateDirectory(backupDir);
        var zip = Path.Combine(backupDir, $"WolverineTool-backup-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.zip");
        var tmp = Path.Combine(Path.GetTempPath(), "WolverineToolBackup_" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(AppPaths.ProfilesDir, Path.Combine(tmp, "profiles"));
            if (File.Exists(AppPaths.ConfigFile)) File.Copy(AppPaths.ConfigFile, Path.Combine(tmp, "config.json"));
            File.WriteAllText(Path.Combine(tmp, "backup-info.json"), JsonSerializer.Serialize(new
            {
                createdAt = DateTime.Now.ToString("o"),
                app = "Wolverine Tool",
                machine = Environment.MachineName,
                format = 1,
            }, Json.Options));
            System.IO.Compression.ZipFile.CreateFromDirectory(tmp, zip);
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
        return zip;
    }

    public const string BackupFilePattern = "WolverineTool-backup-*.zip";

    /// <summary>
    /// Fingerprint of what matters in a backup: library, slot assignments, custom colors, calibration.
    /// Snapshots (written on every connect) and temp/journal files are left out, so an unchanged
    /// library gives the same fingerprint week after week.
    /// </summary>
    public static string DataFingerprint()
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var root = AppPaths.ProfilesDir;
        if (!Directory.Exists(root)) return "";
        var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f))
            .Where(r => !r.StartsWith("snapshots", StringComparison.OrdinalIgnoreCase)
                        && !r.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                        && !r.Equals("pending-write.json", StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase);
        foreach (var rel in files)
        {
            var name = System.Text.Encoding.UTF8.GetBytes(rel.ToLowerInvariant() + "\0");
            sha.TransformBlock(name, 0, name.Length, null, 0);
            var data = File.ReadAllBytes(Path.Combine(root, rel));
            sha.TransformBlock(data, 0, data.Length, null, 0);
        }
        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(sha.Hash!);
    }

    /// <summary>Backup + prune + remember when and what was backed up. Returns the zip path.</summary>
    public static string BackupNow(Action<string> log)
    {
        var hash = DataFingerprint();
        var zip = CreateBackup(AppPaths.BackupDir);
        log($"backup created: {zip}");
        foreach (var old in PruneBackups(AppPaths.BackupDir, AppSettings.Current.BackupKeepCount))
            log($"old backup removed (keep {AppSettings.Current.BackupKeepCount}): {old}");
        AppSettings.Current.LastBackupAt = DateTime.Now;
        AppSettings.Current.LastBackupHash = hash;
        AppSettings.Save();
        return zip;
    }

    /// <summary>
    /// Automatic backup on start: only when enabled, the last backup is at least AutoBackupDays old
    /// and the data actually changed since then. Returns the zip path if a backup was made.
    /// </summary>
    public static string? AutoBackupIfDue(Action<string> log)
    {
        var s = AppSettings.Current;
        if (!s.AutoBackup) return null;
        var days = Math.Max(1, s.AutoBackupDays);
        if (s.LastBackupAt is { } last && DateTime.Now - last < TimeSpan.FromDays(days)) return null;
        try
        {
            if (DataFingerprint() == s.LastBackupHash && s.LastBackupAt != null)
            {
                log($"auto-backup: due (last {s.LastBackupAt:yyyy-MM-dd}), but nothing changed since — skipped");
                return null;
            }
            var zip = BackupNow(log);
            log("auto-backup done");
            return zip;
        }
        catch (Exception ex)
        {
            log($"auto-backup failed (will retry on next start): {ex.Message}");
            return null;
        }
    }

    /// <summary>Delete the oldest Wolverine Tool backups beyond <paramref name="keep"/> (0 = keep all). Returns deleted files.</summary>
    public static List<string> PruneBackups(string backupDir, int keep)
    {
        var deleted = new List<string>();
        if (keep <= 0 || !Directory.Exists(backupDir)) return deleted;
        foreach (var f in new DirectoryInfo(backupDir).GetFiles(BackupFilePattern)
                     .OrderByDescending(f => f.Name).Skip(keep))
        {
            try { f.Delete(); deleted.Add(f.Name); } catch { }
        }
        return deleted;
    }

    /// <summary>
    /// Replace the profiles folder with the one from the zip. The current data is first
    /// moved to &lt;data&gt;\restore-safety\&lt;time&gt; so a bad restore can be undone by hand.
    /// Returns the safety copy path.
    /// </summary>
    public static string RestoreBackup(string zipFile)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "WolverineToolRestore_" + Guid.NewGuid().ToString("N"));
        System.IO.Compression.ZipFile.ExtractToDirectory(zipFile, tmp);
        try
        {
            var restored = Path.Combine(tmp, "profiles");
            if (!Directory.Exists(Path.Combine(restored, "library")))
                throw new InvalidDataException("not a Wolverine Tool backup (no profiles/library inside)");

            var safety = Path.Combine(AppPaths.DataDir, "restore-safety", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            if (Directory.Exists(AppPaths.ProfilesDir))
            {
                CopyDirectory(AppPaths.ProfilesDir, safety);
                Directory.Delete(AppPaths.ProfilesDir, true);
            }
            CopyDirectory(restored, AppPaths.ProfilesDir);

            // App preferences from the backup (language, theme, logging, backup folder).
            // The data folder itself is NOT taken from the backup: it is machine-specific.
            var cfgFile = Path.Combine(tmp, "config.json");
            if (File.Exists(cfgFile))
            {
                try
                {
                    var b = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(cfgFile), Json.Options);
                    if (b != null)
                    {
                        AppSettings.Current.Language = b.Language;
                        AppSettings.Current.Theme = b.Theme;
                        AppSettings.Current.VerboseLogging = b.VerboseLogging;
                        if (b.LogRetentionDays is >= 1 and <= 365) AppSettings.Current.LogRetentionDays = b.LogRetentionDays;
                        if (!string.IsNullOrWhiteSpace(b.BackupDir) && Directory.Exists(b.BackupDir))
                            AppSettings.Current.BackupDir = b.BackupDir;
                        AppSettings.Save();
                    }
                }
                catch { }
            }
            return safety;
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
    }
}
