using System.Text.Json;

using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;

namespace VR.WolverineTool.Tools.GipProbe
{
    /// <summary>
    /// Writes one slot over GIP (same values, brightness, name), restores it and compares the raw bytes of every slot
    /// with the ones read before. The slot is saved to a file first.
    /// </summary>
    public class WriteTest
    {
        private const int SlotCount = 4;
        private const int RestoreAttempts = 3;
        private const int ColorsOffset = 6;
        private const string LongestName = "ABCDEFGHIJKLMNOPQRSTUV";

        private readonly IRazerTransport transport;
        private readonly ProbeLog log;
        private readonly Func<Task<bool>> waitForFocus;

        public WriteTest(IRazerTransport transport, ProbeLog log, Func<Task<bool>> waitForFocus)
        {
            this.transport = transport;
            this.log = log;
            this.waitForFocus = waitForFocus;
        }

        public async Task RunAsync(int slot, string backupFile)
        {
            if (!await this.waitForFocus())
            {
                this.log.Write("### no focus: nothing written");

                return;
            }

            var before = await Task.Run(this.Snapshot);
            this.log.Write($"### snapshot: {before.Count} values");
            using var session = new ControllerSession(this.transport, this.log, ControllerMode.Xbox, TimeSpan.Zero, TimeSpan.FromMilliseconds(300));
            var health = await session.HealthCheckAsync();
            var original = (await session.ReadSlotAsync(slot)).Settings;

            if (!health.Healthy || original == null || before.Values.Any(v => v.Length == 0))
            {
                this.log.Write("### unreliable reads: nothing written");

                return;
            }

            await File.WriteAllTextAsync(backupFile, JsonSerializer.Serialize(new { Slot = slot, Profile = original, Raw = before }, new JsonSerializerOptions { WriteIndented = true }));
            this.log.Write($"### backup: {backupFile}");
            var colors = Colors(before[$"effect {slot}"]);

            try
            {
                await this.WriteAsync(session, slot, "same values", original, colors);

                var brighter = Clone(original);
                brighter.Lighting.Brightness = 50;
                await this.WriteAsync(session, slot, "brightness 50 %", brighter, colors);

                var renamed = Clone(original);
                renamed.Name = LongestName;
                await this.WriteAsync(session, slot, "22-character name", renamed, colors);
            }
            finally
            {
                for (var attempt = 1; attempt <= RestoreAttempts; attempt++)
                {
                    if (await this.WriteAsync(session, slot, $"restore #{attempt}", original, colors))
                        break;
                }
            }

            await this.waitForFocus();
            var after = await Task.Run(this.Snapshot);

            foreach (var (name, value) in before.Where(p => after.GetValueOrDefault(p.Key) != p.Value))
                this.log.Write($"### DIFFERENT {name}: {value} -> {after.GetValueOrDefault(name)}");

            this.log.Write($"### compared {before.Count} raw values, different: {before.Count(p => after.GetValueOrDefault(p.Key) != p.Value)}");
        }

        private static Profile Clone(Profile profile)
        {
            return JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(profile))!;
        }

        /// <summary>The slot's own custom colors, so that writing the lighting keeps them.</summary>
        private static List<uint> Colors(string effect)
        {
            var data = Convert.FromHexString(effect);

            if (data[2] != 0x0D)
                return [];

            return [.. Enumerable.Range(0, data[5]).Select(i => ColorsOffset + (i * 3)).Select(at => (uint)(data[at] | (data[at + 1] << 8) | (data[at + 2] << 16)))];
        }

        private async Task<bool> WriteAsync(ControllerSession session, int slot, string title, Profile profile, List<uint> colors)
        {
            // Also before a restore: without the focus the controller doesn't answer.
            await this.waitForFocus();
            var differences = await session.WriteSlotAsync(slot, profile, colors);
            this.log.Write($"### {title}: verified={differences.Count == 0} {string.Join("; ", differences)}");

            return differences.Count == 0;
        }

        private Dictionary<string, string> Snapshot()
        {
            var protocol = new RazerProtocol(this.transport, TimeSpan.Zero);
            var values = new Dictionary<string, string>();

            void Add(string name, RazerCommand command, params byte[] arguments)
            {
                // One missing answer spoils the snapshot: don't wait for the rest.
                if (values.ContainsValue(string.Empty))
                    return;

                values[name] = string.Empty;

                if (protocol.Get(command, arguments) is { Ok: true } reply)
                    values[name] = Convert.ToHexString(reply.Data);
            }

            Add("sleep", RazerCommands.TimeToSleep);
            Add("polling", RazerCommands.PollingRate);
            Add("active", RazerCommands.ActiveProfile);
            Add("calibration L", RazerCommands.AnalogCalibration, 1);
            Add("calibration R", RazerCommands.AnalogCalibration, 2);

            for (byte slot = 1; slot <= SlotCount; slot++)
            {
                Add($"name {slot}", RazerCommands.ProfileName, slot, 0, 0, 0, 64);
                Add($"polling {slot}", RazerCommands.ProfilePollingRate, slot);
                Add($"diagonals {slot}", RazerCommands.IgnoreDiagonals, slot);
                Add($"brightness {slot}", RazerCommands.ChromaBrightness, slot, 0);
                Add($"effect {slot}", RazerCommands.ChromaEffect, slot, 0);

                for (byte button = 16; button <= 21; button++)
                    Add($"button {slot}/{button}", RazerCommands.ButtonAssignment, slot, button, 0);

                for (byte motor = 5; motor <= 8; motor++)
                    Add($"motor {slot}/{motor}", RazerCommands.VibrationScaling, slot, motor);

                for (byte side = 1; side <= 2; side++)
                {
                    Add($"deadzone {slot}/{side}", RazerCommands.Deadzone, slot, side);
                    Add($"clutch {slot}/{side}", RazerCommands.ClutchSensitivity, slot, side);
                    Add($"circularity {slot}/{side}", RazerCommands.Circularity, slot, side);
                    Add($"trigger mode {slot}/{side}", RazerCommands.TriggerMode, slot, side);
                    Add($"trigger range {slot}/{side}", RazerCommands.TriggerRange, slot, side);
                    Add($"digital {slot}/{side}", RazerCommands.DigitalTrigger, slot, side);
                }
            }

            return values;
        }
    }
}
