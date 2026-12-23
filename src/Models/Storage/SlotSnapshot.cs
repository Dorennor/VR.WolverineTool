namespace VR.WolverineTool.Models.Storage
{
    /// <summary>profiles\snapshots\*.json: what the controller held at a moment (on connect, before writes).</summary>
    public record SlotSnapshot(DateTime TakenAt, string Label, List<SnapshotSlot> Slots);
}