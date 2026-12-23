using VR.WolverineTool.Models.Device;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>
    /// What Windows (Plug and Play) knows about the controller — independent of our
    /// connection, which in Xbox mode works only while the app is in front.
    /// </summary>
    public interface IDevicePresenceService
    {
        /// <summary>Null if the query failed (then don't guess).</summary>
        PresenceResult? Check();
    }
}