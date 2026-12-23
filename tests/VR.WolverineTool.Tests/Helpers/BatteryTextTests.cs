using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class BatteryTextTests
    {
        [TestCase(84, 85)]
        [TestCase(88, 90)]
        [TestCase(90, 90)]
        [TestCase(82, 80)]
        [TestCase(99, 100)]
        [TestCase(1, 0)]
        public void Rounded_ToFivePercent(int raw, int shown)
        {
            Assert.That(BatteryText.Rounded(raw), Is.EqualTo(shown));
        }

        [Test]
        public void Format_ShowsRoundedValueAndChargingState()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BatteryText.Format(84, BatteryText.NotCharging, onCable: false), Is.EqualTo("≈85%"));
                Assert.That(BatteryText.Format(84, BatteryText.Charging, onCable: true), Is.EqualTo(Loc.F("Bat.Charging", "≈85%")));
                Assert.That(BatteryText.Format(99, BatteryText.NotCharging, onCable: true), Is.EqualTo(Loc.T("Bat.Full")));
                Assert.That(BatteryText.Format(84, BatteryText.Unknown, onCable: true), Is.EqualTo("≈85%"));
                Assert.That(BatteryText.Format(-1, BatteryText.Charging, onCable: true), Is.EqualTo("?"));
            });
        }
    }
}