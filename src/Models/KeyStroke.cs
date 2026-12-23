using VR.WolverineTool.Helpers;

namespace VR.WolverineTool.Models
{
    /// <summary>
    /// A keyboard key sent by the controller itself (PC mode only): HID modifier bits (Ctrl 01, Shift 02, Alt 04, Win 08;
    /// right-hand keys 10 / 20 / 40 / 80) and a HID keyboard usage (e.g. 0x09 = F). Usage 0 = not chosen yet.
    /// </summary>
    public record KeyStroke(byte Modifiers, byte Usage)
    {
        public static readonly KeyStroke NotSet = new(0, 0);

        public bool IsSet => this.Usage != 0;

        /// <summary>"Ctrl+Shift+F".</summary>
        public override string ToString()
        {
            return HidKeys.Describe(this);
        }
    }
}