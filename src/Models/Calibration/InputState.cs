using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Models.Calibration
{
    /// <summary>What games see (XInput): buttons, sticks −1..1, triggers 0..1.</summary>
    public record InputState(PadButtons Buttons, double LX, double LY, double RX, double RY, double LT, double RT);
}