namespace VR.WolverineTool.Interfaces
{
    /// <summary>Zip backups of the profiles folder and config.json.</summary>
    public interface IBackupService
    {
        /// <summary>
        /// Fingerprint of what matters in a backup: library, slot assignments, custom colors, calibration.
        /// Snapshots and temp/journal files are left out, so an unchanged library gives the same fingerprint week after week.
        /// </summary>
        string DataFingerprint();

        /// <summary>Backup + prune + remember when and what was backed up. Returns the zip path.</summary>
        string BackupNow();

        /// <summary>
        /// Automatic backup on start: only when enabled, the last backup is old enough and the data changed since then.
        /// Returns the zip path if a backup was made. Never throws.
        /// </summary>
        string? AutoBackupIfDue();

        /// <summary>Delete the oldest Wolverine Tool backups beyond <paramref name="keep"/> (0 = keep all). Returns the deleted file names.</summary>
        List<string> PruneBackups(string backupDir, int keep);

        /// <summary>
        /// Replace the profiles folder with the one from the zip. The current data is first copied to
        /// &lt;data&gt;\restore-safety\&lt;time&gt; so a bad restore can be undone by hand. Returns that safety copy.
        /// </summary>
        string RestoreBackup(string zipFile);
    }
}