using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Device;

namespace VR.WolverineTool.Tests.Helpers
{
    /// <summary>Bytes seen on the controller in Xbox mode, 2026-12-23.</summary>
    [TestFixture]
    public class GipPacketTests
    {
        private const ulong DeviceId = 0x0102030405060708;

        [Test]
        public void FromReport_BuildsTheMessageTheControllerExpects()
        {
            var message = GipPacket.FromReport(DeviceId, RazerPacket.Build(0x1F, RazerCommands.DockExtendedFirmware, []));

            var expected = "0807060504030201" + "0F000000" + "3C000000" + "00000000" + "001F000000040093" + new string('0', 100) + "9700";
            Assert.That(Convert.ToHexString(message!), Is.EqualTo(expected));
        }

        [Test]
        public void FromReport_DataThatDoesNotFit_IsRefused()
        {
            var arguments = new byte[GipPacket.MaxData + 1];
            arguments[^1] = 1;

            Assert.That(GipPacket.FromReport(DeviceId, RazerPacket.Build(1, RazerCommands.SetProfileName, arguments)), Is.Null);
        }

        [Test]
        public void ToReport_ReplyIsUnderstoodByTheProtocol()
        {
            var packet = Convert.FromHexString("0201000000020081" + "0204" + new string('0', 96) + "8500");
            var report = RazerPacket.NewReadBuffer();

            Assert.That(GipPacket.ToReport(packet, report), Is.True);
            var response = RazerPacket.Match(report, 1, RazerCommands.Firmware);
            Assert.That(response?.Data, Is.EqualTo(new byte[] { 2, 4 }));
        }

        [Test]
        public void ToReport_DamagedReply_IsIgnored()
        {
            var packet = Convert.FromHexString("0201000000020081" + "0205" + new string('0', 96) + "8500");

            Assert.That(GipPacket.ToReport(packet, RazerPacket.NewReadBuffer()), Is.False);
        }
    }
}
