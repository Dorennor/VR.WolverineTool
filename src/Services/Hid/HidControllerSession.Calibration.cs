using WolverineTool.Models.Calibration;
using WolverineTool.Models.Device;

namespace WolverineTool.Services.Hid
{
    /// <summary>
    /// Calibration and the input tester in PC mode (Synapse's "Analog Input Calibration Data", docs/pc-mode-protocol.md).
    /// The sticks' calibration is the same storage Xbox mode reads and writes.
    /// </summary>
    public partial class HidControllerSession
    {
        private const byte LeftStickAnalog = 1;
        private const byte RightStickAnalog = 2;
        private const byte LeftTriggerAnalog = 4;
        private const byte RightTriggerAnalog = 8;
        private const int CalibrationBytes = 33;

        /// <summary>Time the controller needs before a written calibration reads back (as in Xbox mode).</summary>
        private const int CalibrationSettleMs = 150;

        // Value positions in the calibration record (16-bit big-endian, after the analog id).
        private const int LeftStickField = 0;

        private const int RightStickField = 6;
        private const int LeftTriggerField = 12;
        private const int RightTriggerField = 14;

        public Task<CalibrationSet> ReadCalibrationAsync()
        {
            return Task.Run(() => this.Locked(() => new CalibrationSet(
                this.ReadStickCal(LeftStickAnalog, LeftStickField),
                this.ReadStickCal(RightStickAnalog, RightStickField),
                this.ReadTriggerCal(LeftTriggerAnalog, LeftTriggerField),
                this.ReadTriggerCal(RightTriggerAnalog, RightTriggerField))));
        }

        public Task<bool> WriteStickCalibrationAsync(int joystick, StickCal cal)
        {
            return Task.Run(() => this.Locked(() =>
            {
                var (analog, field) = StickIds(joystick);
                var record = NewRecord(analog);
                PutValues(record, field, cal.XMid, cal.XMin, cal.XMax, cal.YMid, cal.YMin, cal.YMax);
                var ok = this.Set(RazerCommands.SetAnalogCalibration, record);
                Thread.Sleep(CalibrationSettleMs);
                var readBack = this.ReadStickCal(analog, field);
                this.log.Write($"stick {joystick} calibration write {cal} -> {ok}; read back {readBack}");

                return ok && readBack == cal;
            }));
        }

        public Task<bool> WriteTriggerCalibrationAsync(int trigger, TriggerCal cal)
        {
            return Task.Run(() => this.Locked(() =>
            {
                var (analog, field) = TriggerIds(trigger);
                var record = NewRecord(analog);
                PutValues(record, field, cal.Min, cal.Max);
                var ok = this.Set(RazerCommands.SetAnalogCalibration, record);
                Thread.Sleep(CalibrationSettleMs);
                var readBack = this.ReadTriggerCal(analog, field);
                this.log.Write($"trigger {trigger} calibration write {cal} -> {ok}; read back {readBack}");

                return ok && readBack == cal;
            }));
        }

        /// <summary>Polled every 40 ms by the calibration window, so it is not logged.</summary>
        public Task<AdcSample?> ReadAdcAsync()
        {
            return Task.Run(() => this.Locked(() =>
            {
                var response = this.protocol.Get(RazerCommands.RawAnalog);

                if (response is not { Ok: true })
                    return null;

                return ToSample(response.Data);
            }));
        }

        public Task<InputState?> ReadInputAsync()
        {
            return Task.FromResult(XInputReader.Read());
        }

        /// <summary>
        /// Through XInput, as a game rumbles (no Razer command: the firmware's own "play once" is untested). The
        /// controller's active-slot strength scales it on top.
        /// </summary>
        public async Task<bool> VibrateAsync(int level, uint milliseconds = 500)
        {
            if (!XInputReader.Vibrate(level))
                return false;

            try
            {
                await Task.Delay((int)milliseconds);
            }
            finally
            {
                XInputReader.Vibrate(0);
            }

            return true;
        }

        public static AdcSample? ToSample(byte[] data)
        {
            if (data.Length < 12)
                return null;

            return new AdcSample(Value(data, 0), Value(data, 2), Value(data, 4), Value(data, 6), Value(data, 8), Value(data, 10));
        }

        public static StickCal? ToStickCal(byte[] record, int field)
        {
            if (record.Length < CalibrationBytes)
                return null;

            var at = 1 + (field * 2);

            // Stored as mid, min, max per axis.
            return new StickCal(
                Value(record, at + 2), Value(record, at), Value(record, at + 4),
                Value(record, at + 8), Value(record, at + 6), Value(record, at + 10));
        }

        public static TriggerCal? ToTriggerCal(byte[] record, int field)
        {
            if (record.Length < CalibrationBytes)
                return null;

            var at = 1 + (field * 2);

            return new TriggerCal(Value(record, at), Value(record, at + 2));
        }

        private static (byte Analog, int Field) StickIds(int joystick)
        {
            if (joystick == 1)
                return (LeftStickAnalog, LeftStickField);

            if (joystick == 2)
                return (RightStickAnalog, RightStickField);

            throw new ArgumentOutOfRangeException(nameof(joystick));
        }

        private static (byte Analog, int Field) TriggerIds(int trigger)
        {
            if (trigger == 1)
                return (LeftTriggerAnalog, LeftTriggerField);

            if (trigger == 2)
                return (RightTriggerAnalog, RightTriggerField);

            throw new ArgumentOutOfRangeException(nameof(trigger));
        }

        /// <summary>The analog id followed by zeros, like Synapse sends.</summary>
        private static byte[] NewRecord(byte analog)
        {
            var record = new byte[CalibrationBytes];
            record[0] = analog;

            return record;
        }

        private static void PutValues(byte[] record, int field, params int[] values)
        {
            for (var i = 0; i < values.Length; i++)
            {
                var at = 1 + ((field + i) * 2);
                record[at] = (byte)(values[i] >> 8);
                record[at + 1] = (byte)values[i];
            }
        }

        private static int Value(byte[] data, int at)
        {
            return (data[at] << 8) | data[at + 1];
        }

        private StickCal? ReadStickCal(byte analog, int field)
        {
            var data = this.Get(RazerCommands.AnalogCalibration, analog);

            if (data == null || data[0] != analog)
                return null;

            return ToStickCal(data, field);
        }

        private TriggerCal? ReadTriggerCal(byte analog, int field)
        {
            var data = this.Get(RazerCommands.AnalogCalibration, analog);

            if (data == null || data[0] != analog)
                return null;

            return ToTriggerCal(data, field);
        }
    }
}