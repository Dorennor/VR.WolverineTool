using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Calibration;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Services.Calibration
{
    /// <summary>
    /// Trigger calibration wizard (Razer's method): measure the released value, then fully press
    /// and hold 2 s (Min = pressed), then release (Max = released). The range is widened outward by
    /// 5 % (pressed end) and 2 % (released end) of the 2048-count nominal travel.
    /// Not offered on the V3 Pro (see <see cref="CalibrationSet"/>), kept for controllers that support it.
    /// </summary>
    public class TriggerCalibrator
    {
        public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(2);

        private const double Travel = 2048;
        private const int StillJitter = 20;
        private const double PressStart = 0.30;
        private const double HoldBackoff = 0.05;
        private const double ReleaseBand = 0.11;
        private const double MinIndent = 0.05;
        private const double MaxIndent = 0.02;
        private const int MinSamples = 5;

        private static readonly TimeSpan RestTime = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(250);

        private readonly List<int> buffer = [];
        private DateTime windowStart;
        private double rest;
        private int extreme;
        private DateTime extremeAt;
        private double pressed;

        public TriggerCalibrationPhase State { get; private set; } = TriggerCalibrationPhase.Rest;

        public double HoldProgress { get; private set; }

        public TriggerCal? Result { get; private set; }

        /// <summary>Localization key of the reason when <see cref="State"/> is Failed.</summary>
        public string? FailureKey { get; private set; }

        /// <summary>Overall progress 0..1 for the progress bar.</summary>
        public double Progress
        {
            get
            {
                switch (this.State)
                {
                    case TriggerCalibrationPhase.Rest:
                        return 0.05;

                    case TriggerCalibrationPhase.Press:
                        return 0.2;

                    case TriggerCalibrationPhase.Hold:
                        return 0.2 + (0.6 * this.HoldProgress);

                    case TriggerCalibrationPhase.Release:
                        return 0.85;

                    case TriggerCalibrationPhase.Done:
                        return 1;

                    default:
                        return 0;
                }
            }
        }

        public void Feed(int value, DateTime now)
        {
            switch (this.State)
            {
                case TriggerCalibrationPhase.Rest:
                    this.FeedRest(value, now);
                    break;

                case TriggerCalibrationPhase.Press:
                    if (Math.Abs(value - this.rest) >= PressStart * Travel)
                    {
                        this.extreme = value;
                        this.extremeAt = now;
                        this.State = TriggerCalibrationPhase.Hold;
                        this.RestartWindow(now);
                    }

                    break;

                case TriggerCalibrationPhase.Hold:
                    this.FeedHold(value, now);
                    break;

                case TriggerCalibrationPhase.Release:
                    this.FeedRelease(value, now);
                    break;

                default:
                    break;
            }
        }

        private void FeedRest(int value, DateTime now)
        {
            this.CollectStill(value, now);

            if (now - this.windowStart < RestTime || this.buffer.Count < MinSamples)
                return;

            this.rest = this.buffer.Average();
            this.buffer.Clear();
            this.State = TriggerCalibrationPhase.Press;
        }

        private void FeedHold(int value, DateTime now)
        {
            var deeper = Math.Abs(value - this.rest) > Math.Abs(this.extreme - this.rest) + StillJitter;

            if (deeper)
            {
                this.extreme = value;
                this.extremeAt = now;
                this.RestartWindow(now);

                return;
            }

            // Let go too early: start the hold again.
            if (Math.Abs(value - this.extreme) > HoldBackoff * Travel)
            {
                if (Math.Abs(value - this.rest) < PressStart * Travel)
                    this.State = TriggerCalibrationPhase.Press;

                this.RestartWindow(now);

                return;
            }

            // Still bottoming out.
            if (now - this.extremeAt < SettleTime)
            {
                this.windowStart = now;

                return;
            }

            this.buffer.Add(value);
            this.HoldProgress = Math.Min(1, (now - this.windowStart).TotalMilliseconds / HoldTime.TotalMilliseconds);

            if (now - this.windowStart < HoldTime)
                return;

            this.pressed = this.buffer.Skip(Math.Max(0, this.buffer.Count - 6)).Average();
            this.buffer.Clear();
            this.State = TriggerCalibrationPhase.Release;
        }

        private void FeedRelease(int value, DateTime now)
        {
            if (Math.Abs(value - this.rest) > ReleaseBand * Travel)
            {
                this.buffer.Clear();

                return;
            }

            this.CollectStill(value, now);

            if (now - this.windowStart >= RestTime && this.buffer.Count >= MinSamples)
                this.Finish(this.buffer.Average());
        }

        /// <summary>Adds the value to the stillness window; a jump restarts the window.</summary>
        private void CollectStill(int value, DateTime now)
        {
            if (this.buffer.Count > 0 && Math.Abs(value - this.buffer[0]) > StillJitter)
                this.buffer.Clear();

            if (this.buffer.Count == 0)
                this.windowStart = now;

            this.buffer.Add(value);
        }

        private void RestartWindow(DateTime now)
        {
            this.buffer.Clear();
            this.windowStart = now;
            this.HoldProgress = 0;
        }

        private void Finish(double released)
        {
            var outwards = 1;

            if (this.pressed <= released)
                outwards = -1;

            var calibration = new TriggerCal(ClampToAdc(this.pressed + (outwards * MinIndent * Travel)), ClampToAdc(released - (outwards * MaxIndent * Travel)));

            if (!calibration.IsPlausible)
            {
                this.FailureKey = "Cal.ErrRange";
                this.State = TriggerCalibrationPhase.Failed;

                return;
            }

            this.Result = calibration;
            this.State = TriggerCalibrationPhase.Done;
        }

        private static int ClampToAdc(double value)
        {
            return (int)Math.Clamp(Math.Round(value), 0, AdcRange.Max);
        }
    }
}