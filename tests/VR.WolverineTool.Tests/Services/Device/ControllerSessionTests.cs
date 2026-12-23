using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;
using VR.WolverineTool.Tests.Fakes;

namespace VR.WolverineTool.Tests.Services.Device
{
    [TestFixture]
    public class ControllerSessionTests
    {
        private static ControllerSession Open(FakeRazerController controller)
        {
            return new ControllerSession(controller, new FakeAppLog(), ControllerMode.Pc, TimeSpan.Zero, TimeSpan.Zero);
        }

        [Test]
        public async Task ReadInfo_DecodesFirmwareBatteryAndActiveSlot()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            var info = await session.ReadInfoAsync();

            Assert.Multiple(() =>
            {
                Assert.That(info.Id, Is.EqualTo("123456C12345678"));
                Assert.That(info.Firmware, Is.EqualTo("2.4.0.0"));
                Assert.That(info.Battery, Is.EqualTo(100));
                Assert.That(info.ActiveSlot, Is.EqualTo(1));
                Assert.That(info.Mode, Is.EqualTo(ControllerMode.Pc));
            });
        }

        [Test]
        public async Task HealthCheck_PassesOnTheRealReplies()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            var result = await session.HealthCheckAsync();

            Assert.That(result.Healthy, Is.True, result.Reason);
        }

        [Test]
        public async Task HealthCheck_FailsWithoutProfileList()
        {
            var controller = FakeRazerController.Bloodborne().Fail(0x05, 0x81, []);
            using var session = Open(controller);

            var result = await session.HealthCheckAsync();

            Assert.That(result.Healthy, Is.False);
        }

        [Test]
        public async Task ReadSlot_DecodesEverySetting()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            var read = await session.ReadSlotAsync(1);

            Assert.That(read.Problems, Is.Empty);
            var profile = read.Settings!;

            Assert.Multiple(() =>
            {
                Assert.That(profile.Name, Is.EqualTo("Bloodborne"));
                Assert.That(profile.GetMapping("M1"), Is.EqualTo("X"));
                Assert.That(profile.GetMapping("M6"), Is.EqualTo("A"));
                Assert.That(profile.DeadzoneLeft, Is.EqualTo(7));
                Assert.That(profile.DeadzoneRight, Is.EqualTo(7));
                Assert.That(profile.PreventDoubleDeadzone, Is.True);
                Assert.That(profile.ClutchLeft, Is.EqualTo(5));
                Assert.That(profile.Circularity, Is.EqualTo("standard"));
                Assert.That(profile.LeftTrigger.Mode, Is.EqualTo("analog"));
                Assert.That(profile.LeftTrigger.RangeTo, Is.EqualTo(100));
                Assert.That(profile.RightTrigger.ActuationPoint, Is.EqualTo(10));
                Assert.That(profile.VibrationLevel, Is.EqualTo(4), "67 %");
                Assert.That(profile.IgnoreDiagonals, Is.True);
                Assert.That(profile.SleepMinutes, Is.EqualTo(15), "900 s");
                Assert.That(profile.Lighting.Effect, Is.EqualTo("static"));
                Assert.That(profile.Lighting.Brightness, Is.EqualTo(25), "63 / 255");
            });
        }

        [Test]
        public async Task ReadSlot_ReportsAFailingButton()
        {
            var controller = FakeRazerController.Bloodborne().Fail(0x02, 0x8C, [2, 18]);
            using var session = Open(controller);

            var read = await session.ReadSlotAsync(2);

            Assert.Multiple(() =>
            {
                Assert.That(read.Settings, Is.Null);
                Assert.That(read.Problems, Has.Some.Contains("02/8C"));
            });
        }

        [Test]
        public async Task ReadSlot_WaitsWhileTheControllerIsBusy()
        {
            var controller = FakeRazerController.Bloodborne();
            controller.BusyReplies = 3;
            using var session = Open(controller);

            var read = await session.ReadSlotAsync(1);

            Assert.That(read.Problems, Is.Empty);
        }

        [Test]
        public async Task Reads_SendOnlyGetCommands()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);

            await session.HealthCheckAsync();
            await session.ReadSlotAsync(1);

            Assert.Multiple(() =>
            {
                Assert.That(controller.Requests, Is.Not.Empty);
                Assert.That(controller.Writes, Is.Empty);
            });
        }

        [Test]
        public async Task WriteSlot_StoresEverySettingAndVerifies()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.Mapping.First(m => m.Button == "M1").Key = new KeyStroke(0, 0x09);
            profile.Mapping.First(m => m.Button == "M2").Target = Catalog.NoMapping;
            profile.Mapping.First(m => m.Button == "M3").Target = "VOLUMEPLUS";
            profile.VibrationLevel = 0;
            profile.DeadzoneLeft = 12;
            profile.LeftTrigger.Mode = "digital";
            profile.Lighting.Effect = "spectrum";
            profile.Lighting.Speed = 2;

            var differences = await session.WriteSlotAsync(1, profile, []);

            Assert.That(differences, Is.Empty);
            var back = (await session.ReadSlotAsync(1)).Settings!;

            Assert.Multiple(() =>
            {
                Assert.That(back.GetMapping("M1"), Is.EqualTo(profile.GetMapping("M1")));
                Assert.That(back.GetMapping("M2"), Is.EqualTo(Catalog.NoMapping));
                Assert.That(back.GetMapping("M3"), Is.EqualTo("VOLUMEPLUS"));
                Assert.That(back.VibrationLevel, Is.Zero);
                Assert.That(back.DeadzoneLeft, Is.EqualTo(12));
                Assert.That(back.LeftTrigger.Mode, Is.EqualTo("digital"));
                Assert.That(back.Lighting.Effect, Is.EqualTo("spectrum"));
                Assert.That(back.Lighting.Speed, Is.EqualTo(2));
            });
        }

        [Test]
        public async Task WriteSlot_UsesTheVerifiedByteLayouts()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.Mapping.First(m => m.Button == "M2").Key = new KeyStroke(0x06, 0x1E);
            profile.Lighting.StaticMode = 0;
            profile.Lighting.StaticIndex = 4;

            await session.WriteSlotAsync(1, profile, [0x0000FFu]);

            Assert.Multiple(() =>
            {
                Assert.That(controller.Writes.Any(w => w.AsSpan().StartsWith(new byte[] { 0x02, 0x0C, 1, 17, 0, 0x02, 2, 0x06, 0x1E })), Is.True, "M2 = Shift+Alt+1");
                Assert.That(controller.Writes, Has.Some.EqualTo(new byte[] { 0x0C, 0x05, 1, 1, 0, 7, 0, 0, 0, 0, 1 }), "deadzone 7, big-endian");
                Assert.That(controller.Writes, Has.Some.EqualTo(new byte[] { 0x0C, 0x06, 1, 8, 67 }), "vibration level 4");
                Assert.That(controller.Writes, Has.Some.EqualTo(new byte[] { 0x0C, 0x02, 1, 1, 50 }), "clutch 5 x 10");
                Assert.That(controller.Writes.Any(w => w.AsSpan().StartsWith(new byte[] { 0x0F, 0x02, 1, 0, 0x0D, 4, 1, 1, 0xFF, 0, 0 })), Is.True, "static red preset + one custom color (RGB)");
                Assert.That(controller.Writes, Has.Some.EqualTo(new byte[] { 0x07, 0x03, 0x84, 0x03 }), "sleep 900 s");
                Assert.That(controller.Writes, Has.Some.EqualTo(new byte[] { 0x0F, 0x04, 1, 0, 63 }), "brightness 25 % like Razer's apps");
            });
        }

        [Test]
        public async Task WriteSlot_WritesTheNameAsUtf16()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.Name = "Sekiro";

            var differences = await session.WriteSlotAsync(1, profile, []);
            var write = controller.Writes.Single(w => w[0] == 0x05 && w[1] == 0x08);

            Assert.Multiple(() =>
            {
                Assert.That(differences, Is.Empty);
                Assert.That(write[2..7], Is.EqualTo((byte[])[1, 0, 0, 0, 64]), "slot 1, offset 0, 64 bytes");
                Assert.That(write[7..19], Is.EqualTo(System.Text.Encoding.Unicode.GetBytes("Sekiro")));
                Assert.That(write[19..].All(b => b == 0), Is.True, "rest zeroed, no old letters left");
            });
        }

        [Test]
        public async Task WriteSlot_SameName_IsNotRewritten()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;

            await session.WriteSlotAsync(1, profile, []);

            Assert.That(controller.Writes.Any(w => w[0] == 0x05 && w[1] == 0x08), Is.False);
        }

        [Test]
        public async Task WriteSlot_NeverWritesAnUnknownEffect()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            var profile = (await session.ReadSlotAsync(1)).Settings!;
            profile.Lighting.Effect = Lighting.Unknown;

            await session.WriteSlotAsync(1, profile, []);

            Assert.That(controller.Writes.Any(w => w[0] == 0x0F && w[1] == 0x02), Is.False);
        }

        [Test]
        public async Task SetActiveSlot_IsVerified()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            Assert.That(await session.SetActiveSlotAsync(3), Is.True);
            Assert.That((await session.ReadInfoAsync()).ActiveSlot, Is.EqualTo(3));
        }

        [Test]
        public void Dispose_ClosesTheDevice()
        {
            var controller = FakeRazerController.Bloodborne();
            var session = Open(controller);

            session.Dispose();

            Assert.That(controller.Disposed, Is.True);
        }
    }
}