using VR.WolverineTool.Models.Settings;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>The app preferences in config.json.</summary>
    public interface ISettingsService
    {
        AppSettings Current { get; }

        /// <summary>Read config.json; a missing or broken file gives the defaults, out-of-range values are clamped.</summary>
        void Load();

        void Save();
    }
}