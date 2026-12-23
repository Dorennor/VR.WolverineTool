using System.Runtime.InteropServices;

namespace VR.WolverineTool.Models.Device
{
    /// <summary>XINPUT_STATE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }
}