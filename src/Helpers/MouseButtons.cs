using VR.WolverineTool.Localization;

namespace VR.WolverineTool.Helpers
{
    /// <summary>
    /// Mouse bindings in PC mode (function 0x01 "ButtonCode", one byte; Synapse's button ids). Synapse's controller engine
    /// can store them but its UI doesn't offer them for this model: experimental. They come out of the controller's own
    /// HID mouse collection (MI_01 COL03).
    /// </summary>
    public static class MouseButtons
    {
        public const int Left = 1;
        public const int Right = 2;
        public const int Middle = 3;
        public const int Back = 4;
        public const int Forward = 5;
        public const int ScrollUp = 9;
        public const int ScrollDown = 10;

        public static readonly int[] Offered = [Left, Right, Middle, Back, Forward, ScrollUp, ScrollDown];

        public static string Name(int code)
        {
            switch (code)
            {
                case Left:
                    return Loc.T("Mouse.Left");

                case Right:
                    return Loc.T("Mouse.Right");

                case Middle:
                    return Loc.T("Mouse.Middle");

                case Back:
                    return Loc.T("Mouse.Back");

                case Forward:
                    return Loc.T("Mouse.Forward");

                case ScrollUp:
                    return Loc.T("Mouse.ScrollUp");

                case ScrollDown:
                    return Loc.T("Mouse.ScrollDown");

                default:
                    return Loc.F("Mouse.Other", code);
            }
        }
    }
}