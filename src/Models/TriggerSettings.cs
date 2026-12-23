namespace VR.WolverineTool.Models
{
    public class TriggerSettings : Observable
    {
        private string mode = "analog";
        private int rangeFrom;
        private int rangeTo = 100;
        private int actuationPoint = 10;
        private bool rapidTrigger;

        public string Mode
        {
            get => this.mode;
            set => this.Set(ref this.mode, value);
        }

        public int RangeFrom
        {
            get => this.rangeFrom;
            set => this.Set(ref this.rangeFrom, Math.Clamp(value, 0, 100));
        }

        public int RangeTo
        {
            get => this.rangeTo;
            set => this.Set(ref this.rangeTo, Math.Clamp(value, 0, 100));
        }

        public int ActuationPoint
        {
            get => this.actuationPoint;
            set => this.Set(ref this.actuationPoint, Math.Clamp(value, 0, 100));
        }

        public bool RapidTrigger
        {
            get => this.rapidTrigger;
            set => this.Set(ref this.rapidTrigger, value);
        }

        public void ResetToDefaults()
        {
            this.Mode = "analog";
            this.RangeFrom = 0;
            this.RangeTo = 100;
            this.ActuationPoint = 10;
            this.RapidTrigger = false;
        }
    }
}