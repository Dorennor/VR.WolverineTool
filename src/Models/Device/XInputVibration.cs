using System.Runtime.InteropServices;

namespace VR.WolverineTool.Models.Device
{
    /// <summary>XINPUT_VIBRATION: motor speeds 0..65535 (left = low-frequency, right = high-frequency).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct XInputVibration
    {
        public ushort LeftMotorSpeed;
        public ushort RightMotorSpeed;

        public XInputVibration(ushort left, ushort right)
        {
            this.LeftMotorSpeed = left;
            this.RightMotorSpeed = right;
        }
    }
}