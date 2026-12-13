using ControllerAPIs;

namespace WolverineTool.Interfaces
{
    public interface IControllerSessionFactory
    {
        /// <summary>Xbox mode: wraps the controller object Razer's library found.</summary>
        IControllerSession CreateXbox(HaileyControllerObject controller);

        /// <summary>PC mode: opens the HID configuration interface at <paramref name="configPath"/>.</summary>
        IControllerSession CreatePc(string configPath);
    }
}
