using System.Windows.Input;

using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;

namespace VR.WolverineTool.Helpers
{
    /// <summary>
    /// Keyboard and media keys the controller can send in PC mode: Windows keys ↔ USB HID usages (keyboard page 0x07,
    /// consumer page 0x0C), and their display names.
    /// </summary>
    public static class HidKeys
    {
        public const byte Ctrl = 0x01;
        public const byte Shift = 0x02;
        public const byte Alt = 0x04;
        public const byte Win = 0x08;

        /// <summary>Media keys offered in the editor (volume up / down are the Xbox-mode targets VOLUMEPLUS / VOLUMEMINUS).</summary>
        public static readonly int[] MediaUsages = [0xCD, 0xB5, 0xB6, 0xB7, 0xE2];

        private static readonly Dictionary<Key, byte> KeyToUsage = BuildKeyTable();

        private static readonly Dictionary<byte, string> UsageNames = BuildNames();

        /// <summary>The HID usage of a key, or null for keys the controller can't send (and plain modifiers).</summary>
        public static byte? FromKey(Key key)
        {
            if (KeyToUsage.TryGetValue(key, out var usage))
                return usage;

            return null;
        }

        public static byte FromModifiers(ModifierKeys modifiers)
        {
            byte bits = 0;

            if (modifiers.HasFlag(ModifierKeys.Control))
                bits |= Ctrl;

            if (modifiers.HasFlag(ModifierKeys.Shift))
                bits |= Shift;

            if (modifiers.HasFlag(ModifierKeys.Alt))
                bits |= Alt;

            if (modifiers.HasFlag(ModifierKeys.Windows))
                bits |= Win;

            return bits;
        }

        /// <summary>"Ctrl+Shift+F". Right-hand modifiers (bits 4–7) are shown like the left ones.</summary>
        public static string Describe(KeyStroke binding)
        {
            var parts = new List<string>();
            var modifiers = binding.Modifiers | (binding.Modifiers >> 4);

            if ((modifiers & Ctrl) != 0)
                parts.Add("Ctrl");

            if ((modifiers & Shift) != 0)
                parts.Add("Shift");

            if ((modifiers & Alt) != 0)
                parts.Add("Alt");

            if ((modifiers & Win) != 0)
                parts.Add("Win");

            parts.Add(UsageName(binding.Usage));

            return string.Join("+", parts);
        }

        public static string UsageName(byte usage)
        {
            if (UsageNames.TryGetValue(usage, out var name))
                return name;

            return $"0x{usage:X2}";
        }

        public static string MediaName(int usage)
        {
            switch (usage)
            {
                case 0xCD:
                    return Loc.T("Media.PlayPause");

                case 0xB5:
                    return Loc.T("Media.Next");

                case 0xB6:
                    return Loc.T("Media.Previous");

                case 0xB7:
                    return Loc.T("Media.Stop");

                case 0xE2:
                    return Loc.T("Media.Mute");

                default:
                    return Loc.F("Media.Other", usage.ToString("X4"));
            }
        }

        private static Dictionary<Key, byte> BuildKeyTable()
        {
            var table = new Dictionary<Key, byte>();

            for (var i = 0; i < 26; i++)
                table[Key.A + i] = (byte)(0x04 + i);

            // 1..9 then 0, on the main row and the number pad.
            for (var i = 1; i <= 9; i++)
            {
                table[Key.D0 + i] = (byte)(0x1D + i);
                table[Key.NumPad0 + i] = (byte)(0x58 + i);
            }

            table[Key.D0] = 0x27;
            table[Key.NumPad0] = 0x62;

            for (var i = 0; i < 12; i++)
            {
                table[Key.F1 + i] = (byte)(0x3A + i);
                table[Key.F13 + i] = (byte)(0x68 + i);
            }

            table[Key.Enter] = 0x28;
            table[Key.Escape] = 0x29;
            table[Key.Back] = 0x2A;
            table[Key.Tab] = 0x2B;
            table[Key.Space] = 0x2C;
            table[Key.OemMinus] = 0x2D;
            table[Key.OemPlus] = 0x2E;
            table[Key.OemOpenBrackets] = 0x2F;
            table[Key.OemCloseBrackets] = 0x30;
            table[Key.OemPipe] = 0x31;
            table[Key.OemSemicolon] = 0x33;
            table[Key.OemQuotes] = 0x34;
            table[Key.OemTilde] = 0x35;
            table[Key.OemComma] = 0x36;
            table[Key.OemPeriod] = 0x37;
            table[Key.OemQuestion] = 0x38;
            table[Key.CapsLock] = 0x39;
            table[Key.PrintScreen] = 0x46;
            table[Key.Scroll] = 0x47;
            table[Key.Pause] = 0x48;
            table[Key.Insert] = 0x49;
            table[Key.Home] = 0x4A;
            table[Key.PageUp] = 0x4B;
            table[Key.Delete] = 0x4C;
            table[Key.End] = 0x4D;
            table[Key.PageDown] = 0x4E;
            table[Key.Right] = 0x4F;
            table[Key.Left] = 0x50;
            table[Key.Down] = 0x51;
            table[Key.Up] = 0x52;
            table[Key.NumLock] = 0x53;
            table[Key.Divide] = 0x54;
            table[Key.Multiply] = 0x55;
            table[Key.Subtract] = 0x56;
            table[Key.Add] = 0x57;
            table[Key.Decimal] = 0x63;
            table[Key.OemBackslash] = 0x64;
            table[Key.Apps] = 0x65;

            return table;
        }

        private static Dictionary<byte, string> BuildNames()
        {
            var names = new Dictionary<byte, string>();

            for (var i = 0; i < 26; i++)
                names[(byte)(0x04 + i)] = ((char)('A' + i)).ToString();

            for (var i = 1; i <= 9; i++)
            {
                names[(byte)(0x1D + i)] = i.ToString();
                names[(byte)(0x58 + i)] = "Num " + i;
            }

            names[0x27] = "0";
            names[0x62] = "Num 0";

            for (var i = 0; i < 12; i++)
            {
                names[(byte)(0x3A + i)] = "F" + (i + 1);
                names[(byte)(0x68 + i)] = "F" + (i + 13);
            }

            names[0x28] = "Enter";
            names[0x29] = "Esc";
            names[0x2A] = "Backspace";
            names[0x2B] = "Tab";
            names[0x2C] = "Space";
            names[0x2D] = "-";
            names[0x2E] = "=";
            names[0x2F] = "[";
            names[0x30] = "]";
            names[0x31] = "\\";
            names[0x33] = ";";
            names[0x34] = "'";
            names[0x35] = "`";
            names[0x36] = ",";
            names[0x37] = ".";
            names[0x38] = "/";
            names[0x39] = "Caps Lock";
            names[0x46] = "Print Screen";
            names[0x47] = "Scroll Lock";
            names[0x48] = "Pause";
            names[0x49] = "Insert";
            names[0x4A] = "Home";
            names[0x4B] = "Page Up";
            names[0x4C] = "Delete";
            names[0x4D] = "End";
            names[0x4E] = "Page Down";
            names[0x4F] = "→";
            names[0x50] = "←";
            names[0x51] = "↓";
            names[0x52] = "↑";
            names[0x53] = "Num Lock";
            names[0x54] = "Num /";
            names[0x55] = "Num *";
            names[0x56] = "Num -";
            names[0x57] = "Num +";
            names[0x63] = "Num .";
            names[0x64] = "\\ (ISO)";
            names[0x65] = "Menu";

            return names;
        }
    }
}