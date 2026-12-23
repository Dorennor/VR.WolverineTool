using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Settings;
using VR.WolverineTool.Models.Storage;

namespace VR.WolverineTool.Services
{
    public class BackupService : IBackupService
    {
        public const string BackupFilePattern = "WolverineTool-backup-*.zip";

        private readonly IAppPaths paths;
        private readonly ISettingsService settings;
        private readonly IAppLog log;

        public BackupService(IAppPaths paths, ISettingsService settings, IAppLog log)
        {
            this.paths = paths;
            this.settings = settings;
            this.log = log;
        }

        public string DataFingerprint()
        {
            var root = this.paths.ProfilesDir;

            if (!Directory.Exists(root))
                return string.Empty;

            var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f))
                .Where(IsFingerprinted)
                .OrderBy(r => r, StringComparer.OrdinalIgnoreCase);

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            foreach (var relative in files)
            {
                hash.AppendData(Encoding.UTF8.GetBytes(relative.ToLowerInvariant() + "\0"));
                hash.AppendData(File.ReadAllBytes(Path.Combine(root, relative)));
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }

        public string BackupNow()
        {
            var current = this.settings.Current;
            var fingerprint = this.DataFingerprint();
            var zip = this.CreateBackup(this.paths.BackupDir);
            this.log.Write($"backup created: {zip}");

            foreach (var old in this.PruneBackups(this.paths.BackupDir, current.BackupKeepCount))
                this.log.Write($"old backup removed (keep {current.BackupKeepCount}): {old}");

            current.LastBackupAt = DateTime.Now;
            current.LastBackupHash = fingerprint;
            this.settings.Save();

            return zip;
        }

        public string? AutoBackupIfDue()
        {
            var current = this.settings.Current;

            if (!current.AutoBackup)
                return null;

            if (current.LastBackupAt is { } last && DateTime.Now - last < TimeSpan.FromDays(Math.Max(1, current.AutoBackupDays)))
                return null;

            try
            {
                if (current.LastBackupAt != null && this.DataFingerprint() == current.LastBackupHash)
                {
                    this.log.Write($"auto-backup: due (last {current.LastBackupAt:yyyy-MM-dd}), but nothing changed since — skipped");

                    return null;
                }

                var zip = this.BackupNow();
                this.log.Write("auto-backup done");

                return zip;
            }
            catch (Exception ex)
            {
                this.log.Write($"auto-backup failed (will retry on next start): {ex.Message}");

                return null;
            }
        }

        public List<string> PruneBackups(string backupDir, int keep)
        {
            var deleted = new List<string>();

            if (keep <= 0 || !Directory.Exists(backupDir))
                return deleted;

            foreach (var file in new DirectoryInfo(backupDir).GetFiles(BackupFilePattern).OrderByDescending(f => f.Name).Skip(keep))
            {
                try
                {
                    file.Delete();
                    deleted.Add(file.Name);
                }
                catch (Exception)
                {
                    // Locked (e.g. by a cloud sync client): pruned on the next backup.
                }
            }

            return deleted;
        }

        public string RestoreBackup(string zipFile)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "WolverineToolRestore_" + Guid.NewGuid().ToString("N"));
            ZipFile.ExtractToDirectory(zipFile, tmp);

            try
            {
                var restored = Path.Combine(tmp, "profiles");

                if (!Directory.Exists(Path.Combine(restored, "library")))
                    throw new InvalidDataException("not a Wolverine Tool backup (no profiles/library inside)");

                // Next to each other, so the switch is two renames: a full disk or a crash can't leave half a library.
                var profiles = this.paths.ProfilesDir;
                var incoming = profiles + ".restored";
                var safety = Path.Combine(this.paths.DataDir, "restore-safety", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
                TryDeleteDirectory(incoming);
                DirectoryCopy.Copy(restored, incoming);
                Directory.CreateDirectory(Path.GetDirectoryName(safety)!);

                if (Directory.Exists(profiles))
                    Directory.Move(profiles, safety);

                try
                {
                    Directory.Move(incoming, profiles);
                }
                catch (IOException) when (Directory.Exists(safety))
                {
                    Directory.Move(safety, profiles);

                    throw;
                }

                this.RestorePreferences(Path.Combine(tmp, "config.json"));

                return safety;
            }
            finally
            {
                TryDeleteDirectory(tmp);
            }
        }

        private static bool IsFingerprinted(string relative)
        {
            return !relative.StartsWith("snapshots", StringComparison.OrdinalIgnoreCase)
                && !relative.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                && !relative.Equals("pending-write.json", StringComparison.OrdinalIgnoreCase);
        }

        private static void TryDeleteDirectory(string dir)
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (Exception)
            {
                // Only a temp folder; Windows cleans it up eventually.
            }
        }

        /// <summary>Zip the profiles folder (library, slots, custom colors, snapshots) and config.json into <paramref name="backupDir"/>.</summary>
        private string CreateBackup(string backupDir)
        {
            Directory.CreateDirectory(backupDir);
            var name = $"WolverineTool-backup-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}";
            var zip = Path.Combine(backupDir, name + ".zip");

            // A second backup within the same second.
            for (var i = 2; File.Exists(zip); i++)
                zip = Path.Combine(backupDir, $"{name}-{i}.zip");

            var tmp = Path.Combine(Path.GetTempPath(), "WolverineToolBackup_" + Guid.NewGuid().ToString("N"));

            try
            {
                DirectoryCopy.Copy(this.paths.ProfilesDir, Path.Combine(tmp, "profiles"));

                if (File.Exists(this.paths.ConfigFile))
                    File.Copy(this.paths.ConfigFile, Path.Combine(tmp, "config.json"));

                var info = new BackupInfo(DateTime.Now.ToString("o"), "Wolverine Tool", Environment.MachineName, 1);
                File.WriteAllText(Path.Combine(tmp, "backup-info.json"), JsonSerializer.Serialize(info, JsonDefaults.Options));
                ZipFile.CreateFromDirectory(tmp, zip);
            }
            finally
            {
                TryDeleteDirectory(tmp);
            }

            return zip;
        }

        /// <summary>
        /// App preferences from the backup (language, theme, logging, backup folder). The data folder itself is NOT
        /// taken from the backup: it is machine-specific.
        /// </summary>
        private void RestorePreferences(string configFile)
        {
            if (!File.Exists(configFile))
                return;

            try
            {
                var backup = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(configFile), JsonDefaults.Options);

                if (backup == null)
                    return;

                var current = this.settings.Current;
                current.Language = backup.Language;
                current.Theme = backup.Theme;
                current.VerboseLogging = backup.VerboseLogging;

                if (backup.LogRetentionDays is >= 1 and <= AppSettings.MaxLogRetentionDays)
                    current.LogRetentionDays = backup.LogRetentionDays;

                if (!string.IsNullOrWhiteSpace(backup.BackupDir) && Directory.Exists(backup.BackupDir))
                    current.BackupDir = backup.BackupDir;

                this.settings.Save();
            }
            catch (Exception)
            {
                // The profiles are restored; old preferences are only a convenience.
            }
        }
    }
}