using Microsoft.Extensions.DependencyInjection;

using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Views;

namespace VR.WolverineTool.Services.Ui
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

        public AboutWindow CreateAboutWindow()
        {
            return this.services.GetRequiredService<AboutWindow>();
        }

        public CalibrationWindow CreateCalibrationWindow(ICalibrationDevice device)
        {
            return ActivatorUtilities.CreateInstance<CalibrationWindow>(this.services, device);
        }
    }
}