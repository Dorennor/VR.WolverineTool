namespace VR.WolverineTool.Models.Storage
{
    /// <summary>&lt;new data folder&gt;\move-cleanup.json: what to delete from the old folder after the restart.</summary>
    /// <param name="Files">Relative path → SHA-256 of the verified copy.</param>
    public record DataMoveMarker(string From, Dictionary<string, string> Files);
}