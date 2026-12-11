namespace WolverineTool.Helpers
{
    public static class FirmwareVersion
    {
        public const string Zero = "0.0.0.0";

        /// <summary>Firmware versions come packed as one int, one byte per part: 0x02040000 → "2.4.0.0".</summary>
        public static string Format(int packed)
        {
            return $"{(packed >> 24) & 0xFF}.{(packed >> 16) & 0xFF}.{(packed >> 8) & 0xFF}.{packed & 0xFF}";
        }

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