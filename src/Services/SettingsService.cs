using System.IO;
using System.Text.Json;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Settings;

namespace VR.WolverineTool.Services
{
    public class SettingsService : ISettingsService
    {
        private readonly AppLocations locations;

        public SettingsService(AppLocations locations)
        {
            this.locations = locations;
        }

        public AppSettings Current { get; private set; } = new();

        public void Load()
        {
            try
            {
                if (File.Exists(this.locations.ConfigFile))
                    this.Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(this.locations.ConfigFile), JsonDefaults.Options) ?? new();
            }
            catch (Exception)
            {
                this.Current = new();
                this.KeepDamagedFile();
            }

            Clamp(this.Current);
        }

        public void Save()
        {
            try
            {
                SafeFile.WriteAllText(this.locations.ConfigFile, JsonSerializer.Serialize(this.Current, JsonDefaults.Options));
            }
            catch (Exception)
            {
                // A settings file that can't be written must not take the app down; the values stay in memory.
            }
        }

        /// <summary>The next save would overwrite the unreadable file, and with it the folders the user had chosen.</summary>
        private void KeepDamagedFile()
        {
            try
            {
                File.Copy(this.locations.ConfigFile, this.locations.ConfigFile + ".damaged", overwrite: true);
            }
            catch (Exception)
            {
                // The app starts with default settings either way.
            }
        }

        /// <summary>A hand-edited or old config.json may hold values the Settings window would never accept.</summary>
        private static void Clamp(AppSettings settings)
        {
            settings.LogRetentionDays = Math.Clamp(settings.LogRetentionDays, 1, AppSettings.MaxLogRetentionDays);
            settings.AutoBackupDays = Math.Clamp(settings.AutoBackupDays, 1, AppSettings.MaxAutoBackupDays);
            settings.BackupKeepCount = Math.Clamp(settings.BackupKeepCount, 0, AppSettings.MaxBackupKeepCount);
            settings.KnownFirmware ??= [];
        }
    }
}