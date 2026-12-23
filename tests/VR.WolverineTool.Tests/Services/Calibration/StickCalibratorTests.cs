using VR.WolverineTool.Models.Calibration;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Calibration;

namespace VR.WolverineTool.Tests.Services.Calibration
{
    [TestFixture]
    public class StickCalibratorTests
    {
        private const int Center = 2048;

        private DateTime now;

        [SetUp]
        public void SetUp()
        {
            this.now = new DateTime(2026, 1, 1, 12, 0, 0);
        }

        [Test]
        public void FullRun_GivesPlausibleCalibrationAroundTheCenter()
        {
            var calibrator = new StickCalibrator(null);

            this.CaptureCenters(calibrator, [Center, Center + 10, Center - 10, Center]);
            this.Rotate(calibrator, Center, 1300, StickCalibrator.RequiredRotations);

            Assert.Multiple(() =>
            {
                Assert.That(calibrator.State, Is.EqualTo(StickCalibrationPhase.Done));
                Assert.That(calibrator.Progress, Is.EqualTo(1));
                Assert.That(calibrator.Result, Is.Not.Null);
                Assert.That(calibrator.Result!.IsPlausible, Is.True);
                Assert.That(calibrator.Result.XMid, Is.EqualTo(Center));

                // 12 % tolerance is taken off the measured travel of 1300.
                Assert.That(calibrator.Result.XMin, Is.EqualTo(Center - 1144).Within(1));
                Assert.That(calibrator.Result.XMax, Is.EqualTo(Center + 1144).Within(1));
            });
        }

        [Test]
        public void UnstableCenter_Fails()
        {
            var calibrator = new StickCalibrator(null);

            this.CaptureCenters(calibrator, [Center, Center + 200, Center, Center + 200]);

            Assert.Multiple(() =>
            {
                Assert.That(calibrator.State, Is.EqualTo(StickCalibrationPhase.Failed));
                Assert.That(calibrator.FailureKey, Is.EqualTo("Cal.ErrCenterUnstable"));
            });
        }

        [Test]
        public void TooLittleTravel_Fails()
        {
            // Against a narrow reference a small circle already counts as "at the edge".
            var calibrator = new StickCalibrator(new StickCal(Center - 900, Center, Center + 900, Center - 900, Center, Center + 900));

            this.CaptureCenters(calibrator, [Center, Center, Center, Center], 900);
            this.Rotate(calibrator, Center, 560, StickCalibrator.RequiredRotations);

            Assert.Multiple(() =>
            {
                Assert.That(calibrator.State, Is.EqualTo(StickCalibrationPhase.Failed));
                Assert.That(calibrator.FailureKey, Is.EqualTo("Cal.ErrRange"));
            });
        }

        [Test]
        public void ShortRest_DoesNotCaptureTheCenter()
        {
            var calibrator = new StickCalibrator(null);

            calibrator.Feed(Center + 1200, Center, this.Tick());
            calibrator.Feed(Center, Center, this.Tick());
            calibrator.Feed(Center, Center, this.Tick());

            Assert.Multiple(() =>
            {
                Assert.That(calibrator.State, Is.EqualTo(StickCalibrationPhase.Settling));
                Assert.That(calibrator.CenterCaptures, Is.Zero);
            });
        }

        /// <summary>Push to the edge and rest at each given center long enough to be captured.</summary>
        private void CaptureCenters(StickCalibrator calibrator, int[] centers, int edge = 1200)
        {
            foreach (var x in centers)
            {
                calibrator.Feed(Center + edge, Center, this.Tick());

                for (var i = 0; i < 10; i++)
                    calibrator.Feed(x, Center, this.Tick());
            }
        }

        private void Rotate(StickCalibrator calibrator, int center, int radius, int rotations)
        {
            for (var step = 0; step <= rotations * 16; step++)
            {
                var angle = step * Math.PI / 8;
                calibrator.Feed(center + (int)Math.Round(radius * Math.Cos(angle)), center + (int)Math.Round(radius * Math.Sin(angle)), this.Tick());
            }
        }

        private DateTime Tick()
        {
            this.now = this.now.AddMilliseconds(50);

            return this.now;
        }
    }
}