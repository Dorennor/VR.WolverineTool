using WolverineTool.Helpers;
using WolverineTool.Models.Calibration;

namespace WolverineTool.Tests.Models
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

        [Test]
        public void NativeCalibration_StickRoundTrip()
        {
            var cal = new StickCal(812, 2047, 3301, 790, 2100, 3299);

            Assert.That(NativeCalibration.ToStickCal(NativeCalibration.ToNative(cal)), Is.EqualTo(cal));
        }

        [Test]
        public void NativeCalibration_TriggerRoundTrip()
        {
            var cal = new TriggerCal(398, 3541);

            Assert.That(NativeCalibration.ToTriggerCal(NativeCalibration.ToNative(cal)), Is.EqualTo(cal));
        }
    }
}