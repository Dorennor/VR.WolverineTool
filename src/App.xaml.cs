using System.IO;
using System.Windows;
using System.Windows.Threading;

using Microsoft.Extensions.DependencyInjection;

using WolverineTool.Helpers;
using WolverineTool.Interfaces;
using WolverineTool.Localization;
using WolverineTool.Models.Settings;
using WolverineTool.Services;
using WolverineTool.Services.Ui;
using WolverineTool.Views;

namespace WolverineTool
{
    public partial class App : Application
    {
        private ServiceProvider? serviceProvider;
        private IAppLog? log;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var services = new ServiceCollection();
            ConfigureServices(services);
            this.serviceProvider = services.BuildServiceProvider();

            var settings = this.serviceProvider.GetRequiredService<ISettingsService>();
            this.log = this.serviceProvider.GetRequiredService<IAppLog>();
            settings.Load();
            this.serviceProvider.GetRequiredService<IDataMoveService>().MigrateLegacyData();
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
            var locations = new AppLocations(Path.Combine(documents, "Wolverine Tool"), Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..")));

            services.AddSingleton(locations);
            services.AddSingleton<ISettingsService, SettingsService>();
            services.AddSingleton<IAppPaths, AppPaths>();
            services.AddSingleton<IAppLog, AppLog>();
            services.AddSingleton<IProfileStore, ProfileStore>();
            services.AddSingleton<ICalibrationStore, CalibrationStore>();
            services.AddSingleton<IBackupService, BackupService>();
            services.AddSingleton<IDataMoveService, DataMoveService>();
            services.AddSingleton<IFirmwareUpdateService, FirmwareUpdateService>();
            services.AddSingleton<IDevicePresenceService, DevicePresenceService>();
            services.AddSingleton<IControllerSessionFactory, ControllerSessionFactory>();
            services.AddSingleton<IAppRestartService, AppRestartService>();
            services.AddSingleton<IThemeService, ThemeService>();
            services.AddSingleton<IShellService, ShellService>();
            services.AddSingleton<IWindowFactory, WindowFactory>();
            services.AddTransient<SettingsWindow>();
            services.AddSingleton<MainWindow>();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            this.log?.Write("UNHANDLED (UI): " + e.Exception);
            e.Handled = true;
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