using VR.WolverineTool.Models.Calibration;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>What the calibration &amp; test window needs from a controller connection (Xbox or PC mode).</summary>
    public interface ICalibrationDevice
    {
        /// <summary>Key for the calibration backups.</summary>
        string Id { get; }

        Task<CalibrationSet> ReadCalibrationAsync();

        /// <summary>Writes one stick's calibration (1 left, 2 right) and verifies it by reading it back.</summary>
        Task<bool> WriteStickCalibrationAsync(int joystick, StickCal cal);

        /// <summary>Writes one trigger's calibration (1 left, 2 right) and verifies it by reading it back.</summary>
        Task<bool> WriteTriggerCalibrationAsync(int trigger, TriggerCal cal);

        /// <summary>Raw sensor counts. Null when the read failed.</summary>
        Task<AdcSample?> ReadAdcAsync();

        /// <summary>Buttons and positions as games see them. Null when not available.</summary>
        Task<InputState?> ReadInputAsync();

        /// <summary>Short rumble on all motors at <paramref name="level"/> % (vibration test).</summary>
        Task<bool> VibrateAsync(int level, uint milliseconds = 500);
    }
}