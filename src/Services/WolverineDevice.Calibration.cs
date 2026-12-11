using ControllerAPIs;

using WolverineTool.Helpers;
using WolverineTool.Models.Calibration;

namespace WolverineTool.Services
{
    /// <summary>Calibration, raw sensor reads and the input tester.</summary>
    public partial class WolverineDevice
    {
        public const int AdcMax = 4096;
        public const int AdcCenter = 2048;

        /// <summary>Time the controller needs before a written calibration reads back.</summary>
        private const int CalibrationSettleMs = 150;

        /// <summary>All four motors.</summary>
        private const int AllMotorsMask = 15;

        public Task<CalibrationSet> ReadCalibrationAsync()
        {
            return this.Run(() => new CalibrationSet(this.ReadStick(LeftId), this.ReadStick(RightId), this.ReadTriggerCal(LeftId), this.ReadTriggerCal(RightId)));
        }

        /// <summary>Write one stick's calibration and verify by reading it back.</summary>
        public Task<bool> WriteStickCalibrationAsync(int joystick, StickCal cal)
        {
            return this.Run(() =>
            {
                var data = new HaileyJoystickCalibrationData { CalDataJS = NativeCalibration.ToNative(cal) };
                var ok = this.Do($"SetJoystickCalibrationData({joystick})", () => this.controller.SetJoystickCalibrationData((byte)joystick, data));
                Thread.Sleep(CalibrationSettleMs);
                var readBack = this.ReadStick((byte)joystick);
                this.log.Write($"stick {joystick} calibration write {cal} -> {ok}; read back {readBack}");

                return ok && readBack == cal;
            });
        }

        public Task<bool> WriteTriggerCalibrationAsync(int trigger, TriggerCal cal)
        {
            return this.Run(() =>
            {
                var data = new HaileyTriggerCalibrationData { CalDataTR = NativeCalibration.ToNative(cal) };
                var ok = this.Do($"SetTriggerCalibrationData({trigger})", () => this.controller.SetTriggerCalibrationData((byte)trigger, data));
                Thread.Sleep(CalibrationSettleMs);
                var readBack = this.ReadTriggerCal((byte)trigger);
                this.log.Write($"trigger {trigger} calibration write {cal} -> {ok}; read back {readBack}");

                return ok && readBack == cal;
            });
        }

        /// <summary>Raw analog values (sticks/triggers). Null when the read failed (it intermittently does).</summary>
        public Task<AdcSample?> ReadAdcAsync()
        {
            return this.Run(this.ReadAdc);
        }

        public Task<InputState?> ReadInputAsync()
        {
            return this.Run(this.ReadInput);
        }

        /// <summary>Short rumble on all motors, like Razer's app does for feedback.</summary>
        public Task<bool> VibrateAsync(int level, uint milliseconds = 500)
        {
            return this.Run(() => this.Do("Vibrate", () => this.controller.Vibrate(AllMotorsMask, level, milliseconds)));
        }

        private StickCal? ReadStick(byte id)
        {
            var data = this.SafeCall(() => this.controller.GetJoystickCalibrationData(id), null, $"GetJoystickCalibrationData({id})");

            if (data == null)
                return null;

            return NativeCalibration.ToStickCal(data.CalDataJS);
        }

        private TriggerCal? ReadTriggerCal(byte id)
        {
            var data = this.SafeCall(() => this.controller.GetTriggerCalibrationData(id), null, $"GetTriggerCalibrationData({id})");

            if (data == null)
                return null;

            return NativeCalibration.ToTriggerCal(data.CalDataTR);
        }

        /// <summary>Polled every 40 ms, so failures are not logged (unlike <see cref="SafeCall"/>).</summary>
        private AdcSample? ReadAdc()
        {
            try
            {
                return NativeCalibration.ToSample(this.controller.GetADCInfo());
            }
            catch (Exception)
            {
                return null;
            }
        }

        private InputState? ReadInput()
        {
            try
            {
                var reading = this.controller.GetCurrentReading();

                return new InputState(reading.Buttons, reading.LeftThumbstickX, reading.LeftThumbstickY, reading.RightThumbstickX, reading.RightThumbstickY, reading.LeftTrigger, reading.RightTrigger);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}