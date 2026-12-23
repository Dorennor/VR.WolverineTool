namespace VR.WolverineTool.Services.Calibration
{
    /// <summary>
    /// Display-only hysteresis for a raw sensor value: Hall sensors wobble by a few counts at rest, which looked like
    /// stick drift in the calibration view. The shown value changes only when the sensor moves more than
    /// <see cref="Band"/> counts from it, so real movement still shows at once. Calibration itself uses the raw values.
    /// </summary>
    public class SensorStabilizer
    {
        /// <summary>About 0.25 % of the 12-bit range: above the resting noise, far below any deliberate movement.</summary>
        public const int DefaultBand = 10;

        private int? shown;

        public SensorStabilizer(int band = DefaultBand)
        {
            this.Band = band;
        }

        public int Band { get; }

        public int Update(int sample)
        {
            if (this.shown is not int current || Math.Abs(sample - current) > this.Band)
                this.shown = sample;

            return this.shown.Value;
        }
    }
}