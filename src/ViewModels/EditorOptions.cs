using System.Windows.Media;

using WolverineTool.Helpers;
using WolverineTool.Localization;
using WolverineTool.Models;

namespace WolverineTool.ViewModels
{
    /// <summary>Choice lists for the editor (labels follow the current language).</summary>
    public static class EditorOptions
    {
        /// <summary>Icons are vector paths, not font glyphs: symbol glyphs rendered as empty squares on some systems.</summary>
        public static readonly Option[] MappingTargets = [.. Catalog.MappingTargets.Select(CreateMappingTarget)];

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

        private static Func<string>? Translated(string? key)
        {
            if (key == null)
                return null;

            return () => Loc.T(key);
        }
    }
}