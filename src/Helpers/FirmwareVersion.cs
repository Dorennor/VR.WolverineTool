namespace VR.WolverineTool.Helpers
{
    public static class FirmwareVersion
    {
        public const string Zero = "0.0.0.0";

        /// <summary>True if <paramref name="latest"/> is a newer version than <paramref name="installed"/>.</summary>
        public static bool IsNewer(string latest, string installed)
        {
            return Version.TryParse(latest, out var newest)
                && Version.TryParse(installed, out var current)
                && current > new Version(0, 0, 0, 0)
                && newest > current;
        }
    }
}