using System.Windows.Media;

using VR.WolverineTool.Localization;

namespace VR.WolverineTool.Helpers
{
    /// <summary>Label, 16×16 icon parts and tooltip for every mapping target (Xbox-style: colored A/B/X/Y, bumpers, triggers...).</summary>
    public static class MappingTargetIcons
    {
        /// <summary>Colored circle behind the letter of a face button.</summary>
        public const string FaceButtonPath = "M8,0.5 A7.5,7.5 0 1 1 7.99,0.5 Z";

        private const string CirclePath = "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z";

        private static readonly SolidColorBrush ButtonA = FrozenMedia.Brush(0x5D, 0xBB, 0x46);
        private static readonly SolidColorBrush ButtonB = FrozenMedia.Brush(0xE2, 0x42, 0x3A);
        private static readonly SolidColorBrush ButtonX = FrozenMedia.Brush(0x3C, 0x8D, 0xE0);
        private static readonly SolidColorBrush ButtonY = FrozenMedia.Brush(0xF2, 0xC2, 0x30);

        public static bool IsFaceButton(string key)
        {
            return key is "A" or "B" or "X" or "Y";
        }

        public static string Label(string key)
        {
            switch (key)
            {
                case "NONE":
                    return Loc.T("Opt.None");

                case "UP":
                    return "D-pad ↑";

                case "DOWN":
                    return "D-pad ↓";

                case "LEFT":
                    return "D-pad ←";

                case "RIGHT":
                    return "D-pad →";

                case "L3":
                    return Loc.T("Opt.L3");

                case "R3":
                    return Loc.T("Opt.R3");

                case "VIEW":
                    return Loc.T("Opt.View");

                case "MENU":
                    return Loc.T("Opt.Menu");

                case "SENSITIVITYCLUTCHLEFT":
                    return Loc.T("Opt.ClutchL");

                case "SENSITIVITYCLUTCHRIGHT":
                    return Loc.T("Opt.ClutchR");

                case "SENSITIVITYCLUTCHDUAL":
                    return Loc.T("Opt.ClutchDual");

                case "VOLUMEMINUS":
                    return Loc.T("Opt.VolDown");

                case "VOLUMEPLUS":
                    return Loc.T("Opt.VolUp");

                default:
                    return key;
            }
        }

        public static string? StrokePath(string key)
        {
            switch (key)
            {
                case "NONE":
                    // Circle with a slash.
                    return CirclePath + " M3.4,12.6 L12.6,3.4";

                case "LB":
                case "RB":
                    return "M1.5,12.5 V8.5 Q1.5,4 6,4 H10 Q14.5,4 14.5,8.5 V12.5 Z";

                case "LT":
                case "RT":
                    return "M3.5,14.5 V6 Q3.5,1.5 8,1.5 Q12.5,1.5 12.5,6 V14.5 Z";

                case "L3":
                case "R3":
                case "SENSITIVITYCLUTCHLEFT":
                case "SENSITIVITYCLUTCHRIGHT":
                case "SENSITIVITYCLUTCHDUAL":
                    // Stick outline.
                    return CirclePath;

                case "UP":
                case "DOWN":
                case "LEFT":
                case "RIGHT":
                    // D-pad cross.
                    return "M6,1.5 H10 V6 H14.5 V10 H10 V14.5 H6 V10 H1.5 V6 H6 Z";

                case "VIEW":
                    // Two overlapping squares.
                    return "M1.5,6.5 H9.5 V13.5 H1.5 Z M5.5,6.5 V2.5 H14.5 V9.5 H9.5";

                case "MENU":
                    // Three lines.
                    return "M2,4 H14 M2,8 H14 M2,12 H14";

                case "VOLUMEMINUS":
                    return "M11,8 H15";

                case "VOLUMEPLUS":
                    return "M11,8 H15 M13,6 V10";

                default:
                    return null;
            }
        }

        public static string? FillPath(string key)
        {
            switch (key)
            {
                // Pressed arm of the d-pad.
                case "UP":
                    return "M6,1.5 H10 V6 H6 Z";

                case "DOWN":
                    return "M6,10 H10 V14.5 H6 Z";

                case "LEFT":
                    return "M1.5,6 H6 V10 H1.5 Z";

                case "RIGHT":
                    return "M10,6 H14.5 V10 H10 Z";

                // Left half, right half, dot in the middle.
                case "SENSITIVITYCLUTCHLEFT":
                    return "M8,1.5 A6.5,6.5 0 0 0 8,14.5 Z";

                case "SENSITIVITYCLUTCHRIGHT":
                    return "M8,1.5 A6.5,6.5 0 0 1 8,14.5 Z";

                case "SENSITIVITYCLUTCHDUAL":
                    return "M8,4.5 A3.5,3.5 0 1 1 7.99,4.5 Z";

                // Speaker.
                case "VOLUMEMINUS":
                case "VOLUMEPLUS":
                    return "M1,6 H4 L8,2.5 V13.5 L4,10 H1 Z";

                default:
                    return null;
            }
        }

        public static Brush? FaceButtonBrush(string key)
        {
            switch (key)
            {
                case "A":
                    return ButtonA;

                case "B":
                    return ButtonB;

                case "X":
                    return ButtonX;

                case "Y":
                    return ButtonY;

                default:
                    return null;
            }
        }

        /// <summary>"L" / "R" inside the bumper, trigger and stick icons.</summary>
        public static string? SideLetter(string key)
        {
            switch (key)
            {
                case "LB":
                case "LT":
                case "L3":
                    return "L";

                case "RB":
                case "RT":
                case "R3":
                    return "R";

                default:
                    return null;
            }
        }

        public static string? TipKey(string key)
        {
            switch (key)
            {
                case "NONE":
                    return "Tip.None";

                case "UP":
                case "DOWN":
                case "LEFT":
                case "RIGHT":
                    return "Tip.Dpad";

                case "SENSITIVITYCLUTCHLEFT":
                    return "Tip.ClutchL";

                case "SENSITIVITYCLUTCHRIGHT":
                    return "Tip.ClutchR";

                case "SENSITIVITYCLUTCHDUAL":
                    return "Tip.ClutchDual";

                case "VOLUMEMINUS":
                case "VOLUMEPLUS":
                    return "Tip.Volume";

                case "A":
                case "B":
                case "X":
                case "Y":
                case "LB":
                case "RB":
                case "LT":
                case "RT":
                case "L3":
                case "R3":
                    return "Tip." + key;

                case "VIEW":
                    return "Tip.View";

                case "MENU":
                    return "Tip.Menu";

                default:
                    return null;
            }
        }
    }
}