namespace VR.WolverineTool.Models.Calibration
{
    /// <summary>
    /// Trigger calibration in raw ADC counts. Razer's semantics: Min = value fully pressed and held,
    /// Max = value released and settled (which end is numerically lower varies per unit).
    /// </summary>
    public record TriggerCal(int Min, int Max)
    {
        public bool IsPlausible => this.Min is > 0 and < 4096 && this.Max is > 0 and < 4096 && Math.Abs(this.Max - this.Min) > 300;

        public override string ToString()
        {
            return $"pressed {this.Min} / released {this.Max}";
        }
    }
}