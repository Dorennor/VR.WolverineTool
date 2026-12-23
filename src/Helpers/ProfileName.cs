using VR.WolverineTool.Models;

namespace VR.WolverineTool.Helpers
{
    /// <summary>New names that still fit the controller's limit.</summary>
    public static class ProfileName
    {
        /// <summary>The name itself, or with the first free number: "Name 2", "Name 3"…</summary>
        public static string MakeUnique(string name, IEnumerable<string> taken)
        {
            var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
            var unique = name;

            for (var i = 2; used.Contains(unique); i++)
                unique = WithSuffix(name, $" {i}");

            return unique;
        }

        /// <summary>A long name is shortened, never the suffix.</summary>
        public static string WithSuffix(string name, string suffix)
        {
            var room = Catalog.MaxNameLength - suffix.Length;

            if (name.Length > room)
                name = name[..room].TrimEnd();

            return name + suffix;
        }
    }
}
