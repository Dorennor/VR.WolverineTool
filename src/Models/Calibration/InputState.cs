using Windows.Gaming.Input;

namespace WolverineTool.Models.Calibration
{
    /// <summary>What games see (Windows.Gaming.Input reading): buttons, sticks −1..1, triggers 0..1.</summary>
    public record InputState(GamepadButtons Buttons, double LX, double LY, double RX, double RY, double LT, double RT);
}