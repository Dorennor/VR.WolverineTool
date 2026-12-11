using WolverineTool.Services;
using WolverineTool.Views;

namespace WolverineTool.Interfaces
{
    /// <summary>Creates the secondary windows with their dependencies.</summary>
    public interface IWindowFactory
    {
        SettingsWindow CreateSettingsWindow();

        CalibrationWindow CreateCalibrationWindow(WolverineDevice device);
    }
}