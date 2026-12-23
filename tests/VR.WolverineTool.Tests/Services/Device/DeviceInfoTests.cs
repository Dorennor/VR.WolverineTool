using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;
using VR.WolverineTool.Tests.Fakes;

namespace VR.WolverineTool.Tests.Services.Device
{
    [TestFixture]
    public class DeviceInfoTests
    {
        [Test]
        public async Task ReadInfo_ReportsTheSerialNumber()
        {
            using var session = new ControllerSession(FakeRazerController.Bloodborne(), new FakeAppLog(), ControllerMode.Pc, TimeSpan.Zero, TimeSpan.Zero);

            var info = await session.ReadInfoAsync();

            Assert.That(info.Serial, Is.EqualTo("123456C12345678"));
        }
    }
}