using System.IO;

namespace VR.WolverineTool.Helpers
{
    public static class PathHelper
    {
        /// <summary>Full path with exactly one trailing backslash, for prefix comparisons.</summary>
        public static string WithTrailingSlash(string path)
        {
            return Path.GetFullPath(path).TrimEnd('\\') + "\\";
        }

        /// <summary>True when <paramref name="candidate"/> is <paramref name="folder"/> itself or somewhere inside it.</summary>
        public static bool IsInside(string candidate, string folder)
        {
            return WithTrailingSlash(candidate).StartsWith(WithTrailingSlash(folder), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A path typed or pasted by the user: quotes and the trailing backslash dropped, made absolute when possible.</summary>
        public static string NormalizeTyped(string path)
        {
            var trimmed = path.Trim().Trim('"');

            try
            {
                return Path.GetFullPath(trimmed).TrimEnd('\\');
            }
            catch (Exception)
            {
                return trimmed.TrimEnd('\\');
            }
        }

        public static bool SamePath(string a, string b)
        {
            return string.Equals(NormalizeTyped(a), NormalizeTyped(b), StringComparison.OrdinalIgnoreCase);
        }
    }
}