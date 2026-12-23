namespace VR.WolverineTool.Models.Storage
{
    /// <summary>profiles\pending-write.json: exists only while slots are being written.</summary>
    public record WriteJournal(DateTime StartedAt, string? Snapshot, List<WriteJournalEntry> Slots);
}