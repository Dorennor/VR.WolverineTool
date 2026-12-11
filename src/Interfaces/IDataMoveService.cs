namespace WolverineTool.Interfaces
{
    /// <summary>
    /// Moving the data folder safely:
    ///  1. copy everything Wolverine Tool keeps there to the new folder (config.json always stays in
    ///     Documents\Wolverine Tool so the app can find the data);
    ///  2. verify every copied file by SHA-256 — on any mismatch nothing changes;
    ///  3. after the restart (the old process no longer holds its log) <see cref="RunPendingCleanup"/> verifies
    ///     each file again and deletes it from the old place only if the new copy is identical.
    /// </summary>
    public interface IDataMoveService
    {
        /// <summary>Copy + verify. Returns null on success, otherwise what went wrong (nothing is changed then).</summary>
        string? CopyAndVerify(string oldDir, string newDir);

        /// <summary>On start: finish a move — delete from the old folder every file whose copy is identical.</summary>
        void RunPendingCleanup();

        /// <summary>First run with the data folder: copy profiles from the old project folder if the data folder has none yet.</summary>
        void MigrateLegacyData();
    }
}