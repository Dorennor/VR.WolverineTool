namespace VR.WolverineTool.Models.Settings
{
    public class FirmwareRecord
    {
        public string Name { get; set; } = string.Empty;

        public string Controller { get; set; } = string.Empty;

        public string Radio { get; set; } = string.Empty;

        /// <summary>Last known dongle firmware (only readable while connected through the dongle).</summary>
        public string Dongle { get; set; } = string.Empty;

        public DateTime SeenAt { get; set; }
    }
}