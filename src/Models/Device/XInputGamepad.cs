using System.Runtime.InteropServices;

namespace VR.WolverineTool.Models.Device
{
    /// <summary>XINPUT_GAMEPAD.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }
}