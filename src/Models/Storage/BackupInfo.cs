namespace VR.WolverineTool.Models.Storage
{
    /// <summary>backup-info.json inside a backup zip.</summary>
    public record BackupInfo(string CreatedAt, string App, string Machine, int Format);
}