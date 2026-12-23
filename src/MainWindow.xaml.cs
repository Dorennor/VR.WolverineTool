using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.ViewModels;
using VR.WolverineTool.Views;

namespace VR.WolverineTool
{
    /// <summary>
    /// Connection, slots, library and profile editor. Split by area: MainWindow.Connection, .Slots, .Library, .Editor, .Session.
    /// This file: construction, status line and shared helpers.
    /// </summary>
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        /// <summary>The on-screen log keeps the last lines only (the file has everything).</summary>
        private const int MaxLogLines = 3000;

        private const int KeptLogLines = 2000;

        private static readonly SolidColorBrush HealthyBrush = FrozenMedia.Brush(0x3F, 0xB9, 0x50);
        private static readonly SolidColorBrush BadBrush = FrozenMedia.Brush(0xE8, 0x4A, 0x4A);
        private static readonly SolidColorBrush WaitingBrush = FrozenMedia.Brush(0xE0, 0x9A, 0x20);
        private static readonly SolidColorBrush NeutralBrush = FrozenMedia.Brush(0x90, 0x90, 0x90);

        private readonly IProfileStore store;
        private readonly ISettingsService settings;
        private readonly IAppPaths paths;
        private readonly IAppLog log;
        private readonly IBackupService backup;
        private readonly IDataMoveService dataMove;
        private readonly IFirmwareUpdateService firmwareUpdates;
        private readonly IAppUpdateService appUpdates;
        private readonly IDevicePresenceService presenceService;
        private readonly IControllerSessionFactory deviceFactory;
        private readonly IAppRestartService restart;
        private readonly IShellService shell;
        private readonly IWindowFactory windows;
        private readonly List<string> customColors;
        private readonly ListCollectionView libraryView;

        private IControllerSession? device;
        private bool healthy;
        private int busyActions;
        private int logLines;

        // Status texts are kept as functions so they can be re-rendered when the language changes.
        private ConnectionState statusState = ConnectionState.Starting;

        private Func<string> statusText = () => Loc.T("H.Starting");
        private Func<string> statusDetail = () => string.Empty;

