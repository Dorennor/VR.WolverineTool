using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Calibration;

namespace VR.WolverineTool.Tests.Services.Calibration
{
    [TestFixture]
    public class TriggerCalibratorTests
    {
        private DateTime now;

        [SetUp]
        public void SetUp()
        {
            this.now = new DateTime(2026, 1, 1, 12, 0, 0);
        }

        [Test]
        public void FullRun_IndentsBothEndsInwards()
        {
            var calibrator = new TriggerCalibrator();

            this.Hold(calibrator, 200, 700);
            this.Hold(calibrator, 3600, 2500);
            this.Hold(calibrator, 200, 700);

            Assert.Multiple(() =>
            {
                Assert.That(calibrator.State, Is.EqualTo(TriggerCalibrationPhase.Done));
                Assert.That(calibrator.Result, Is.Not.Null);

                // Pressed end moves 5 % of the travel outwards, released end 2 % inwards.
                Assert.That(calibrator.Result!.Min, Is.EqualTo(3702));
                Assert.That(calibrator.Result.Max, Is.EqualTo(159));
            });
        }

        [Test]
        public void ReversedTrigger_WorksTheOtherWayRound()
        {
            var calibrator = new TriggerCalibrator();

            this.Hold(calibrator, 3600, 700);
            this.Hold(calibrator, 400, 2500);
            this.Hold(calibrator, 3600, 700);

            Assert.Multiple(() =>
            {
                Assert.That(calibrator.State, Is.EqualTo(TriggerCalibrationPhase.Done));
                Assert.That(calibrator.Result!.Min, Is.EqualTo(298));
                Assert.That(calibrator.Result.Max, Is.EqualTo(3641));
            });
        }

        [Test]
        public void LetGoDuringHold_StartsThePressAgain()
        {
            var calibrator = new TriggerCalibrator();

            this.Hold(calibrator, 200, 700);
            this.Hold(calibrator, 3600, 1000);
            this.Hold(calibrator, 300, 100);

            Assert.That(calibrator.State, Is.EqualTo(TriggerCalibrationPhase.Press));
        }

        [Test]
        public void Progress_GrowsThroughThePhases()
        {
            var calibrator = new TriggerCalibrator();
            var atRest = calibrator.Progress;

            this.Hold(calibrator, 200, 700);
            var atPress = calibrator.Progress;

            this.Hold(calibrator, 3600, 1200);

            Assert.That(calibrator.Progress, Is.GreaterThan(atPress));
            Assert.That(atPress, Is.GreaterThan(atRest));
        }

        private void Hold(TriggerCalibrator calibrator, int value, int milliseconds)
        {
            for (var elapsed = 0; elapsed <= milliseconds; elapsed += 50)
            {
                this.now = this.now.AddMilliseconds(50);
                calibrator.Feed(value, this.now);
            }
        }
    }
}