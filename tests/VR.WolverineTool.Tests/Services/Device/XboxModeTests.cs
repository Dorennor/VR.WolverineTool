using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;
using VR.WolverineTool.Tests.Fakes;

namespace VR.WolverineTool.Tests.Services.Device
{
    [TestFixture]
    public class XboxModeTests
    {
        [Test]
        public async Task HealthCheck_ReportsXboxModeAndTheControllerName()
        {
            using var session = NewSession(NewController());

            var result = await session.HealthCheckAsync();

            Assert.Multiple(() =>
            {
                Assert.That(result.Healthy, Is.True);
                Assert.That(result.Info.Mode, Is.EqualTo(ControllerMode.Xbox));
                Assert.That(result.Info.Name, Is.EqualTo("Razer Wolverine V3 Pro"));
                Assert.That(session.NeedsForeground, Is.True);
            });
        }

        [Test]
        public async Task SetControllerName_WritesBothPartsAndReadsThemBack()
        {
            var controller = NewController();
            using var session = NewSession(controller);

            var error = await session.SetControllerNameAsync("A name longer than 20 ch");

            Assert.Multiple(() =>
            {
                Assert.That(error, Is.Null);
                Assert.That(controller.Writes, Has.Count.EqualTo(2));

                // Class, id, 0, offset (2), total size (2).
                Assert.That(controller.Writes[0][..7], Is.EqualTo(new byte[] { 0x00, 0x34, 0, 0, 0, 0, 80 }));
                Assert.That(controller.Writes[1][..7], Is.EqualTo(new byte[] { 0x00, 0x34, 0, 0, 40, 0, 80 }));
            });
        }

        [TestCase("")]
        [TestCase("ab")]
        public async Task SetControllerName_RefusesUnusableNames(string name)
        {
            var controller = NewController();
            using var session = NewSession(controller);

            Assert.That(await session.SetControllerNameAsync(name), Is.Not.Null);
            Assert.That(controller.Writes, Is.Empty);
        }

        [Test]
        public async Task SetControllerName_InPcMode_WritesNothing()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = new ControllerSession(controller, new FakeAppLog(), ControllerMode.Pc, TimeSpan.Zero, TimeSpan.Zero);

            Assert.That(await session.SetControllerNameAsync("My controller"), Is.Not.Null);
            Assert.That(controller.Writes, Is.Empty);
        }

        [Test]
        public async Task ReadActiveSlot_ReturnsTheSlotOrNull()
        {
            using var session = NewSession(NewController());
            using var silent = NewSession(NewController().Fail(0x05, 0x84, []));

            Assert.That(await session.ReadActiveSlotAsync(), Is.EqualTo(1));
            Assert.That(await silent.ReadActiveSlotAsync(), Is.Null);
        }

        private static ControllerSession NewSession(FakeRazerController controller)
        {
            return new ControllerSession(controller, new FakeAppLog(), ControllerMode.Xbox, TimeSpan.Zero, TimeSpan.Zero);
        }

        private static FakeRazerController NewController()
        {
            var controller = FakeRazerController.Bloodborne();
            controller.MaxData = GipPacket.MaxData;

            return controller;
        }
    }
}
