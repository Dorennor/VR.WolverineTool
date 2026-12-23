using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Calibration;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Services.Calibration
{
    /// <summary>
    /// Stick calibration wizard (same method and constants as Razer's recalibration page):
    ///  1. four times: push the stick to the edge and let it spring back — each return to center is
    ///     captured once the stick is still; center = average; every capture must be within 3 % of it;
    ///  2. three full rotations along the edge (all 8 sectors per rotation) tracking min/max;
    ///  3. boundaries are pulled inwards by 12 % of each half-range (TOLERANCE = 12).
    /// Feed it raw ADC samples; it never touches the controller itself.
    /// </summary>
    public class StickCalibrator
    {
        public const int RequiredCenterCaptures = 4;
        public const int RequiredRotations = 3;
        public const int Sectors = 8;

        private const double EdgeRatio = 0.75;
        private const double CenterRatio = 0.25;
        private const double RotationRadiusRatio = 0.6;

        /// <summary>Counts a resting stick may still wobble.</summary>
        private const int StillJitter = 24;

        /// <summary>Capture spread allowed around the center.</summary>
        private const double DeadzoneRatio = 0.03;

        /// <summary>Boundary shrink.</summary>
        private const double Tolerance = 0.12;

        /// <summary>Real travel is ≈1300 counts from center; the result must show at least about half of that in every direction.</summary>
        private const double MinTravel = 600;

        /// <summary>Half-range used when there is no plausible calibration to judge movement against.</summary>
        private const double DefaultHalfRange = 1200;

        private static readonly TimeSpan StillTime = TimeSpan.FromMilliseconds(350);

        private readonly List<(double X, double Y)> captures = [];
        private readonly List<(int X, int Y)> settle = [];
        private readonly HashSet<int> sectors = [];

        // The stick's real travel is much smaller than the 0..4096 ADC span (≈ ±1300 counts around ≈2000-2200 on a V3 Pro),
        // so movement is judged against the stick's CURRENT calibration (mid/min/max read from the controller).
        private readonly double refX;

        private readonly double refY;
        private readonly double refXNeg;
        private readonly double refXPos;
        private readonly double refYNeg;
        private readonly double refYPos;

        private DateTime settleStart;
        private double centerX;
        private double centerY;
        private int minX;
        private int maxX;
        private int minY;
        private int maxY;

        public StickCalibrator(StickCal? reference)
        {
            if (reference is { IsPlausible: true } current)
            {
                this.refX = current.XMid;
                this.refY = current.YMid;
                this.refXNeg = current.XMid - current.XMin;
                this.refXPos = current.XMax - current.XMid;
                this.refYNeg = current.YMid - current.YMin;
                this.refYPos = current.YMax - current.YMid;
            }
            else
            {
                this.refX = AdcRange.Center;
                this.refY = AdcRange.Center;
                this.refXNeg = DefaultHalfRange;
                this.refXPos = DefaultHalfRange;
                this.refYNeg = DefaultHalfRange;
                this.refYPos = DefaultHalfRange;
            }
        }

        public StickCalibrationPhase State { get; private set; } = StickCalibrationPhase.PushToEdge;

        public int CenterCaptures => this.captures.Count;

        public int Rotations { get; private set; }

        public int SectorsHit => this.sectors.Count;

        public StickCal? Result { get; private set; }

        /// <summary>Localization key of the reason when <see cref="State"/> is Failed.</summary>
        public string? FailureKey { get; private set; }

        /// <summary>Overall progress 0..1 for the progress bar: centering counts 40 %, rotating 60 %.</summary>
        public double Progress
        {
            get
            {
                if (this.State == StickCalibrationPhase.Done)
                    return 1;

                var centering = (double)this.CenterCaptures / RequiredCenterCaptures;
                var rotating = (this.Rotations + ((double)this.SectorsHit / Sectors)) / RequiredRotations;

                return (0.4 * centering) + (0.6 * Math.Min(1, rotating));
            }
        }

        public void Feed(int x, int y, DateTime now)
        {
            var (nx, ny) = this.Normalize(x, y);

            switch (this.State)
            {
                case StickCalibrationPhase.PushToEdge:
                    if (Math.Sqrt((nx * nx) + (ny * ny)) >= EdgeRatio)
                        this.State = StickCalibrationPhase.ReturnToCenter;

                    break;

                case StickCalibrationPhase.ReturnToCenter:
                    if (Math.Abs(nx) < CenterRatio && Math.Abs(ny) < CenterRatio)
                    {
                        this.State = StickCalibrationPhase.Settling;
                        this.settle.Clear();
                        this.settleStart = now;
                        this.settle.Add((x, y));
                    }

                    break;

                case StickCalibrationPhase.Settling:
                    this.FeedSettling(x, y, nx, ny, now);
                    break;

                case StickCalibrationPhase.Rotate:
                    this.FeedRotate(x, y, nx, ny);
                    break;

                default:
                    break;
            }
        }

        /// <summary>Position normalized to the reference calibration: 0 = center, ±1 ≈ edge.</summary>
        private (double X, double Y) Normalize(int x, int y)
        {
            double nx;
            double ny;

            if (x >= this.refX)
                nx = (x - this.refX) / this.refXPos;
            else
                nx = (x - this.refX) / this.refXNeg;

            if (y >= this.refY)
                ny = (y - this.refY) / this.refYPos;
            else
                ny = (y - this.refY) / this.refYNeg;

            return (nx, ny);
        }

        private void FeedSettling(int x, int y, double nx, double ny, DateTime now)
        {
            if (Math.Abs(nx) >= CenterRatio || Math.Abs(ny) >= CenterRatio)
            {
                this.State = StickCalibrationPhase.ReturnToCenter;

                return;
            }

            // Still moving: restart the stillness window.
            if (this.settle.Count > 0 && (Math.Abs(x - this.settle[0].X) > StillJitter || Math.Abs(y - this.settle[0].Y) > StillJitter))
            {
                this.settle.Clear();
                this.settleStart = now;
            }

            this.settle.Add((x, y));

            if (now - this.settleStart < StillTime || this.settle.Count < 4)
                return;

            this.captures.Add((this.settle.Average(s => s.X), this.settle.Average(s => s.Y)));

            if (this.captures.Count < RequiredCenterCaptures)
            {
                this.State = StickCalibrationPhase.PushToEdge;

                return;
            }

            this.centerX = this.captures.Average(c => c.X);
            this.centerY = this.captures.Average(c => c.Y);
            var allowed = DeadzoneRatio * AdcRange.Center;

            if (this.captures.Any(c => Math.Abs(c.X - this.centerX) > allowed || Math.Abs(c.Y - this.centerY) > allowed))
            {
                this.Fail("Cal.ErrCenterUnstable");

                return;
            }

            this.minX = (int)this.centerX;
            this.maxX = (int)this.centerX;
            this.minY = (int)this.centerY;
            this.maxY = (int)this.centerY;
            this.State = StickCalibrationPhase.Rotate;
        }

        private void FeedRotate(int x, int y, double nx, double ny)
        {
            this.minX = Math.Min(this.minX, x);
            this.maxX = Math.Max(this.maxX, x);
            this.minY = Math.Min(this.minY, y);
            this.maxY = Math.Max(this.maxY, y);

            if (Math.Sqrt((nx * nx) + (ny * ny)) < RotationRadiusRatio)
                return;

            var angle = (Math.Atan2(ny, nx) * 180 / Math.PI) + 180;
            this.sectors.Add((int)(angle / 45) % Sectors);

            if (this.sectors.Count < Sectors)
                return;

            this.Rotations++;
            this.sectors.Clear();

            if (this.Rotations >= RequiredRotations)
                this.Finish();
        }

        private void Finish()
        {
            var cx = (int)Math.Round(this.centerX);
            var cy = (int)Math.Round(this.centerY);
            var keep = 1 - Tolerance;
            var calibration = new StickCal(
                (int)Math.Floor(cx - ((cx - this.minX) * keep)),
                cx,
                (int)Math.Floor(cx + ((this.maxX - cx) * keep)),
                (int)Math.Floor(cy - ((cy - this.minY) * keep)),
                cy,
                (int)Math.Floor(cy + ((this.maxY - cy) * keep)));

            var travelledEnough = cx - this.minX >= MinTravel && this.maxX - cx >= MinTravel && cy - this.minY >= MinTravel && this.maxY - cy >= MinTravel;

            if (!calibration.IsPlausible || !travelledEnough)
            {
                this.Fail("Cal.ErrRange");

                return;
            }

            this.Result = calibration;
            this.State = StickCalibrationPhase.Done;
        }

        private void Fail(string key)
        {
            this.FailureKey = key;
            this.State = StickCalibrationPhase.Failed;
        }
    }
}