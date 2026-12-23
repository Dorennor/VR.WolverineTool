using System.Windows.Media;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;

namespace VR.WolverineTool.ViewModels
{
    /// <summary>Choice lists for the editor (labels follow the current language).</summary>
    public static class EditorOptions
    {
        /// <summary>
        /// Icons are vector paths, not font glyphs: symbol glyphs rendered as empty squares on some systems. The Xbox targets
        /// come first, then the PC-mode-only keyboard and media keys.
        /// </summary>
        public static readonly Option[] MappingTargets =
        [
            .. Catalog.MappingTargets.Select(CreateMappingTarget),
            CreateKeyChoice(),
            .. HidKeys.MediaUsages.Select(CreateMediaChoice),
            .. MouseButtons.Offered.Select(CreateMouseChoice),
        ];

        public static readonly Option[] TriggerModes =
        [
            new("analog", () => Loc.T("Opt.Analog")),
            new("digital", () => Loc.T("Opt.Digital")),
        ];

        public static readonly Option[] Circularity =
        [
            new("standard", () => Loc.T("Opt.CircStandard")),
            new("circular", () => Loc.T("Opt.CircCircular")),
        ];

        public static readonly Option[] LightingEffects =
        [
            new("static", () => Loc.T("Opt.FxStatic")),
            new("spectrum", () => Loc.T("Opt.FxSpectrum")),
            new("none", () => Loc.T("Opt.FxNone")),
        ];

        /// <summary>The controller-wide polling rate (PC mode), as Synapse offers it.</summary>
        public static readonly IntOption[] GlobalPollingRates =
        [
            new(250, () => Loc.T("Opt.Hz250")),
            new(1000, () => Loc.T("Opt.Hz1000")),
        ];

        /// <summary>Without the cable 1000 Hz isn't available: listed, but not selectable.</summary>
        public static readonly IntOption[] WirelessPollingRates =
        [
            new(250, () => Loc.T("Opt.Hz250")),
            new(1000, () => Loc.T("Opt.Hz1000")) { IsEnabled = false },
        ];

        /// <summary>A profile's own polling rate; "keep" leaves the controller's value alone.</summary>
        public static readonly IntOption[] ProfilePollingRates =
        [
            new(Helpers.PollingRates.Global, () => Loc.T("Opt.PollingGlobal")),
            new(250, () => Loc.T("Opt.Hz250")),
            new(1000, () => Loc.T("Opt.Hz1000")),
        ];

        /// <summary>Firmware spectrum speeds: 1 = slow, 0 = medium, 2 = fast.</summary>
        public static readonly IntOption[] SpectrumSpeeds =
        [
            new(1, () => Loc.T("Opt.Slow")),
            new(0, () => Loc.T("Opt.Medium")),
            new(2, () => Loc.T("Opt.Fast")),
        ];

        /// <summary>Preset colors (mode 0). Firmware colors are 0x00BBGGRR (BGR): idx 4 = red, idx 2 = blue.</summary>
        public static IEnumerable<ColorItem> PresetColors()
        {
            return Catalog.StaticPalette.Select((c, i) => new ColorItem(0, i, Color.FromRgb((byte)c, (byte)(c >> 8), (byte)(c >> 16)), false));
        }

        /// <summary>Custom colors (mode 1), "#RRGGBB".</summary>
        public static IEnumerable<ColorItem> CustomColors(IEnumerable<string> hex)
        {
            return hex.Select((h, i) => new ColorItem(1, i, (Color)ColorConverter.ConvertFromString(h), true));
        }

        private static Option CreateMappingTarget(string key)
        {
            var isFaceButton = MappingTargetIcons.IsFaceButton(key);
            string? darkText = null;
            Geometry? colorFill = null;

            if (isFaceButton)
            {
                darkText = key;
                colorFill = FrozenMedia.Geometry(MappingTargetIcons.FaceButtonPath);
            }

            return new Option(key, () => MappingTargetIcons.Label(key))
            {
                IconStroke = FrozenMedia.Geometry(MappingTargetIcons.StrokePath(key)),
                IconFill = FrozenMedia.Geometry(MappingTargetIcons.FillPath(key)),
                IconColorFill = colorFill,
                IconBrush = MappingTargetIcons.FaceButtonBrush(key),
                IconTextDark = darkText,
                IconText = MappingTargetIcons.SideLetter(key),
                TipText = Translated(MappingTargetIcons.TipKey(key)),
            };
        }

