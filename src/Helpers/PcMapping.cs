using VR.WolverineTool.Models;

namespace VR.WolverineTool.Helpers
{
    /// <summary>
    /// M1–M6 bindings in PC mode (command 02/8C): function id + data. Button codes are Synapse's controller ids
    /// ("InputIDToMapping_Controller_Generic" fwID), the same numbers the controller uses for its own buttons.
    /// </summary>
    public static class PcMapping
    {
        public const byte FunctionOff = 0x00;
        public const byte FunctionMouse = 0x01;
        public const byte FunctionKeyboard = 0x02;
        public const byte FunctionMedia = 0x0A;
        public const byte FunctionController = 0x10;

        /// <summary>Consumer usages the Xbox-mode targets VOLUMEPLUS / VOLUMEMINUS stand for.</summary>
        public const int VolumeUp = 0xE9;

        public const int VolumeDown = 0xEA;

        /// <summary>M1..M6 = button ids 16..21 (the only ids the firmware lets us remap).</summary>
        public static readonly byte[] ExtraButtonIds = [16, 17, 18, 19, 20, 21];

        private static readonly Dictionary<byte, string> CodeToTarget = new()
        {
            [32] = "A",
            [33] = "B",
            [34] = "X",
            [35] = "Y",
            [36] = "LB",
            [37] = "RB",
            [38] = "LT",
            [39] = "RT",
            [40] = "L3",
            [41] = "R3",
            [44] = "UP",
            [45] = "DOWN",
            [46] = "LEFT",
            [47] = "RIGHT",
            [52] = "VIEW",
            [53] = "MENU",
            [55] = "SENSITIVITYCLUTCHLEFT",
            [56] = "SENSITIVITYCLUTCHRIGHT",
            [58] = "SENSITIVITYCLUTCHDUAL",
        };

        public static byte ButtonId(string button)
        {
            var index = Array.IndexOf(Catalog.ExtraButtons, button);

            if (index < 0)
                throw new ArgumentException($"not an extra button: {button}", nameof(button));

            return ExtraButtonIds[index];
        }

        /// <summary>Controller code of an Xbox-mode target, or null for targets without one (NONE, volume).</summary>
        public static byte? ControllerCode(string target)
        {
            foreach (var pair in CodeToTarget)
            {
                if (pair.Value == target)
                    return pair.Key;
            }

            return null;
        }

        /// <summary>
        /// The function, size and data bytes that store <paramref name="entry"/> (the tail of a 02/0C write), or null when
        /// PC mode can't store it. NONE is written as Synapse's "Default" (the button sends itself, i.e. nothing).
        /// </summary>
        public static byte[]? Encode(MappingEntry entry)
        {
            if (entry.Key is { } key)
            {
                // Chosen "keyboard key" but no key pressed yet: nothing to store.
                if (!key.IsSet)
                    return null;

                return [FunctionKeyboard, 2, key.Modifiers, key.Usage];
            }

            if (entry.MediaUsage is { } media)
                return Media(media);

            if (entry.MouseButton is { } mouse)
                return [FunctionMouse, 1, (byte)mouse];

            if (entry.Target == Catalog.NoMapping)
                return [FunctionController, 1, ButtonId(entry.Button)];

            if (entry.Target == "VOLUMEPLUS")
                return Media(VolumeUp);

            if (entry.Target == "VOLUMEMINUS")
                return Media(VolumeDown);

            if (ControllerCode(entry.Target) is { } code)
                return [FunctionController, 1, code];

            return null;
        }

        /// <summary>
        /// Fill <paramref name="entry"/> from a 02/8C reply (profile, button, layer, function, size, data…).
        /// Returns a problem description for anything this app doesn't understand (the entry is then left at NONE).
        /// </summary>
        public static string? Decode(ReadOnlySpan<byte> reply, MappingEntry entry)
        {
            entry.Target = Catalog.NoMapping;
            entry.Key = null;
            entry.MediaUsage = null;
            entry.MouseButton = null;

            if (reply.Length < 5)
                return "short reply";

            var function = reply[3];
            var size = reply[4];
            var data = reply[5..];

            if (data.Length < size)
                return "short reply";

            switch (function)
            {
                case FunctionOff:
                    return null;

                case FunctionController:
                    // Synapse's "Default": the button sends itself (no gamepad equivalent, so it does nothing).
                    if (size >= 1 && data[0] == reply[1])
                        return null;

                    if (size >= 1 && CodeToTarget.TryGetValue(data[0], out var target))
                    {
                        entry.Target = target;

                        return null;
                    }

                    return $"unknown controller code {data[0]:X2}";

                case FunctionKeyboard:
                    if (size < 2)
                        return "short keyboard binding";

                    entry.Key = new KeyStroke(data[0], data[1]);

                    return null;

                case FunctionMedia:
                    if (size < 2)
                        return "short media binding";

                    var usage = data[0] | (data[1] << 8);

                    if (usage == VolumeUp)
                        entry.Target = "VOLUMEPLUS";
                    else if (usage == VolumeDown)
                        entry.Target = "VOLUMEMINUS";
                    else
                        entry.MediaUsage = usage;

                    return null;

                case FunctionMouse:
                    if (size < 1)
                        return "short mouse binding";

                    entry.MouseButton = data[0];

                    return null;

                default:
                    return $"unknown function {function:X2}";
            }
        }

        private static byte[] Media(int usage)
        {
            return [FunctionMedia, 2, (byte)usage, (byte)(usage >> 8)];
        }
    }
}