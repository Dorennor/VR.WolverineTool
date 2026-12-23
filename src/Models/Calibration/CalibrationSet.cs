namespace VR.WolverineTool.Models.Calibration
{
    /// <remarks>The triggers are only shown: like Razer's apps for this controller, only the sticks are ever calibrated or restored.</remarks>
    public record CalibrationSet(StickCal? LeftStick, StickCal? RightStick, TriggerCal? LeftTrigger, TriggerCal? RightTrigger)
    {
        public bool SticksPlausible => this.LeftStick?.IsPlausible == true && this.RightStick?.IsPlausible == true;
    }
}