using VR.WolverineTool.Models.Device;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>
    /// Asks Razer's public firmware manifests (the same ones Razer's app uses) for the latest versions.
    /// Check only — flashing is left to Razer's official updater (a failed flash can brick the controller).
    /// </summary>
    public interface IFirmwareUpdateService
    {
        /// <summary>Razer's support page with the official V3 Pro firmware updater.</summary>
        string UpdaterPage { get; }

        /// <summary>Null when Razer's server answered for none of the parts.</summary>
        Task<LatestFirmware?> FetchAsync();
    }
}