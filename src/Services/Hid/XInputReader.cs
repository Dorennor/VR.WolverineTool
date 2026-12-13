using System.Runtime.InteropServices;

using Windows.Gaming.Input;

using WolverineTool.Models.Calibration;
using WolverineTool.Models.Device;

namespace WolverineTool.Services.Hid
{
    /// <summary>
    /// PC mode's input tester: the controller is an XInput gamepad there, so buttons and positions come from XInput
    /// (what games see). Reads the first connected XInput pad.
    /// </summary>
    public static partial class XInputReader
    {
        private const int MaxUsers = 4;
        private const double StickRange = 32767.0;
        private const double TriggerRange = 255.0;

        private static readonly (ushort Bit, GamepadButtons Button)[] ButtonMap =
        [
            (0x0001, GamepadButtons.DPadUp), (0x0002, GamepadButtons.DPadDown), (0x0004, GamepadButtons.DPadLeft), (0x0008, GamepadButtons.DPadRight),
            (0x0010, GamepadButtons.Menu), (0x0020, GamepadButtons.View), (0x0040, GamepadButtons.LeftThumbstick), (0x0080, GamepadButtons.RightThumbstick),
            (0x0100, GamepadButtons.LeftShoulder), (0x0200, GamepadButtons.RightShoulder),
            (0x1000, GamepadButtons.A), (0x2000, GamepadButtons.B), (0x4000, GamepadButtons.X), (0x8000, GamepadButtons.Y),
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
        /// Y is flipped to match Razer's Xbox-mode reading (up = negative), which the calibration window expects.
        /// </summary>
        public static InputState ToInput(XInputGamepad pad)
        {
            var buttons = GamepadButtons.None;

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
