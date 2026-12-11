using System.Text.RegularExpressions;

namespace WolverineTool.Models
{
    /// <summary>Fixed facts about the Wolverine V3 Pro and the values its firmware uses.</summary>
    public static partial class Catalog
    {
        public const int SlotCount = 4;
        public const int MaxCustomColors = 8;
        public const int MaxNameLength = 24;
        public const string NoMapping = "NONE";

        public static readonly string[] ExtraButtons = ["M1", "M2", "M3", "M4", "M5", "M6"];

        /// <summary>What an extra button can be mapped to (same list as Razer's page for this controller).</summary>
        public static readonly string[] MappingTargets =
        [
            NoMapping, "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "L3", "R3",
            "UP", "DOWN", "LEFT", "RIGHT", "VIEW", "MENU",
            "SENSITIVITYCLUTCHLEFT", "SENSITIVITYCLUTCHRIGHT", "SENSITIVITYCLUTCHDUAL",
            "VOLUMEMINUS", "VOLUMEPLUS",
        ];

        /// <summary>
        /// Preset static colors of the controller (index 0-7), as read from firmware, in BGR (0x00BBGGRR):
        /// green, cyan, blue, purple, red, orange, yellow, white.
        /// </summary>
        public static readonly uint[] StaticPalette = [0x00FF00, 0xFFFF00, 0xFF0000, 0x800080, 0x0000FF, 0x00A5FF, 0x00FFFF, 0xFFFFFF];

        /// <summary>Firmware vibration percent for levels 0..6 (same steps as Razer's app).</summary>
        public static readonly int[] VibrationPercent = [0, 17, 33, 50, 67, 83, 100];

        public static bool IsClutch(string target)
        {
            return target.StartsWith("SENSITIVITYCLUTCH", StringComparison.Ordinal);
        }

        /// <summary>The left clutch sensitivity is stored when a button is mapped to the left or the dual clutch.</summary>
        public static bool UsesLeftClutch(string target)
        {
            return target is "SENSITIVITYCLUTCHLEFT" or "SENSITIVITYCLUTCHDUAL";
        }

        public static bool UsesRightClutch(string target)
        {
            return target is "SENSITIVITYCLUTCHRIGHT" or "SENSITIVITYCLUTCHDUAL";
        }

        /// <summary>"#RRGGBB" -> firmware 0x00BBGGRR (same as Razer's hexColorToDec).</summary>
        public static uint HexToBgr(string hex)
        {
            var value = Convert.ToUInt32(hex.TrimStart('#'), 16);
            uint r = (value >> 16) & 0xFF;
            uint g = (value >> 8) & 0xFF;
            uint b = value & 0xFF;

            return r | (g << 8) | (b << 16);
        }

        public static bool IsHexColor(string? text)
        {
            return text != null && HexColorRegex().IsMatch(text.Trim());
        }

        /// <summary>"00ff00", " #00ff00 " → "#00FF00". Call only for text that passed <see cref="IsHexColor"/>.</summary>
        public static string NormalizeHexColor(string text)
        {
            return "#" + text.Trim().TrimStart('#').ToUpperInvariant();
        }

        /// <summary>Razer's effect ids: "staticex" is the same static effect; anything unknown is shown as static.</summary>
        public static string EffectFromRazer(string id)
        {
            if (id is "spectrum" or "none")
                return id;

            return "static";
        }

        [GeneratedRegex("^#?[0-9A-Fa-f]{6}$")]
        private static partial Regex HexColorRegex();
    }
}