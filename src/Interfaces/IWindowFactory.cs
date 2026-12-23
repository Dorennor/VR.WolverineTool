using VR.WolverineTool.Views;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>Creates the secondary windows with their dependencies.</summary>
    public interface IWindowFactory
    {
        SettingsWindow CreateSettingsWindow();

        AboutWindow CreateAboutWindow();

        CalibrationWindow CreateCalibrationWindow(ICalibrationDevice device);
    }
}