using System.IO;
using System.Windows;
using System.Windows.Threading;

using Microsoft.Extensions.DependencyInjection;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Models.Settings;
using VR.WolverineTool.Services;
using VR.WolverineTool.Services.Ui;
using VR.WolverineTool.Services.Updates;
using VR.WolverineTool.Views;

namespace VR.WolverineTool
{
    public partial class App : Application
    {
        private ServiceProvider? serviceProvider;
        private IAppLog? log;
        private bool tellingError;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var services = new ServiceCollection();
            ConfigureServices(services);
            this.serviceProvider = services.BuildServiceProvider();

            var settings = this.serviceProvider.GetRequiredService<ISettingsService>();
            this.log = this.serviceProvider.GetRequiredService<IAppLog>();
            settings.Load();
            this.log.Start();

            this.serviceProvider.GetRequiredService<IThemeService>().Apply(settings.Current.Theme);
            Loc.Apply(settings.Current.Language);
            ComboBoxWheelFix.Register();

            // Never lose an error silently.
            this.DispatcherUnhandledException += this.OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += this.OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += this.OnUnobservedTaskException;

            this.MainWindow = this.serviceProvider.GetRequiredService<MainWindow>();
            this.MainWindow.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            this.serviceProvider?.Dispose();
            base.OnExit(e);
        }

        private static void ConfigureServices(IServiceCollection services)
        {
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var locations = new AppLocations(Path.Combine(documents, "Wolverine Tool"), Path.Combine(local, "Wolverine Tool", "Updates"));

            services.AddSingleton(locations);
            services.AddSingleton<ISettingsService, SettingsService>();
            services.AddSingleton<IAppPaths, AppPaths>();
            services.AddSingleton<IAppLog, AppLog>();
            services.AddSingleton<IProfileStore, ProfileStore>();
            services.AddSingleton<ICalibrationStore, CalibrationStore>();
            services.AddSingleton<IBackupService, BackupService>();
            services.AddSingleton<IDataMoveService, DataMoveService>();
            services.AddSingleton<IFirmwareUpdateService, FirmwareUpdateService>();
            services.AddSingleton<IAppUpdateService, AppUpdateService>();
            services.AddSingleton<IDevicePresenceService, DevicePresenceService>();
            services.AddSingleton<IControllerSessionFactory, ControllerSessionFactory>();
            services.AddSingleton<IAppRestartService, AppRestartService>();
            services.AddSingleton<IThemeService, ThemeService>();
            services.AddSingleton<IShellService, ShellService>();
            services.AddSingleton<IWindowFactory, WindowFactory>();
            services.AddTransient<SettingsWindow>();
            services.AddTransient<AboutWindow>();
            services.AddSingleton<MainWindow>();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            this.log?.Write("UNHANDLED (UI): " + e.Exception);
            e.Handled = true;

            // One at a time: a failing timer would open a new message every few seconds.
            if (this.tellingError || this.MainWindow is not { IsLoaded: true } window)
                return;

            this.tellingError = true;

            try
            {
                MessageDialog.Show(window, Loc.F("M.Unexpected", e.Exception.Message), kind: DialogKind.Error);
            }
            finally
            {
                this.tellingError = false;
            }
        }

        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            this.log?.Write("UNHANDLED: " + e.ExceptionObject);
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            this.log?.Write("UNOBSERVED TASK: " + e.Exception);
            e.SetObserved();
        }
    }
}