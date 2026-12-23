using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;
using VR.WolverineTool.Tests.Fakes;

namespace VR.WolverineTool.Tests.Services.Device
{
    /// <summary>
    /// Xbox mode's packets carry 50 data bytes, and the firmware ignores the name offset: one packet per name, never two
    /// (a second one could overwrite the start).
    /// </summary>
    [TestFixture]
    public class ShortPacketNameTests
    {
        private const string LongestName = "ABCDEFGHIJKLMNOPQRSTUV";

        [Test]
        public async Task LongestName_IsWrittenInOnePacketAndReadBack()
        {
            var controller = NewController();
            using var session = NewSession(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.Name = LongestName;

            Assert.That(await session.WriteSlotAsync(1, profile, []), Is.Empty);
            Assert.That((await session.ReadSlotAsync(1)).Name, Is.EqualTo(LongestName));
            Assert.That(NameWrites(controller), Has.Count.EqualTo(1));
        }

        [Test]
        public async Task LongerName_IsRefusedAndNotWritten()
        {
            var controller = NewController();
            using var session = NewSession(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.Name = LongestName + "W";

            Assert.That(await session.WriteSlotAsync(1, profile, []), Is.Not.Empty);
            Assert.That(NameWrites(controller), Is.Empty);
        }

        private static List<byte[]> NameWrites(FakeRazerController controller)
        {
            return [.. controller.Writes.Where(w => w[0] == 0x05 && w[1] == 0x08)];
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
