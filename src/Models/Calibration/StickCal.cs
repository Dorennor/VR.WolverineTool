namespace VR.WolverineTool.Models.Calibration
{
    /// <summary>Stick calibration in raw ADC counts (0..4096, center ≈ 2048 on the Wolverine V3 Pro).</summary>
    public record StickCal(int XMin, int XMid, int XMax, int YMin, int YMid, int YMax)
    {
        public bool IsPlausible =>
            this.XMin is > 0 and < 4096 && this.XMax is > 0 and <= 4096 && this.YMin is > 0 and < 4096 && this.YMax is > 0 and <= 4096
            && this.XMin < this.XMid && this.XMid < this.XMax && this.YMin < this.YMid && this.YMid < this.YMax;

        public override string ToString()
        {
            return $"X {this.XMin}/{this.XMid}/{this.XMax}  Y {this.YMin}/{this.YMid}/{this.YMax}";
        }
    }
}