using VR.WolverineTool.Models.Calibration;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;
using VR.WolverineTool.Tests.Fakes;

namespace VR.WolverineTool.Tests.Services.Device
{
    [TestFixture]
    public class CalibrationTests
    {
        private static ControllerSession Open(FakeRazerController controller)
        {
            return new ControllerSession(controller, new FakeAppLog(), ControllerMode.Pc, TimeSpan.Zero, TimeSpan.Zero);
        }

        [Test]
        public async Task ReadCalibration_MatchesWhatXboxModeReports()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            var set = await session.ReadCalibrationAsync();

            Assert.Multiple(() =>
            {
                // The factory backup saved in Xbox mode for the same controller.
                Assert.That(set.LeftStick, Is.EqualTo(new StickCal(825, 2205, 3441, 765, 2027, 3227)));
                Assert.That(set.RightStick, Is.EqualTo(new StickCal(815, 2011, 3252, 896, 2045, 3385)));
                Assert.That(set.LeftTrigger, Is.EqualTo(new TriggerCal(164, 1486)));
                Assert.That(set.RightTrigger, Is.EqualTo(new TriggerCal(164, 1557)));
            });
        }

        [Test]
        public async Task ReadAdc_DecodesBigEndianCounts()
        {
            using var session = Open(FakeRazerController.Bloodborne());

            var adc = await session.ReadAdcAsync();

            Assert.That(adc, Is.EqualTo(new AdcSample(2238, 1964, 2025, 2060, 1559, 1626)));
        }

        [Test]
        public async Task WriteStickCalibration_UsesSynapsesLayoutAndVerifies()
        {
            var controller = FakeRazerController.Bloodborne();
            using var session = Open(controller);
            var cal = new StickCal(800, 2000, 3300, 900, 2050, 3400);

            var ok = await session.WriteStickCalibrationAsync(2, cal);
            var write = controller.Writes.Single(w => w[0] == 0x0C && w[1] == 0x19);

            Assert.Multiple(() =>
            {
                Assert.That(ok, Is.True);
                Assert.That(write, Has.Length.EqualTo(2 + 51));
                Assert.That(write[2], Is.EqualTo(2), "right stick id");
                Assert.That(write[3..15].All(b => b == 0), Is.True, "left stick fields stay zero");
                Assert.That(write[15..27], Is.EqualTo(Convert.FromHexString("07D003200CE4080203840D48")), "mid, min, max per axis");
            });
        }

        [Test]
        public void XInput_FlipsYAndMapsButtons()
        {
            var pad = new XInputGamepad { Buttons = 0x1000 | 0x0001, ThumbLY = 32767, RightTrigger = 255 };

            var input = XInputReader.ToInput(pad);

            Assert.Multiple(() =>
            {
                Assert.That(input.Buttons, Is.EqualTo(PadButtons.A | PadButtons.DPadUp));
                Assert.That(input.LY, Is.EqualTo(-1), "up = negative, like Razer's Xbox-mode reading");
                Assert.That(input.RT, Is.EqualTo(1));
            });
        }
    }
}