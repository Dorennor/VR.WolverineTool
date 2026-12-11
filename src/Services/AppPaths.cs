using System.IO;

using WolverineTool.Interfaces;
using WolverineTool.Models.Settings;

namespace WolverineTool.Services
{
    public class AppPaths : IAppPaths
    {
        private readonly AppLocations locations;
        private readonly ISettingsService settings;

        public AppPaths(AppLocations locations, ISettingsService settings)
        {
            this.locations = locations;
            this.settings = settings;
        }

        public string DefaultDataDir => this.locations.DefaultDataDir;

        public string ConfigFile => this.locations.ConfigFile;

        public string LegacyProjectRoot => this.locations.LegacyProjectRoot;

        public string DataDir
        {
            get
            {
                var custom = this.settings.Current.DataDir;

                if (string.IsNullOrWhiteSpace(custom))
                    return this.DefaultDataDir;

                return custom;
            }
        }

        public string ProfilesDir => Path.Combine(this.DataDir, "profiles");

        public string LogsDir => Path.Combine(this.DataDir, "logs");

        public string DefaultBackupDir => Path.Combine(this.DataDir, "backups");

        public string BackupDir
        {
            get
            {
                var custom = this.settings.Current.BackupDir;

                if (string.IsNullOrWhiteSpace(custom))
                    return this.DefaultBackupDir;

                return custom;
            }
        }

        public string SessionFile => Path.Combine(this.DataDir, "session.json");

        public string AutoReconnectFile => Path.Combine(this.LogsDir, "autoreconnect.txt");
    }
}