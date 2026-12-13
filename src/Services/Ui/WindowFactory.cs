using Microsoft.Extensions.DependencyInjection;

using WolverineTool.Interfaces;
using WolverineTool.Views;

namespace WolverineTool.Services.Ui
{
    public class WindowFactory : IWindowFactory
    {
        private readonly IServiceProvider services;

        public WindowFactory(IServiceProvider services)
        {
            this.services = services;
        }

        public SettingsWindow CreateSettingsWindow()
        {
            return this.services.GetRequiredService<SettingsWindow>();
        }

        public CalibrationWindow CreateCalibrationWindow(ICalibrationDevice device)
        {
            return ActivatorUtilities.CreateInstance<CalibrationWindow>(this.services, device);
        }
    }
}