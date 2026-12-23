namespace VR.WolverineTool.Models.Calibration
{
    /// <remarks>
    /// Trigger calibration is NOT readable on the Wolverine V3 Pro: GetTriggerCalibrationData(1|2)
    /// returns the first 4 bytes of the matching STICK's data (LT = left stick xMid/xMin, RT = right
    /// stick xMid/xMin). Razer's app only calibrates triggers on the Silver family; for the V3 Pro it
    /// calibrates sticks only. So Wolverine Tool never writes or restores trigger calibration.
    /// </remarks>
    public record CalibrationSet(StickCal? LeftStick, StickCal? RightStick, TriggerCal? LeftTrigger, TriggerCal? RightTrigger)
    {
        public bool SticksPlausible => this.LeftStick?.IsPlausible == true && this.RightStick?.IsPlausible == true;
    }
}