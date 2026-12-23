using VR.WolverineTool.Helpers;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class FirmwareVersionTests
    {
        [TestCase("2.5.0.0", "2.4.0.0", true)]
        [TestCase("2.4.0.0", "2.4.0.0", false)]
        [TestCase("2.3.0.0", "2.4.0.0", false)]
        [TestCase("2.5.0.0", "0.0.0.0", false)]
        [TestCase("", "2.4.0.0", false)]
        [TestCase("2.5.0.0", "", false)]
        public void IsNewer(string latest, string installed, bool expected)
        {
            Assert.That(FirmwareVersion.IsNewer(latest, installed), Is.EqualTo(expected));
        }
    }
}