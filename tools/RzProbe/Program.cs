using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Services;
using VR.WolverineTool.Services.Device;

namespace VR.WolverineTool.Tools.RzProbe
{
    /// <summary>
    /// Reads the controller in PC mode and prints the raw replies (docs/pc-mode-protocol.md). Read-only: the shared
    /// RazerProtocol refuses every command that isn't a get.
    /// Usage: RzProbe                 firmware, profiles and every M1–M6 binding
    ///        RzProbe list FILE       the commands in FILE ("name | size | class | id | args", hex)
    /// </summary>
    public static class Program
    {
        public static int Main(string[] arguments)
        {
            var presence = new DevicePresenceService().Check();

            if (presence?.ConfigPath is not { } path)
            {
                Console.WriteLine("No controller in PC mode found (USB VID_1532&PID_0A4C, HID collection 4).");

                return 1;
            }

            Console.WriteLine(path);
            using var transport = new HidFeatureTransport(path);
            var protocol = new RazerProtocol(transport, TimeSpan.FromMilliseconds(15));

            if (arguments.Length == 2 && arguments[0] == "list")
            {
                RunList(protocol, arguments[1]);

                return 0;
            }

            if (arguments.Length != 0)
            {
                Console.WriteLine("Usage: RzProbe [list FILE]");

                return 2;
            }

            RunOverview(protocol);

            return 0;
        }

        private static byte[]? Print(RazerProtocol protocol, string name, RazerCommand command, params byte[] arguments)
        {
            var response = protocol.Get(command, arguments);

            if (response == null)
            {
                Console.WriteLine($"{name}: no answer");

                return null;
            }

            Console.WriteLine($"{name}: {response.StatusText} [{response.Data.Length}] {Convert.ToHexString(response.Data)}");

            if (!response.Ok)
                return null;

            return response.Data;
        }

        private static void RunOverview(RazerProtocol protocol)
        {
            Print(protocol, "Firmware", RazerCommands.Firmware);
            Print(protocol, "Serial", RazerCommands.Serial);
            Print(protocol, "Active profile", RazerCommands.ActiveProfile);
            var profiles = Print(protocol, "Profile ids", RazerCommands.ProfileIdList);
            var buttons = Print(protocol, "Button ids", RazerCommands.ButtonIdList);

            if (profiles == null || buttons == null)
                return;

            foreach (var profile in profiles.Skip(1).Take(profiles[0]))
            {
                Console.WriteLine($"--- profile {profile} ---");
                Print(protocol, "name", RazerCommands.ProfileName, profile, 0, 0, 0, 0x40);

                foreach (var button in buttons.Skip(1).Take(buttons[0]))
                    Print(protocol, $"button {button,3}", RazerCommands.ButtonAssignment, profile, button, 0);
            }
        }

        private static void RunList(RazerProtocol protocol, string file)
        {
            foreach (var line in File.ReadLines(file))
            {
                var parts = line.Split('|', StringSplitOptions.TrimEntries);

                if (line.StartsWith('#') || parts.Length < 4)
                    continue;

                var command = new RazerCommand(Convert.ToByte(parts[1], 16), Convert.ToByte(parts[2], 16), Convert.ToByte(parts[3], 16));
                byte[] arguments = [];

                if (parts.Length > 4 && parts[4].Length > 0)
                    arguments = [.. parts[4].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(b => Convert.ToByte(b, 16))];

                if (!command.IsGet)
                {
                    Console.WriteLine($"{parts[0]}: skipped, {command} is not a get command");

                    continue;
                }

                Print(protocol, parts[0], command, arguments);
            }
        }
    }
}