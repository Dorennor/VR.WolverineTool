using WolverineTool.Helpers;
using WolverineTool.Models;
using WolverineTool.Services.Hid;
using WolverineTool.Tests.Fakes;

namespace WolverineTool.Tests.Services.Hid
{
    [TestFixture]
    public class HidPollingTests
    {
        private static HidControllerSession Open(FakeRazerController controller)
        {
            return new HidControllerSession(controller, new FakeAppLog(), TimeSpan.Zero, TimeSpan.Zero);
        }

        [Test]
        public async Task ReadSlot_ReadsTheProfilePollingRate()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            var read = await session.ReadSlotAsync(2);

            Assert.That(read.Settings!.PollingHz, Is.EqualTo(1000));
        }

        [Test]
        public async Task WriteSlot_WritesThePollingRatePerProfile()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.PollingHz = 250;

            var differences = await session.WriteSlotAsync(1, profile, []);

            Assert.Multiple(() =>
            {
                Assert.That(differences, Is.Empty);
                Assert.That(controller.Writes, Has.Some.EqualTo((byte[])[0x00, 0x0E, 1, 4]), "slot 1, code 4 = 250 Hz");
            });
        }

        [Test]
        public async Task WriteSlot_GlobalProfile_FollowsTheGlobalRate()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            await session.WriteGlobalPollingAsync(250);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.PollingHz = PollingRates.Global;

            await session.WriteSlotAsync(1, profile, []);

            Assert.That(controller.Writes, Has.Some.EqualTo((byte[])[0x00, 0x0E, 1, 4]), "slot 1 = the global 250 Hz");
        }

        [Test]
        public async Task OnTheDongle_PollingIsNeitherComparedNorWritten()
        {
            var controller = FakeRazerController.Bloodborne().On(0x00, 0x93, [], 0x02, 0x00, 0x03, 0x00);
            using var session = Open(controller);
            var info = await session.ReadInfoAsync();
            var read = await session.ReadSlotAsync(1);
            var profile = read.Settings!;
            var readPolling = profile.PollingHz;
            profile.PollingHz = 1000;

            await session.WriteSlotAsync(1, profile, []);

            Assert.Multiple(() =>
            {
                Assert.That(info.Connection, Is.EqualTo(WolverineTool.Localization.Loc.T("Conn.Dongle")));
                Assert.That(info.DongleFirmware, Is.EqualTo("2.0.3.0"));
                Assert.That(readPolling, Is.EqualTo(PollingRates.Global), "the dongle's 250 Hz isn't the slot's own setting");
                Assert.That(controller.Writes.Any(w => w[0] == 0x00 && w[1] == 0x0E), Is.False);
            });
        }

        [Test]
        public async Task OnTheCable_NoDongleIsReported()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            var info = await session.ReadInfoAsync();

            Assert.That(info.DockFwRaw, Is.EqualTo(WolverineTool.Models.Device.DeviceInfo.NoDongle));
        }

        [Test]
        public async Task GlobalPolling_ReadsAndWritesVerified()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);

            var before = await session.ReadGlobalPollingAsync();
            var ok = await session.WriteGlobalPollingAsync(250);

            Assert.Multiple(() =>
            {
                Assert.That(before, Is.EqualTo(1000));
                Assert.That(ok, Is.True);
                Assert.That(controller.Writes, Has.Some.EqualTo((byte[])[0x00, 0x05, 4]));
            });
        }

        [Test]
        public void Diff_IgnoresPollingWhenOneSideDoesNotKnowIt()
        {
            var file = new Profile { PollingHz = 250 };
            var xboxRead = new Profile { PollingHz = PollingRates.Global };
            var pcRead = new Profile { PollingHz = 1000 };

            Assert.Multiple(() =>
            {
                Assert.That(file.DiffOnDevice(xboxRead), Is.Empty);
                Assert.That(file.DiffOnDevice(pcRead), Has.Count.EqualTo(1));
            });
        }

        [Test]
        public void NewOlderAndResetProfiles_UseTheGlobalRate()
        {
            var profile = new Profile { PollingHz = 1000 };
            var fresh = new Profile().PollingHz;
            profile.ResetToDefaults();

            Assert.Multiple(() =>
            {
                Assert.That(fresh, Is.EqualTo(PollingRates.Global));
                Assert.That(profile.PollingHz, Is.EqualTo(PollingRates.Global));
            });
        }

        [TestCase(1000, 1000, false)]
        [TestCase(250, 250, false)]
        [TestCase(1, 1000, true)]
        [TestCase(4, 250, true)]
        [TestCase(0, null, false)]
        [TestCase(-1, null, false)]
        [TestCase(7, null, false)]
        public void FromLibrary_TellsHzFromCodes(int raw, int? expected, bool expectedCode)
        {
            var hz = PollingRates.FromLibrary(raw, out var isCode);

            Assert.Multiple(() =>
            {
                Assert.That(hz, Is.EqualTo(expected));
                Assert.That(isCode, Is.EqualTo(expectedCode));
            });
        }

        [Test]
        public void PollingRates_UseRazersCodes()
        {
            Assert.Multiple(() =>
            {
                Assert.That(PollingRates.ToCode(1000), Is.EqualTo(1));
                Assert.That(PollingRates.ToCode(250), Is.EqualTo(4));
                Assert.That(PollingRates.ToHz(4), Is.EqualTo(250));
                Assert.That(PollingRates.ToHz(99), Is.Null);
            });
        }
    }
}
