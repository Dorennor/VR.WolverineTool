using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Models.Device
{
    /// <param name="Ids">The controller's USB device ids Windows knows about.</param>
    /// <param name="Mode">Which mode the controller is in (only meaningful when it is present).</param>
    /// <param name="ConfigPaths">
    /// PC mode: device paths of the HID configuration interface. Usually one; two while the cable and the dongle are
    /// both plugged in (same USB id), only one of which reaches the controller.
    /// </param>
    public record PresenceResult(Presence State, IReadOnlyList<string> Ids, ControllerMode Mode = ControllerMode.Xbox, IReadOnlyList<string>? ConfigPaths = null)
    {
        /// <summary>The first PC-mode configuration path, or null.</summary>
        public string? ConfigPath => this.ConfigPaths?.FirstOrDefault();
    }
}