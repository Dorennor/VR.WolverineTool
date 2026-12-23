using System.Windows.Media;

using VR.WolverineTool.Localization;

namespace VR.WolverineTool.ViewModels
{
    /// <param name="Mode">0 = preset palette, 1 = custom colors.</param>
    public record ColorItem(int Mode, int Index, Color Color, bool IsCustom)
    {
        public SolidColorBrush Brush { get; } = new(Color);

        public string Hex => $"#{this.Color.R:X2}{this.Color.G:X2}{this.Color.B:X2}";

        public string Tooltip
        {
            get
            {
                if (this.IsCustom)
                    return Loc.F("Color.CustomTip", this.Index + 1, this.Hex);

                return Loc.F("Color.PresetTip", this.Index + 1);
            }
        }
    }
}