        public MainWindow(
            IProfileStore store,
            ISettingsService settings,
            IAppPaths paths,
            IAppLog log,
            IBackupService backup,
            IDataMoveService dataMove,
            IFirmwareUpdateService firmwareUpdates,
            IAppUpdateService appUpdates,
            IDevicePresenceService presenceService,
            IControllerSessionFactory deviceFactory,
            IAppRestartService restart,
            IShellService shell,
            IWindowFactory windows)
        {
            this.store = store;
            this.settings = settings;
            this.paths = paths;
            this.log = log;
            this.backup = backup;
            this.dataMove = dataMove;
            this.firmwareUpdates = firmwareUpdates;
            this.appUpdates = appUpdates;
            this.presenceService = presenceService;
            this.deviceFactory = deviceFactory;
            this.restart = restart;
            this.shell = shell;
            this.windows = windows;

            this.InitializeComponent();
            this.DataContext = this;
            this.SlotsList.ItemsSource = this.Slots;

            // The library list gets its own view: filtering it must not hide profiles in the slot pickers.
            this.libraryView = new ListCollectionView(this.Library) { Filter = this.LibraryFilter };
            this.LibraryList.ItemsSource = this.libraryView;
            this.Library.CollectionChanged += (_, _) => this.UpdateLibraryCount();
            this.PreviewKeyDown += this.MainWindow_PreviewKeyDown;

            foreach (var slot in this.Slots)
                slot.PropertyChanged += this.Slot_PropertyChanged;

            this.customColors = store.LoadCustomColors();
            this.CustomColorBox.TextChanged += (_, _) => this.UpdateCustomColorPreview();
            log.Line += this.OnLogLine;
            restart.Register(this.ConfirmDiscardEdits, this.SaveSession);
            Loc.Changed += this.OnLanguageChanged;
            this.session = this.LoadSession();
            this.ApplySessionBounds();
            Application.Current.Activated += (_, _) => this.OnAppActivated();
            Application.Current.Deactivated += (_, _) => this.OnAppDeactivated();
            this.Loaded += this.MainWindow_Loaded;
            this.Closing += this.MainWindow_Closing;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<Profile> Library { get; } = [];

        public ObservableCollection<SlotViewModel> Slots { get; } =
        [
            new SlotViewModel { Slot = 1, Shortcut = "O + A" },
            new SlotViewModel { Slot = 2, Shortcut = "O + B" },
            new SlotViewModel { Slot = 3, Shortcut = "O + X" },
            new SlotViewModel { Slot = 4, Shortcut = "O + Y" },
        ];

        /// <summary>An action is using the controller.</summary>
        private bool IsBusy => this.busyActions > 0;

        public bool CanRead => this.device != null && !this.IsBusy;

        public bool CanWrite => this.device != null && this.device.CanWrite && this.healthy && !this.IsBusy;

        /// <summary>
        /// In Xbox mode Windows passes the controller's replies on ONLY to the process that owns the foreground window. So the
        /// controller is touched only while a window of the app is active; anything that comes up in the background waits until
        /// the user comes back.
        /// </summary>
        private static bool AppInForeground => Application.Current.Windows.OfType<Window>().Any(w => w.IsActive);

        private static SolidColorBrush StatusBrush(ConnectionState state)
        {
            switch (state)
            {
                case ConnectionState.Healthy:
                    return HealthyBrush;

                case ConnectionState.Bad:
                case ConnectionState.Absent:
                    return BadBrush;

                case ConnectionState.Checking:
                case ConnectionState.Waiting:
                    return WaitingBrush;

                default:
                    return NeutralBrush;
            }
        }

        private void Raise([CallerMemberName] string? name = null)
        {
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        /// <summary>Re-evaluate what the buttons may do after the device, health or busy state changed.</summary>
        private void RaiseCaps()
        {
            this.Raise(nameof(this.CanRead));
            this.Raise(nameof(this.CanWrite));
            this.ReadAllButton.IsEnabled = this.CanRead;
            this.WriteAllButton.IsEnabled = this.CanWrite;
            this.RecheckButton.IsEnabled = this.device != null && !this.IsBusy;

            // Reconnecting would cut the write in half.
            this.ReconnectButton.IsEnabled = !this.writing;

            // The controller name only exists in Xbox mode.
            this.RenameControllerButton.IsEnabled = this.CanWrite && this.device is { Mode: ControllerMode.Xbox };
            this.ControllerNameBox.IsEnabled = this.CanWrite && this.device is { Mode: ControllerMode.Xbox };

            if (this.device is { Mode: ControllerMode.Pc })
                this.ControllerNamePanel.ToolTip = Loc.T("Tip.NameXboxOnly");
            else
                this.ControllerNamePanel.ToolTip = null;

            this.CalibrationButton.IsEnabled = this.CanWrite && this.device is ICalibrationDevice;
            this.UpdateGlobalPollingCaps();
        }

        /// <summary>
        /// Runs an action on the controller with the buttons locked. Counted, because an action of a lost connection may still
        /// be ending while the next connection has started its own.
        /// </summary>
        private async Task RunBusyAsync(Func<Task> action)
        {
            this.busyActions++;
            this.RaiseCaps();

            try
            {
                await action();
            }
            catch (ObjectDisposedException)
            {
                this.Log("the controller went away in the middle of an action");
            }
            finally
            {
                this.busyActions--;
                this.RaiseCaps();
            }
        }

        private void Log(string message)
        {
            this.log.Write(message);
        }

        private DialogAnswer Ask(string message, DialogButtons buttons = DialogButtons.OkCancel, DialogKind kind = DialogKind.Question, string? primary = null)
        {
            return MessageDialog.Show(this, message, buttons, kind, primaryText: primary);
        }

        private void Tell(string message, DialogKind kind = DialogKind.Info)
        {
            MessageDialog.Show(this, message, DialogButtons.Ok, kind);
        }

        private void SetStatus(ConnectionState state, Func<string> text, Func<string> detail)
        {
            this.statusState = state;
            this.statusText = text;
            this.statusDetail = detail;
            this.StatusText.Text = text();
            this.StatusDetail.Text = detail();
            this.StatusDot.Fill = StatusBrush(state);
        }

        private void SetStatus(ConnectionState state, string textKey, string detailKey)
        {
            this.SetStatus(state, () => Loc.T(textKey), () => Loc.T(detailKey));
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control)
                return;

            // Ctrl+F is being recorded as an M-button binding.
            if (Keyboard.FocusedElement is FrameworkElement { DataContext: MappingEntry { Capturing: true } })
                return;

            this.LibrarySearchBox.Focus();
            this.LibrarySearchBox.SelectAll();
            e.Handled = true;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // The controller only talks to the app in front — make sure that's us.
            this.Activate();
            this.Startup();
        }

        private void Slot_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SlotViewModel.State))
                this.RefreshSlotsWarning();
        }

        private void OnLogLine(string line)
        {
            this.Dispatcher.BeginInvoke(() =>
            {
                this.LogBox.AppendText(line + Environment.NewLine);
                this.logLines++;

                // Counted here: the box's own LineCount is -1 while the log panel is collapsed.
                if (this.logLines > MaxLogLines)
                {
                    this.LogBox.Text = string.Join(Environment.NewLine, this.LogBox.Text.Split(Environment.NewLine).TakeLast(KeptLogLines));
                    this.logLines = KeptLogLines;
                }

                this.LogBox.ScrollToEnd();
            });
        }

        /// <summary>A collapsed box can't scroll: jump to the newest line once the panel has been laid out.</summary>
        private void LogExpander_Expanded(object sender, RoutedEventArgs e)
        {
            this.Dispatcher.BeginInvoke(this.LogBox.ScrollToEnd, DispatcherPriority.Loaded);
        }

        /// <summary>Runtime language switch: re-render every text that is built in code.</summary>
        private void OnLanguageChanged()
        {
            this.StatusText.Text = this.statusText();
            this.StatusDetail.Text = this.statusDetail();

            if (this.device != null)
                this.RenderDeviceInfo();

            this.UpdateFirmwareNotice();

            // During a download the button shows its progress.
            if (this.UpdateButton.IsEnabled)
                this.ShowAppUpdate(this.appUpdate);

            foreach (var slot in this.Slots)
            {
                if (slot.State == SlotState.ReadFailed)
                    slot.Detail = Loc.T("Slot.GarbageDetail");
                else
                    this.UpdateSlotState(slot);
            }

            this.RefreshSlotsWarning();

            foreach (var profile in this.Library)
                profile.RefreshTexts();

            this.RebuildColorList();
            this.UpdateSourceText();
            this.Log($"language switched to {Loc.Current}");
        }

        private void Startup()
        {
            var current = this.settings.Current;
            this.Log($"Wolverine Tool {AppVersion.Current} started. Data: {this.paths.DataDir}  Language: {Loc.Current}  Theme: {current.Theme}  Verbose: {current.VerboseLogging}");

            // Finish a data-folder move (delete the verified old copy).
            this.dataMove.RunPendingCleanup();
            this.LoadLibrary();
            this.AutoImportIfEmpty();
            this.ApplySessionEditor();

            // Before the first presence check, which may already show "no controller" or connect in PC mode.
            this.SetStatus(ConnectionState.Waiting, "S.Searching", "S.SearchingDetail");
            this.StartBackgroundChecks();
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            var window = this.windows.CreateSettingsWindow();
            window.Owner = this;
            window.ShowDialog();
        }

        /// <summary>Calibration &amp; input tester. While it is open the main window doesn't touch the controller.</summary>
        private void Calibration_Click(object sender, RoutedEventArgs e)
        {
            if (this.device is not ICalibrationDevice calibration || !this.healthy)
                return;

            _ = this.RunBusyAsync(() =>
            {
                var window = this.windows.CreateCalibrationWindow(calibration);
                window.Owner = this;
                window.ShowDialog();

                return Task.CompletedTask;
            });
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (this.writing)
            {
                // Don't let Alt+F4 / the close button cut a write in half.
                e.Cancel = true;
                this.Tell(Loc.T("M.WriteInProgress"), DialogKind.Warning);

                return;
            }

            // On a restart the unsaved edits were saved as a draft for the next start.
            if (this.restarting)
                return;

            if (!this.ConfirmDiscardEdits())
                e.Cancel = true;
        }
    }
}