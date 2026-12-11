using System.IO;

namespace WolverineTool.Models.Settings
{
    /// <summary>
    /// Fixed locations, known before the settings are read.
    /// </summary>
    /// <param name="DefaultDataDir">Documents\Wolverine Tool; config.json always lives here, so it survives reinstalls and data-folder changes.</param>
    /// <param name="LegacyProjectRoot">&lt;project&gt;\layout\WolverineTool.exe → &lt;project&gt;: where profiles were kept before the data folder existed.</param>
    public record AppLocations(string DefaultDataDir, string LegacyProjectRoot)
    {
        public string ConfigFile => Path.Combine(this.DefaultDataDir, "config.json");
    }
}