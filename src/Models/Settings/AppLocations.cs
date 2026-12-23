using System.IO;

namespace VR.WolverineTool.Models.Settings
{
    /// <summary>
    /// Fixed locations, known before the settings are read.
    /// </summary>
    /// <param name="DefaultDataDir">Documents\Wolverine Tool; config.json always lives here, so it survives reinstalls and data-folder changes.</param>
    /// <param name="UpdatesDir">Downloaded installers of new versions, deleted on the next start.</param>
    public record AppLocations(string DefaultDataDir, string UpdatesDir)
    {
        public string ConfigFile => Path.Combine(this.DefaultDataDir, "config.json");
    }
}