namespace WolverineTool.Models.Settings
{
    /// <summary>App preferences (not profiles). Stored in Documents\Wolverine Tool\config.json.</summary>
    public class AppSettings
    {
        public const int MaxLogRetentionDays = 365;
        public const int MaxAutoBackupDays = 365;
        public const int MaxBackupKeepCount = 9999;

        /// <summary>"en" (default), "uk" or "system".</summary>
        public string Language { get; set; } = "en";

        /// <summary>"system" (default), "light" or "dark".</summary>
        public string Theme { get; set; } = "system";

        /// <summary>Log every native controller call with its result and duration.</summary>
        public bool VerboseLogging { get; set; }

        /// <summary>How many days of logs to keep (one file per day, today included).</summary>
        public int LogRetentionDays { get; set; } = 7;

        /// <summary>Where profiles, snapshots and logs live; null = Documents\Wolverine Tool.</summary>
        public string? DataDir { get; set; }

        /// <summary>Where "Backup now" puts zip files (e.g. a Google Drive folder); null = &lt;data&gt;\backups.</summary>
        public string? BackupDir { get; set; }

        /// <summary>Restart the app by itself when the connection breaks (off by default: the user decides).</summary>
        public bool AutoReconnect { get; set; }

        /// <summary>How many backup zips to keep in the backup folder (0 = keep all).</summary>
        public int BackupKeepCount { get; set; } = 5;

        /// <summary>Back up on start when the last backup is older than <see cref="AutoBackupDays"/> and the data changed.</summary>
        public bool AutoBackup { get; set; }

        public int AutoBackupDays { get; set; } = 7;

        /// <summary>Last successful backup (manual or automatic).</summary>
        public DateTime? LastBackupAt { get; set; }

        /// <summary>Fingerprint of the data the last backup contained.</summary>
        public string? LastBackupHash { get; set; }

        /// <summary>The controller's own name as last read in Xbox mode: PC mode can't read it, so it is shown from here.</summary>
        public string? LastControllerName { get; set; }

        /// <summary>Latest firmware versions published by Razer (last successful check).</summary>
        public FirmwareRecord? LatestFirmware { get; set; }

        /// <summary>Last firmware versions seen per controller id (to notice firmware updates).</summary>
        public Dictionary<string, FirmwareRecord> KnownFirmware { get; set; } = [];

        /// <summary>Firmware of the controller seen most recently on a healthy connect.</summary>
        public FirmwareRecord? LastSeenFirmware()
        {
            return this.KnownFirmware.Values.OrderByDescending(x => x.SeenAt).FirstOrDefault();
        }
    }
}