        private static Option CreateKeyChoice()
        {
            const string keyboard = "M1.5,4.5 L14.5,4.5 L14.5,11.5 L1.5,11.5 Z M4,7 L4.01,7 M6.5,7 L6.51,7 M9,7 L9.01,7 M11.5,7 L11.51,7 M5,9.5 L11,9.5";

            return new Option(MappingEntry.KeyChoice, () => Loc.F("Ed.PcOnlyLabel", Loc.T("Ed.KeyboardKey")))
            {
                IconStroke = FrozenMedia.Geometry(keyboard),
                TipText = () => Loc.T("Tip.PcOnly"),
            };
        }

        private static Option CreateMediaChoice(int usage)
        {
            string fill;
            string? stroke = null;

            switch (usage)
            {
                case 0xCD:
                    fill = "M2,4 L8,8 L2,12 Z M10,4 L11.6,4 L11.6,12 L10,12 Z M13,4 L14.6,4 L14.6,12 L13,12 Z";
                    break;

                case 0xB5:
                    fill = "M3,4 L9,8 L3,12 Z M10.5,4 L12.3,4 L12.3,12 L10.5,12 Z";
                    break;

                case 0xB6:
                    fill = "M13,4 L7,8 L13,12 Z M3.7,4 L5.5,4 L5.5,12 L3.7,12 Z";
                    break;

                case 0xB7:
                    fill = "M4,4 L12,4 L12,12 L4,12 Z";
                    break;

                default:
                    fill = "M2,6 L5,6 L8.5,3 L8.5,13 L5,10 L2,10 Z";
                    stroke = "M10.5,6 L14,9.5 M14,6 L10.5,9.5";
                    break;
            }

            return new Option(MappingEntry.MediaChoice(usage), () => Loc.F("Ed.PcOnlyLabel", HidKeys.MediaName(usage)))
            {
                IconFill = FrozenMedia.Geometry(fill),
                IconStroke = FrozenMedia.Geometry(stroke),
                TipText = () => Loc.T("Tip.PcOnly"),
            };
        }

        private static Option CreateMouseChoice(int button)
        {
            // A mouse outline; the scroll entries get an arrow on the wheel.
            const string mouse = "M8,1.5 C11,1.5 12.5,3.5 12.5,6.5 L12.5,10 C12.5,13 10.5,14.5 8,14.5 C5.5,14.5 3.5,13 3.5,10 L3.5,6.5 C3.5,3.5 5,1.5 8,1.5 Z M3.5,6.5 L12.5,6.5 M8,1.5 L8,6.5";
            string? fill = null;

            switch (button)
            {
                case MouseButtons.Left:
                    fill = "M8,2 C5.4,2 4,3.8 4,6.5 L8,6.5 Z";
                    break;

                case MouseButtons.Right:
                    fill = "M8,2 C10.6,2 12,3.8 12,6.5 L8,6.5 Z";
                    break;

                case MouseButtons.ScrollUp:
                    fill = "M8,8 L10,11 L6,11 Z";
                    break;

                case MouseButtons.ScrollDown:
                    fill = "M8,12 L10,9 L6,9 Z";
                    break;
            }

            return new Option(MappingEntry.MouseChoice(button), () => Loc.F("Ed.PcOnlyLabel", MouseButtons.Name(button)))
            {
                IconStroke = FrozenMedia.Geometry(mouse),
                IconFill = FrozenMedia.Geometry(fill),
                TipText = () => Loc.T("Tip.Mouse"),
            };
        }

        private static Func<string>? Translated(string? key)
        {
            if (key == null)
                return null;

            return () => Loc.T(key);
        }
    }
}