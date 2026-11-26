using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using WolverineTool.Model;

namespace WolverineTool.Storage;

/// <summary>
/// Moving the data folder safely:
///  1. copy everything from the old data folder to the new one (except config.json, which always stays in
///     Documents\Wolverine Tool so the app can find the data);
///  2. verify every copied file by SHA-256 — on any mismatch nothing changes;
///  3. after the restart (the old process no longer holds its log) <see cref="RunPendingCleanup"/> verifies
///     each file again and deletes it from the old place only if the new copy is identical.
/// </summary>
public static class DataMove
{
    private const string MarkerName = "move-cleanup.json";

    private sealed record Marker(string From, Dictionary<string, string> Files);

    /// <summary>
    /// Only what Wolverine Tool itself keeps in the data folder is moved — never anything else that happens
    /// to be there (config.json stays in Documents\Wolverine Tool).
    /// </summary>
    private static readonly string[] OwnDirs = ["profiles", "logs", "backups", "restore-safety"];
    private static readonly string[] OwnFiles = ["session.json"];

    private static List<string> OwnFilesIn(string dir)
    {
        var list = new List<string>();
        foreach (var d in OwnDirs)
            if (Directory.Exists(Path.Combine(dir, d)))
                list.AddRange(Directory.GetFiles(Path.Combine(dir, d), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f)));
        list.AddRange(OwnFiles.Where(f => File.Exists(Path.Combine(dir, f))));
        return list;
    }

    private static string Hash(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    private static string Full(string p) => Path.GetFullPath(p).TrimEnd('\\') + "\\";

    /// <summary>The new folder must not be inside the old one (or the same).</summary>
    public static bool IsInside(string candidate, string folder) =>
        Full(candidate).StartsWith(Full(folder), StringComparison.OrdinalIgnoreCase);

    /// <summary>Copy + verify. Returns null on success, otherwise a description of what went wrong (nothing is changed then).</summary>
    public static string? CopyAndVerify(string oldDir, string newDir, Action<string> log)
    {
        var files = OwnFilesIn(oldDir);
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var rel in files)
            {
                var src = Path.Combine(oldDir, rel);
                var dst = Path.Combine(newDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                using (var i = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var o = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None))
                    i.CopyTo(o);
                File.SetLastWriteTime(dst, File.GetLastWriteTime(src));
            }
            foreach (var rel in files)
            {
                var a = Hash(Path.Combine(oldDir, rel));
                var b = Hash(Path.Combine(newDir, rel));
                // the running app's own log keeps growing — it is finished after the restart
                if (a != b && !rel.StartsWith("logs", StringComparison.OrdinalIgnoreCase))
                    return $"{rel}: the copy differs from the original";
                hashes[rel] = a;
            }
        }
        catch (Exception ex) { return ex.Message; }

        File.WriteAllText(Path.Combine(newDir, MarkerName),
            JsonSerializer.Serialize(new Marker(Full(oldDir).TrimEnd('\\'), hashes), Json.Options));
        log($"data move: {files.Count} file(s) copied to {newDir} and verified; the old copy is removed after the restart");
        return null;
    }

    /// <summary>
    /// On start: finish a move — delete from the old folder every file whose copy in the data folder is identical.
    /// Logs of the previous run are copied over once more first (they were still being written during the move).
    /// </summary>
    public static void RunPendingCleanup(Action<string> log)
    {
        var markerFile = Path.Combine(AppPaths.DataDir, MarkerName);
        if (!File.Exists(markerFile)) return;
        try
        {
            var m = JsonSerializer.Deserialize<Marker>(File.ReadAllText(markerFile), Json.Options);
            if (m == null || !Directory.Exists(m.From) || string.Equals(Full(AppPaths.DataDir), Full(m.From), StringComparison.OrdinalIgnoreCase))
            { File.Delete(markerFile); return; }

            int deleted = 0, kept = 0;
            foreach (var rel in m.Files.Keys)
            {
                var oldFile = Path.Combine(m.From, rel);
                var newFile = Path.Combine(AppPaths.DataDir, rel);
                if (!File.Exists(oldFile)) continue;
                try
                {
                    if (rel.StartsWith("logs", StringComparison.OrdinalIgnoreCase))
                        File.Copy(oldFile, newFile, overwrite: true); // final version of the old run's log
                    if (File.Exists(newFile) && Hash(oldFile) == Hash(newFile)) { File.Delete(oldFile); deleted++; }
                    else { kept++; log($"data move: kept {oldFile} (no identical copy in the new folder)"); }
                }
                catch (Exception ex) { kept++; log($"data move: kept {oldFile}: {ex.Message}"); }
            }

            // remove our emptied folders (the old root itself only if nothing else is left, e.g. not config.json)
            foreach (var own in OwnDirs.Select(d => Path.Combine(m.From, d)).Where(Directory.Exists))
                foreach (var dir in Directory.GetDirectories(own, "*", SearchOption.AllDirectories).Append(own).OrderByDescending(d => d.Length))
                    try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
            try { if (!Directory.EnumerateFileSystemEntries(m.From).Any()) Directory.Delete(m.From); } catch { }

            File.Delete(markerFile);
            log($"data move finished: {deleted} file(s) removed from {m.From}" + (kept > 0 ? $", {kept} kept (see above)" : ""));
        }
        catch (Exception ex) { log("data move cleanup failed (will retry on next start): " + ex.Message); }
    }
}
