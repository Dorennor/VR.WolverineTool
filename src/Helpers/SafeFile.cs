using System.IO;
using System.Text;

namespace VR.WolverineTool.Helpers
{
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

            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(text);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            File.Move(tmp, path, overwrite: true);
        }
    }
}