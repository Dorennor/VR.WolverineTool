using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Device;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class RazerPacketTests
    {
        [Test]
        public void Build_LaysOutReportLikeSynapse()
        {
            var report = RazerPacket.Build(7, RazerCommands.ButtonAssignment, [1, 16, 0]);

            Assert.Multiple(() =>
            {
                Assert.That(report, Has.Length.EqualTo(91));
                Assert.That(report[0], Is.EqualTo(4), "report id");
                Assert.That(report[1], Is.Zero, "status");
                Assert.That(report[2], Is.EqualTo(7), "transaction id");
                Assert.That(report[6..9], Is.EqualTo(new byte[] { 80, 0x02, 0x8C }), "size, class, id");
                Assert.That(report[9..12], Is.EqualTo(new byte[] { 1, 16, 0 }), "arguments");
                Assert.That(report[89], Is.EqualTo((byte)(80 ^ 0x02 ^ 0x8C ^ 1 ^ 16)), "checksum");
            });
        }

        [Test]
        public void Build_RejectsTooManyArguments()
        {
            Assert.Throws<ArgumentException>(() => RazerPacket.Build(1, RazerCommands.Firmware, new byte[81]));
        }

        [Test]
        public void Protocol_RefusesCommandsOutsideTheWhitelist()
        {
            var protocol = new VR.WolverineTool.Services.Device.RazerProtocol(new VR.WolverineTool.Tests.Fakes.FakeRazerController(), TimeSpan.Zero);

            Assert.Multiple(() =>
            {
                Assert.Throws<InvalidOperationException>(() => protocol.Set(new RazerCommand(2, 0x00, 0x04), 3, 0), "device mode");
                Assert.Throws<InvalidOperationException>(() => protocol.Set(RazerCommands.Deadzone, 1, 1), "a get command");
                Assert.Throws<InvalidOperationException>(() => protocol.Get(RazerCommands.SetDeadzone, 1, 1), "a set command");
            });
        }

        [Test]
        public void Match_ReturnsDataOfTheMatchingReply()
        {
            var reply = RazerPacket.Build(3, RazerCommands.Firmware, [0x02, 0x04]);
            reply[1] = RazerResponse.Success;

            var response = RazerPacket.Match(reply, 3, RazerCommands.Firmware);

            Assert.That(response, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(response!.Ok, Is.True);
                Assert.That(response.Data, Is.EqualTo(new byte[] { 0x02, 0x04 }));
            });
        }

        [TestCase(0, Description = "not processed yet")]
        [TestCase(RazerResponse.Busy)]
        public void Match_KeepsPollingWhileNotAnswered(byte status)
        {
            var reply = RazerPacket.Build(3, RazerCommands.Firmware, []);
            reply[1] = status;

            Assert.That(RazerPacket.Match(reply, 3, RazerCommands.Firmware), Is.Null);
        }

        [Test]
        public void Match_IgnoresRepliesToOtherRequests()
        {
            var reply = RazerPacket.Build(3, RazerCommands.Firmware, []);
            reply[1] = RazerResponse.Success;

            Assert.Multiple(() =>
            {
                Assert.That(RazerPacket.Match(reply, 4, RazerCommands.Firmware), Is.Null, "other transaction");
                Assert.That(RazerPacket.Match(reply, 3, RazerCommands.Serial), Is.Null, "other command");
            });
        }

        [Test]
        public void Match_ReportsFailures()
        {
            var reply = RazerPacket.Build(3, RazerCommands.ButtonAssignment, [1, 32, 0]);
            reply[1] = RazerResponse.Failure;

            var response = RazerPacket.Match(reply, 3, RazerCommands.ButtonAssignment);

            Assert.Multiple(() =>
            {
                Assert.That(response!.Ok, Is.False);
                Assert.That(response.StatusText, Is.EqualTo("fail"));
            });
        }
    }
}