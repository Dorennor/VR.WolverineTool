using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;
using VR.WolverineTool.Tests.Fakes;

namespace VR.WolverineTool.Tests.Services.Device
{
    /// <summary>Xbox mode: switching to another window in the middle of a read or write pauses it.</summary>
    [TestFixture]
    public class FocusPauseTests
    {
        private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(400);
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

        [Test]
        public async Task Read_WaitsInTheBackgroundAndThenFinishes()
        {
            var gate = new FakeGate();
            var controller = NewController(gate, hideAfter: 10);
            using var session = NewSession(controller, gate);

            var reading = session.ReadSlotAsync(1);
            await Task.Delay(Pause);
            var finishedInBackground = reading.IsCompleted;
            var sentWhenPaused = controller.Requests.Count;
            await Task.Delay(Pause);
            var sentLater = controller.Requests.Count;
            gate.IsOpen = true;
            var read = await reading.WaitAsync(Limit);

            Assert.Multiple(() =>
            {
                Assert.That(finishedInBackground, Is.False);
                Assert.That(sentLater, Is.EqualTo(sentWhenPaused), "nothing is sent in the background");
                Assert.That(read.Problems, Is.Empty);
                Assert.That(read.Name, Is.EqualTo("Bloodborne"));
            });
        }

        [Test]
        public async Task Write_GoesOnWhereItStopped()
        {
            var gate = new FakeGate();
            var controller = NewController(gate, hideAfter: int.MaxValue);
            using var session = NewSession(controller, gate);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.Name = "Bloodborne";
            controller.HideAfter = controller.Requests.Count + 8;

            var writing = session.WriteSlotAsync(1, profile, []);
            await Task.Delay(Pause);
            var finishedInBackground = writing.IsCompleted;
            gate.IsOpen = true;
            var problems = await writing.WaitAsync(Limit);

            Assert.That(finishedInBackground, Is.False);
            Assert.That(problems, Is.Empty);
        }

        [Test]
        public async Task Dispose_InTheBackground_DoesNotHang()
        {
            var gate = new FakeGate { IsOpen = false };
            var session = NewSession(NewController(gate, hideAfter: int.MaxValue), gate);
            var reading = session.ReadActiveSlotAsync();
            await Task.Delay(Pause);

            await Task.Run(session.Dispose).WaitAsync(Limit);

            Assert.That(await reading.WaitAsync(Limit), Is.Null);
        }

        [Test]
        public async Task SilentDongleQuery_MeansDongle_AndIsAskedOnce()
        {
            var controller = NewController(new FakeGate(), hideAfter: int.MaxValue);
            controller.SilentCommand = (0x00, 0x93);
            using var session = NewSession(controller, new FakeGate());

            var info = await session.ReadInfoAsync();
            var asked = CountDongleQueries(controller);
            await session.ReadInfoAsync();

            Assert.Multiple(() =>
            {
                Assert.That(info.Path, Is.EqualTo(ConnectionPath.Dongle));
                Assert.That(info.DongleFirmware, Is.Null);
                Assert.That(CountDongleQueries(controller), Is.EqualTo(asked));
            });
        }

        [Test]
        public async Task RefusedDongleQuery_MeansCable()
        {
            using var session = NewSession(NewController(new FakeGate(), hideAfter: int.MaxValue), new FakeGate());

            Assert.That((await session.ReadInfoAsync()).Path, Is.EqualTo(ConnectionPath.Cable));
        }

        private static int CountDongleQueries(FakeRazerController controller)
        {
            return controller.Requests.Count(r => r[7] == 0x00 && r[8] == 0x93);
        }

        private static ControllerSession NewSession(FakeRazerController controller, FakeGate gate)
        {
            return new ControllerSession(controller, new FakeAppLog(), ControllerMode.Xbox, TimeSpan.Zero, TimeSpan.Zero, gate);
        }

        private static FakeRazerController NewController(FakeGate gate, int hideAfter)
        {
            var controller = FakeRazerController.Bloodborne();
            controller.MaxData = GipPacket.MaxData;
            controller.Gate = gate;
            controller.HideAfter = hideAfter;

            return controller;
        }
    }
}
