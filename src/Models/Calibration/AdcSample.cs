namespace VR.WolverineTool.Models.Calibration
{
    /// <summary>One raw sample of all analog inputs.</summary>
    public record AdcSample(int LX, int LY, int RX, int RY, int LT, int RT);
}