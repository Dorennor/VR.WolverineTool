using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>A connection to the controller, in Xbox mode (Windows' Xbox controller driver) or PC mode (HID).</summary>
    public interface IControllerSession : IDisposable
    {
        string Id { get; }

        ControllerMode Mode { get; }

        /// <summary>In Xbox mode Windows passes the controller's replies on only while the app owns the foreground window.</summary>
        bool NeedsForeground { get; }

        /// <summary>False while this connection is read-only.</summary>
        bool CanWrite { get; }

        /// <summary>
        /// Is this session trustworthy? Bad sessions return garbage silently, so nothing may be written in one.
        /// </summary>
        Task<HealthCheckResult> HealthCheckAsync();

        Task<DeviceInfo> ReadInfoAsync();

        /// <summary>Read a slot until two consecutive valid reads agree.</summary>
        Task<SlotRead> ReadSlotAsync(int slot);

        /// <summary>Write a profile to a slot and verify by reading back. Returns the remaining differences (empty = success).</summary>
        Task<List<string>> WriteSlotAsync(int slot, Profile profile, IList<uint> customColorsBgr, IProgress<string>? progress = null);

        /// <summary>Null when the controller didn't answer.</summary>
        Task<int?> ReadActiveSlotAsync();

        Task<bool> SetActiveSlotAsync(int slot);

        /// <summary>Returns null on success, otherwise the error.</summary>
        Task<string?> SetControllerNameAsync(string name);
    }
}