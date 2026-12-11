using WolverineTool.Models.Enums;

namespace WolverineTool.Models.Device
{
    /// <param name="Ids">The controller's USB device ids Windows knows about.</param>
    public record PresenceResult(Presence State, IReadOnlyList<string> Ids);
}