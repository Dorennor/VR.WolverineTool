using WolverineTool.Models.Device;
using WolverineTool.Models.Enums;
using WolverineTool.Services;

namespace WolverineTool.Tests.Services
{
    [TestFixture]
    public class DevicePresenceServiceTests
    {
        private const string XboxId = @"USB\VID_1532&PID_0A3F\0000123456789ABC";
        private const string PcId = @"USB\VID_1532&PID_0A4C\123456C12345678";
        private const string PcInterface = @"\\?\HID#VID_1532&PID_0A4C&MI_01&Col04#8&1f0c2e1&0&0003#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        private const string Mouse = @"USB\VID_046D&PID_C52B\5&2B0BE6E7&0&2";

        [Test]
        public void Check_ReachesWindows()
        {
            // Null = a native call failed (0.8.0 shipped with wrong entry point names and nobody noticed).
            Assert.That(new DevicePresenceService().Check(), Is.Not.Null);
        }

        [Test]
        public void NothingPluggedIn()
        {
            var result = DevicePresenceService.Interpret([Mouse], _ => true, []);

            Assert.That(result.State, Is.EqualTo(Presence.Absent));
        }

        [TestCase(true, Presence.On)]
        [TestCase(false, Presence.Off)]
        public void XboxMode_OnWhenTheControllerChildExists(bool hasChild, Presence expected)
        {
            var result = DevicePresenceService.Interpret([Mouse, XboxId], _ => hasChild, []);

            Assert.Multiple(() =>
            {
                Assert.That(result.State, Is.EqualTo(expected));
                Assert.That(result.Mode, Is.EqualTo(ControllerMode.Xbox));
                Assert.That(result.Ids, Is.EqualTo((string[])[XboxId]));
            });
        }

        [Test]
        public void PcMode_OnWithTheConfigInterface()
        {
            var result = DevicePresenceService.Interpret([PcId], _ => false, [PcInterface]);

            Assert.Multiple(() =>
            {
                Assert.That(result.State, Is.EqualTo(Presence.On));
                Assert.That(result.Mode, Is.EqualTo(ControllerMode.Pc));
                Assert.That(result.ConfigPath, Is.EqualTo(PcInterface));
            });
        }

        [Test]
        public void PcMode_OffWithoutTheConfigInterface()
        {
            var result = DevicePresenceService.Interpret([PcId], _ => true, []);

            Assert.Multiple(() =>
            {
                Assert.That(result.State, Is.EqualTo(Presence.Off));
                Assert.That(result.Mode, Is.EqualTo(ControllerMode.Pc));
            });
        }

        [Test]
        public void IdsAreMatchedIgnoringCase()
        {
            var result = DevicePresenceService.Interpret([PcId.ToLowerInvariant()], _ => false, [PcInterface]);

            Assert.That(result.Mode, Is.EqualTo(ControllerMode.Pc));
        }
    }
}
