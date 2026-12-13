using WolverineTool.Services.Hid;
using WolverineTool.Tests.Fakes;

namespace WolverineTool.Tests.Services.Hid
{
    [TestFixture]
    public class HidInfoTests
    {
        [Test]
        public async Task ReadInfo_ReportsTheSerialNumber()
        {
            using var session = new HidControllerSession(FakeRazerController.Bloodborne(), new FakeAppLog(), TimeSpan.Zero, TimeSpan.Zero);

            var info = await session.ReadInfoAsync();

            Assert.That(info.Serial, Is.EqualTo("123456C12345678"));
        }
    }
}
