namespace VR.WolverineTool.Helpers
{
    /// <summary>The controller's own name (what Xbox mode stores), as opposed to the profile names.</summary>
    public static class ControllerName
    {
        private const int MinLength = 3;

        /// <summary>Printable ASCII of a sensible length; anything else is a failed read or not worth writing.</summary>
        public static bool IsSane(string? name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length >= MinLength && name.All(ch => ch >= 0x20 && ch < 0x7F);
        }
    }
}
