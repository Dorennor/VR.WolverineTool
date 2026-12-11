using WolverineTool.Models.Device;

namespace WolverineTool.Interfaces
{
    /// <summary>
    /// What Windows (Plug and Play) knows about the controller — independent of Razer's library, which
    /// only sees the controller while the app is in front (foreground rule).
    /// </summary>
    public interface IDevicePresenceService
    {
        /// <summary>Null if the query failed (then don't guess).</summary>
        PresenceResult? Check();
    }
}