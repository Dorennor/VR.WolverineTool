namespace VR.WolverineTool.Models.Enums
{
    /// <summary>How the controller is connected to Windows; switched on the controller itself.</summary>
    public enum ControllerMode
    {
        /// <summary>Xbox mode (USB PID 0x0A3F): Xbox game controller, configured through Windows' Xbox controller driver.</summary>
        Xbox,

        /// <summary>PC mode (USB PID 0x0A4C): XInput gamepad plus HID keyboard / mouse, configured over HID feature reports.</summary>
        Pc,
    }
}