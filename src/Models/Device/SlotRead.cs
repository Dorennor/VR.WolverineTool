namespace VR.WolverineTool.Models.Device
{
    /// <summary>Result of a stable slot read: <see cref="Settings"/> is null when the reads never agreed.</summary>
    public record SlotRead(int Slot, string? Name, Profile? Settings, List<string> Problems)
    {
        public bool Ok => this.Settings != null && !string.IsNullOrWhiteSpace(this.Name) && this.Problems.Count == 0;
    }
}