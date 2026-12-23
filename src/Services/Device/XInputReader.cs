using System.Runtime.InteropServices;

using VR.WolverineTool.Models.Calibration;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Services.Device
{
    /// <summary>
    /// The input tester: in both modes the controller is an XInput gamepad, so buttons and positions come from XInput
    /// (what games see). Reads the first connected XInput pad.
    /// </summary>
    public static partial class XInputReader
    {
        private const int MaxUsers = 4;
        private const double StickRange = 32767.0;
        private const double TriggerRange = 255.0;

        private static readonly (ushort Bit, PadButtons Button)[] ButtonMap =
        [
            (0x0001, PadButtons.DPadUp), (0x0002, PadButtons.DPadDown), (0x0004, PadButtons.DPadLeft), (0x0008, PadButtons.DPadRight),
            (0x0010, PadButtons.Menu), (0x0020, PadButtons.View), (0x0040, PadButtons.LeftThumbstick), (0x0080, PadButtons.RightThumbstick),
            (0x0100, PadButtons.LeftShoulder), (0x0200, PadButtons.RightShoulder),
            (0x1000, PadButtons.A), (0x2000, PadButtons.B), (0x4000, PadButtons.X), (0x8000, PadButtons.Y),
        ];

        /// <summary>Both motors at <paramref name="percent"/> % on the first connected pad (0 = stop).</summary>
        public static bool Vibrate(int percent)
        {
            var speed = (ushort)(Math.Clamp(percent, 0, 100) * ushort.MaxValue / 100);
            var vibration = new XInputVibration(speed, speed);

            for (var user = 0; user < MaxUsers; user++)
            {
                if (XInputGetState(user, out _) == 0)
                    return XInputSetState(user, ref vibration) == 0;
            }

            return false;
        }

        public static InputState? Read()
        {
            for (var user = 0; user < MaxUsers; user++)
            {
                if (XInputGetState(user, out var state) == 0)
                    return ToInput(state.Gamepad);
            }

            return null;
        }

        /// <summary>
        /// Y is flipped so up is negative, as the calibration window expects (like the raw sensor values).
        /// </summary>
        public static InputState ToInput(XInputGamepad pad)
        {
            var buttons = PadButtons.None;

            foreach (var (bit, button) in ButtonMap)
            {
                if ((pad.Buttons & bit) != 0)
                    buttons |= button;
            }

            return new InputState(
                buttons,
                Stick(pad.ThumbLX),
                -Stick(pad.ThumbLY),
                Stick(pad.ThumbRX),
                -Stick(pad.ThumbRY),
                pad.LeftTrigger / TriggerRange,
                pad.RightTrigger / TriggerRange);
        }

        private static double Stick(short value)
        {
            return Math.Max(value / StickRange, -1);
        }

        [LibraryImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static partial int XInputGetState(int userIndex, out XInputState state);

        [LibraryImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
        private static partial int XInputSetState(int userIndex, ref XInputVibration vibration);
    }
}