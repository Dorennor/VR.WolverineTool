namespace VR.WolverineTool.Models.Device
{
    /// <summary>One raw read of a slot; any entry in <see cref="Problems"/> makes it invalid.</summary>
    public record SlotReadAttempt(string? Name, Profile Settings, List<string> Problems);
}