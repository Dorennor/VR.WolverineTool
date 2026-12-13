using WolverineTool.Models;
using WolverineTool.Models.Device;
using WolverineTool.Models.Enums;

namespace WolverineTool.Interfaces
{
    /// <summary>A connection to the controller, in Xbox mode (Razer's library) or PC mode (HID).</summary>
    public interface IControllerSession : IDisposable
    {
        string Id { get; }

        ControllerMode Mode { get; }

        /// <summary>Razer's Xbox-mode library only works while the app owns the foreground window.</summary>
        bool NeedsForeground { get; }

        /// <summary>False while this connection is read-only (PC mode until writes are verified).</summary>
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

        Task<bool> SetActiveSlotAsync(int slot);

        /// <summary>Returns null on success, otherwise the error.</summary>
        Task<string?> SetControllerNameAsync(string name);
    }
}
