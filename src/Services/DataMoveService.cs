using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

using WolverineTool.Helpers;
using WolverineTool.Interfaces;
using WolverineTool.Models.Storage;

namespace WolverineTool.Services
{
    public class DataMoveService : IDataMoveService
    {
        private const string MarkerName = "move-cleanup.json";
        private const string LogsDirName = "logs";

        /// <summary>
        /// Only what Wolverine Tool itself keeps in the data folder is moved — never anything else that happens
        /// to be there (config.json stays in Documents\Wolverine Tool).
        /// </summary>
        private static readonly string[] OwnDirs = ["profiles", LogsDirName, "backups", "restore-safety"];

        private static readonly string[] OwnFiles = ["session.json"];

        private readonly IAppPaths paths;
        private readonly IAppLog log;

        public DataMoveService(IAppPaths paths, IAppLog log)
        {
            this.paths = paths;
            this.log = log;
        }

        public string? CopyAndVerify(string oldDir, string newDir)
        {
            var files = OwnFilesIn(oldDir);
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                foreach (var relative in files)
                    CopyShared(Path.Combine(oldDir, relative), Path.Combine(newDir, relative));

                foreach (var relative in files)
                {
                    var original = Hash(Path.Combine(oldDir, relative));

                    // The running app's own log keeps growing; it is copied once more after the restart.
                    if (original != Hash(Path.Combine(newDir, relative)) && !IsLog(relative))
                        return $"{relative}: the copy differs from the original";

                    hashes[relative] = original;
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }

            var marker = new DataMoveMarker(PathHelper.WithTrailingSlash(oldDir).TrimEnd('\\'), hashes);
            File.WriteAllText(Path.Combine(newDir, MarkerName), JsonSerializer.Serialize(marker, JsonDefaults.Options));
            this.log.Write($"data move: {files.Count} file(s) copied to {newDir} and verified; the old copy is removed after the restart");

            return null;
        }

        public void RunPendingCleanup()
        {
            var markerFile = Path.Combine(this.paths.DataDir, MarkerName);

            if (!File.Exists(markerFile))
                return;

            try
            {
                var marker = JsonSerializer.Deserialize<DataMoveMarker>(File.ReadAllText(markerFile), JsonDefaults.Options);

                if (marker == null || !Directory.Exists(marker.From) || PathHelper.SamePath(this.paths.DataDir, marker.From))
                {
                    File.Delete(markerFile);

                    return;
                }

                var deleted = 0;
                var kept = 0;

                foreach (var relative in marker.Files.Keys)
                {
                    var oldFile = Path.Combine(marker.From, relative);

                    if (!File.Exists(oldFile))
                        continue;

                    if (this.TryDeleteVerified(oldFile, Path.Combine(this.paths.DataDir, relative), IsLog(relative)))
                        deleted++;
                    else
                        kept++;
                }

                RemoveEmptyFolders(marker.From);
                File.Delete(markerFile);

                if (kept > 0)
                    this.log.Write($"data move finished: {deleted} file(s) removed from {marker.From}, {kept} kept (see above)");
                else
                    this.log.Write($"data move finished: {deleted} file(s) removed from {marker.From}");
            }
            catch (Exception ex)
            {
                this.log.Write("data move cleanup failed (will retry on next start): " + ex.Message);
            }
        }

        public void MigrateLegacyData()
        {
            try
            {
                var legacy = Path.Combine(this.paths.LegacyProjectRoot, "profiles");

                if (Directory.Exists(this.paths.ProfilesDir) || !Directory.Exists(legacy))
                    return;

                DirectoryCopy.Copy(legacy, this.paths.ProfilesDir);
                this.log.Write($"migrated profiles from {legacy} to {this.paths.ProfilesDir}");
            }
            catch (Exception ex)
            {
                this.log.Write("migration failed: " + ex.Message);
            }
        }

        private static List<string> OwnFilesIn(string dir)
        {
            var list = new List<string>();

            foreach (var own in OwnDirs.Select(d => Path.Combine(dir, d)).Where(Directory.Exists))
                list.AddRange(Directory.GetFiles(own, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f)));

            list.AddRange(OwnFiles.Where(f => File.Exists(Path.Combine(dir, f))));

            return list;
        }

        private static bool IsLog(string relative)
        {
            return relative.StartsWith(LogsDirName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Copy a file that may still be open (the running app's log), keeping its time stamp.</summary>
        private static void CopyShared(string source, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                input.CopyTo(output);

            File.SetLastWriteTime(target, File.GetLastWriteTime(source));
        }

        private static string Hash(string file)
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            return Convert.ToHexString(SHA256.HashData(stream));
        }

        /// <summary>Remove our emptied folders; the old root itself only if nothing else is left (e.g. not config.json).</summary>
        private static void RemoveEmptyFolders(string oldRoot)
        {
            foreach (var own in OwnDirs.Select(d => Path.Combine(oldRoot, d)).Where(Directory.Exists))
            {
                foreach (var dir in Directory.GetDirectories(own, "*", SearchOption.AllDirectories).Append(own).OrderByDescending(d => d.Length))
                    TryDeleteIfEmpty(dir);
            }

            TryDeleteIfEmpty(oldRoot);
        }

        private static void TryDeleteIfEmpty(string dir)
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir);
            }
            catch (Exception)
            {
                // Left in place; it holds nothing of ours.
            }
        }

        /// <summary>Delete the old file only when the new copy is identical. Logs of the previous run are copied over once more first.</summary>
        private bool TryDeleteVerified(string oldFile, string newFile, bool isLog)
        {
            try
            {
                if (isLog)
                    File.Copy(oldFile, newFile, overwrite: true);

                if (File.Exists(newFile) && Hash(oldFile) == Hash(newFile))
                {
                    File.Delete(oldFile);

                    return true;
                }

                this.log.Write($"data move: kept {oldFile} (no identical copy in the new folder)");
            }
            catch (Exception ex)
            {
                this.log.Write($"data move: kept {oldFile}: {ex.Message}");
            }

            return false;
        }
    }
}