using VR.WolverineTool.Models.Calibration;

namespace VR.WolverineTool.Tests.Models
{
    [TestFixture]
    public class CalibrationRecordTests
    {
        [Test]
        public void StickCal_IsPlausible_RequiresOrderedValuesInRange()
        {
            Assert.Multiple(() =>
            {
                Assert.That(new StickCal(800, 2048, 3300, 800, 2048, 3300).IsPlausible, Is.True);
                Assert.That(new StickCal(0, 2048, 3300, 800, 2048, 3300).IsPlausible, Is.False);
                Assert.That(new StickCal(2100, 2048, 3300, 800, 2048, 3300).IsPlausible, Is.False);
            });
        }

        [Test]
        public void TriggerCal_IsPlausible_RequiresEnoughTravel()
        {
            Assert.Multiple(() =>
            {
                Assert.That(new TriggerCal(400, 3500).IsPlausible, Is.True);
                Assert.That(new TriggerCal(3500, 400).IsPlausible, Is.True);
                Assert.That(new TriggerCal(2000, 2200).IsPlausible, Is.False);
            });
        }
    }
}