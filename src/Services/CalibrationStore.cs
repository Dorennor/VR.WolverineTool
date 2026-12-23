using System.IO;
using System.Text.Json;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Calibration;

namespace VR.WolverineTool.Services
{
    public class CalibrationStore : ICalibrationStore
    {
        private readonly string profilesRoot;

        public CalibrationStore(IAppPaths paths)
        {
            this.profilesRoot = paths.ProfilesDir;
        }

        public string FactoryFile(string controllerId)
        {
            return Path.Combine(this.Dir(controllerId), "factory.json");
        }

        public bool SaveFactoryIfMissing(string controllerId, CalibrationSet set)
        {
            if (!set.SticksPlausible || File.Exists(this.FactoryFile(controllerId)))
                return false;

            SafeFile.WriteAllText(this.FactoryFile(controllerId), JsonSerializer.Serialize(set, JsonDefaults.Options));

            return true;
        }

        public string SaveHistory(string controllerId, string label, CalibrationSet set)
        {
            var file = Path.Combine(this.Dir(controllerId), $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{label}.json");
            SafeFile.WriteAllText(file, JsonSerializer.Serialize(set, JsonDefaults.Options));

            return file;
        }

        public CalibrationSet? LoadFactory(string controllerId)
        {
            return Load(this.FactoryFile(controllerId));
        }

        public CalibrationSet? LoadLatestBefore(string controllerId)
        {
            var dir = this.Dir(controllerId);

            if (!Directory.Exists(dir))
                return null;

            var file = Directory.GetFiles(dir, "*_before-*.json").OrderByDescending(x => x).FirstOrDefault();

            if (file == null)
                return null;

            return Load(file);
        }

        private static CalibrationSet? Load(string file)
        {
            if (!File.Exists(file))
                return null;

            try
            {
                return JsonSerializer.Deserialize<CalibrationSet>(File.ReadAllText(file), JsonDefaults.Options);
            }
            catch (Exception)
            {
                // Treated like a missing backup: the restore is not offered.
                return null;
            }
        }

        private string Dir(string controllerId)
        {
            var safe = new string([.. controllerId.Where(char.IsLetterOrDigit)]);

            if (safe.Length == 0)
                safe = "controller";

            return Path.Combine(this.profilesRoot, "calibration", safe);
        }
    }
}