using System.Globalization;
using System.Text.Json;

using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;

namespace VR.WolverineTool.Tools.GipProbe
{
    /// <summary>The driver answers only the foreground process, so the probe needs a window. Reads (or "write-test SLOT BACKUPFILE"), then closes itself.</summary>
    public class ProbeWindow : Form
    {
        private const int SlotCount = 4;
        private const int FocusWaitSteps = 250;
        private const int FocusStepMs = 100;

        private static readonly RazerCommand[] ExtraCommands = [new(8, 0x00, 0x87), new(2, 0x00, 0x86), new(2, 0x00, 0x91), new(4, 0x00, 0x93)];

        private readonly ProbeLog log = new();
        private readonly string[] arguments;

        public ProbeWindow(string[] arguments)
        {
            this.arguments = arguments;
            this.Text = "GIP probe";
            this.ClientSize = new Size(500, 120);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            this.log.Start();
            this.TopMost = true;
            this.WindowState = FormWindowState.Minimized;
            this.WindowState = FormWindowState.Normal;
            this.Activate();

            try
            {
                if (this.arguments is ["write-test", var slot, var backupFile])
                {
                    using var transport = await Task.Run(() => new GipTransport());
                    await new WriteTest(transport, this.log, this.WaitForFocusAsync).RunAsync(int.Parse(slot, CultureInfo.InvariantCulture), backupFile);
                }
                else
                {
                    await this.ReadEverythingAsync();
                    await this.ReadExtraAsync();
                }
            }
            catch (Exception exception)
            {
                this.log.Write("FAILED " + exception);
            }

            this.log.Write("=== done");
            this.Close();
        }

        /// <summary>The driver answers only while this window is in front; asks for a click when it isn't.</summary>
        private async Task<bool> WaitForFocusAsync()
        {
            for (var i = 0; i < FocusWaitSteps; i++)
            {
                if (ActiveForm == this)
                {
                    this.Text = "GIP probe";

                    return true;
                }

                this.Text = "GIP probe: CLICK THIS WINDOW";
                await Task.Delay(FocusStepMs);
            }

            return false;
        }

        private async Task ReadEverythingAsync()
        {
            using var session = new ControllerSession(await Task.Run(() => new GipTransport()), this.log, ControllerMode.Xbox, TimeSpan.Zero, TimeSpan.FromMilliseconds(300));
            var health = await session.HealthCheckAsync();
            this.log.Write($"### health ok={health.Healthy} {health.Reason} {health.Info}");

            for (var slot = 1; slot <= SlotCount; slot++)
            {
                var read = await session.ReadSlotAsync(slot);
                this.log.Write($"### slot {slot} '{read.Name}' problems=[{string.Join("; ", read.Problems)}] {JsonSerializer.Serialize(read.Settings)}");
            }

            this.log.Write($"### calibration {await session.ReadCalibrationAsync()}");
            this.log.Write($"### adc {await session.ReadAdcAsync()}");
        }

        /// <summary>Commands the app itself does not use.</summary>
        private async Task ReadExtraAsync()
        {
            using var transport = await Task.Run(() => new GipTransport());
            var protocol = new RazerProtocol(transport, TimeSpan.Zero);

            foreach (var command in ExtraCommands)
            {
                var reply = protocol.Get(command);
                this.log.Write($"### {command}: {reply?.StatusText ?? "no answer"} {Convert.ToHexString(reply?.Data ?? [])}");
            }
        }
    }
}
