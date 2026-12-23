using System.IO;

namespace VR.WolverineTool.Helpers
{
    public static class DirectoryCopy
    {
        /// <summary>Copy a folder with everything in it; existing files in the target are overwritten.</summary>
        public static void Copy(string source, string target)
        {
            Directory.CreateDirectory(target);

            foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, dir)));

            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)), overwrite: true);
        }
    }
}