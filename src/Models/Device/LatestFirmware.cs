namespace VR.WolverineTool.Models.Device
{
    /// <summary>Latest firmware versions published by Razer; an empty string when that part could not be fetched.</summary>
    public record LatestFirmware(string Controller, string Radio, string Dongle);
}