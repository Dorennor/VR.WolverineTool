using VR.WolverineTool.Services.Calibration;

namespace VR.WolverineTool.Tests.Services.Calibration
{
    [TestFixture]
    public class SensorStabilizerTests
    {
        [Test]
        public void RestingNoise_IsShownAsOneSteadyValue()
        {
            var stabilizer = new SensorStabilizer();
            int[] resting = [2241, 2238, 2244, 2240, 2236, 2245, 2241];

            var shown = resting.Select(stabilizer.Update).Distinct().ToList();

            Assert.That(shown, Is.EqualTo((int[])[2241]));
        }

        [Test]
        public void RealMovement_ShowsAtOnce()
        {
            var stabilizer = new SensorStabilizer();
            stabilizer.Update(2241);

            Assert.Multiple(() =>
            {
                Assert.That(stabilizer.Update(2300), Is.EqualTo(2300));
                Assert.That(stabilizer.Update(4000), Is.EqualTo(4000));
                Assert.That(stabilizer.Update(3995), Is.EqualTo(4000), "noise around the new value");
            });
        }
    }
}