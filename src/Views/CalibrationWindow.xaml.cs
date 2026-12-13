using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using Windows.Gaming.Input;

using WolverineTool.Helpers;
using WolverineTool.Interfaces;
using WolverineTool.Localization;
using WolverineTool.Models.Calibration;
using WolverineTool.Models.Enums;
using WolverineTool.Services;
using WolverineTool.Services.Calibration;

namespace WolverineTool.Views
{
    /// <summary>
    /// Calibration &amp; input tester. Modal on purpose: while it is open it polls the analog sensors
    /// continuously, so nothing else (slot writes, event-driven re-reads) may talk to the controller.
    /// The calibration in use is backed up before every change and can be restored.
    /// </summary>
    public partial class CalibrationWindow : Window
    {
        /// <summary>Radius of the stick pad and of the dot on it, in pixels.</summary>
        private const double PadRadius = 85;

        private const double DotRadius = 8;

        private static readonly (GamepadButtons Button, string Label)[] Buttons =
        [
            (GamepadButtons.A, "A"), (GamepadButtons.B, "B"), (GamepadButtons.X, "X"), (GamepadButtons.Y, "Y"),
            (GamepadButtons.LeftShoulder, "LB"), (GamepadButtons.RightShoulder, "RB"), (GamepadButtons.LeftThumbstick, "L3"), (GamepadButtons.RightThumbstick, "R3"),
            (GamepadButtons.View, "View"), (GamepadButtons.Menu, "Menu"),
            (GamepadButtons.DPadUp, "↑"), (GamepadButtons.DPadDown, "↓"), (GamepadButtons.DPadLeft, "←"), (GamepadButtons.DPadRight, "→"),
        ];

        /// <summary>Wizard step texts by number of center captures.</summary>
        private static readonly string[] PushDirections = ["Cal.DirRight", "Cal.DirUp", "Cal.DirLeft", "Cal.DirDown"];

        private static readonly SolidColorBrush ChipBorderBrush = FrozenMedia.Brush(Color.FromArgb(0x55, 0x80, 0x80, 0x80));
        private static readonly SolidColorBrush FallbackAccent = FrozenMedia.Brush(0x44, 0xD6, 0x2C);

        private readonly ICalibrationDevice device;
        private readonly ICalibrationStore store;
        private readonly IAppLog log;
        private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromMilliseconds(40) };

        // Display only: steady sensor numbers at rest (see SensorStabilizer).
        private readonly SensorStabilizer[] sensors = [new(), new(), new(), new(), new(), new()];
        private InputState? lastInput;
        private readonly Dictionary<GamepadButtons, Border> chips = [];
        private bool polling;
        private bool saving;
        private CalibrationSet? current;
        private CalibrationTarget? target;
        private StickCalibrator? stick;
        private TriggerCalibrator? trigger;

        public CalibrationWindow(ICalibrationDevice device, ICalibrationStore store, IAppLog log)
        {
            this.device = device;
            this.store = store;
            this.log = log;

            this.InitializeComponent();
            this.CreateButtonChips();

            this.poll.Tick += async (_, _) => await this.PollOnce();
            this.Loaded += this.CalibrationWindow_Loaded;
            this.Closing += (_, e) => e.Cancel = this.saving;
            this.Closed += this.CalibrationWindow_Closed;
            Loc.Changed += this.OnLanguageChanged;
        }

        private string ControllerId => this.device.Id;

        /// <summary>Whole percent (int, so no "-0").</summary>
        private static int Percent(double value)
        {
            return (int)Math.Round(Math.Clamp(value, -1, 1) * 100);
        }

        private static void PlaceDot(FrameworkElement dot, double x, double y)
        {
            Canvas.SetLeft(dot, PadRadius + (Math.Clamp(x, -1, 1) * (PadRadius - DotRadius)) - DotRadius);

            // Razer's GetCurrentReading reports Y with the opposite sign to standard Windows.Gaming.Input
            // (pushing the stick up gives a negative value), so up on screen = negative Y here.
            Canvas.SetTop(dot, PadRadius + (Math.Clamp(y, -1, 1) * (PadRadius - DotRadius)) - DotRadius);
        }

        private static string TargetName(CalibrationTarget target)
        {
            switch (target)
            {
                case CalibrationTarget.LS:
                    return Loc.T("Cal.LeftStick");

                case CalibrationTarget.RS:
                    return Loc.T("Cal.RightStick");

                case CalibrationTarget.LT:
                    return Loc.T("Cal.LeftTrigger");

                default:
                    return Loc.T("Cal.RightTrigger");
            }
        }

        private static string ResultText(bool ok)
        {
            if (ok)
                return Loc.T("Cal.Saved");

            return Loc.T("Cal.SaveFailed");
        }

        private static DialogKind ResultKind(bool ok)
        {
            if (ok)
                return DialogKind.Success;

            return DialogKind.Warning;
        }

        private void CreateButtonChips()
        {
            foreach (var (button, label) in Buttons)
            {
                var chip = new Border
                {
                    Width = 52,
                    Height = 30,
                    CornerRadius = new CornerRadius(6),
                    Margin = new Thickness(0, 0, 6, 6),
                    BorderThickness = new Thickness(1),
                    BorderBrush = ChipBorderBrush,
                    Child = new TextBlock { Text = label, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                };

                this.chips[button] = chip;
                this.ButtonsPanel.Children.Add(chip);
            }
        }

        private async void CalibrationWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await this.LoadCurrent(firstTime: true);
            this.poll.Start();
        }

        private void CalibrationWindow_Closed(object? sender, EventArgs e)
        {
            this.poll.Stop();
            Loc.Changed -= this.OnLanguageChanged;
        }

        private void OnLanguageChanged()
        {
            this.RenderCurrent();
            this.RenderWizard();
        }

        private async Task LoadCurrent(bool firstTime)
        {
            this.current = await this.device.ReadCalibrationAsync();
            this.log.Write($"calibration read: LS {this.current.LeftStick}; RS {this.current.RightStick}; LT {this.current.LeftTrigger}; RT {this.current.RightTrigger}");

            if (firstTime && this.store.SaveFactoryIfMissing(this.ControllerId, this.current))
                this.log.Write($"original calibration saved: {this.store.FactoryFile(this.ControllerId)}");

            this.RenderCurrent();
        }

        private void RenderCurrent()
        {
            this.CurrentGrid.Children.Clear();
            this.CurrentGrid.RowDefinitions.Clear();
            this.AddCurrentRow(Loc.T("Cal.LeftStick"), this.current?.LeftStick);
            this.AddCurrentRow(Loc.T("Cal.RightStick"), this.current?.RightStick);

            // Trigger calibration can't be read on the V3 Pro (the API returns stick data), see CalibrationSet.
            this.AddCurrentRow(Loc.T("Cal.LeftTrigger"), Loc.T("Cal.TriggerNA"));
            this.AddCurrentRow(Loc.T("Cal.RightTrigger"), Loc.T("Cal.TriggerNA"));
            this.FactoryNote.Text = Loc.T("Cal.FactoryNote");
        }

        private void AddCurrentRow(string label, object? value)
        {
            var row = this.CurrentGrid.RowDefinitions.Count;
            this.CurrentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var labelBlock = new TextBlock { Text = label, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 2) };
            var valueBlock = new TextBlock { Text = value?.ToString() ?? "—", FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 2, 0, 2) };
            Grid.SetRow(labelBlock, row);
            Grid.SetRow(valueBlock, row);
            Grid.SetColumn(valueBlock, 1);
            this.CurrentGrid.Children.Add(labelBlock);
            this.CurrentGrid.Children.Add(valueBlock);
        }

        private async Task PollOnce()
        {
            if (this.polling || this.saving)
                return;

            this.polling = true;

            try
            {
                var adc = await this.device.ReadAdcAsync();
                var input = await this.device.ReadInputAsync();

                if (input != null)
                    this.RenderInput(input);

                if (adc != null)
                    this.RenderAdc(adc, DateTime.Now);
            }
            catch (Exception ex)
            {
                this.log.Write("calibration poll failed: " + ex.Message);
            }
            finally
            {
                this.polling = false;
            }
        }

        private void RenderInput(InputState input)
        {
            this.lastInput = input;
            PlaceDot(this.LeftDot, input.LX, input.LY);
            PlaceDot(this.RightDot, input.RX, input.RY);
            this.LtBar.Value = input.LT;
            this.RtBar.Value = input.RT;

            var accent = this.TryFindResource("AccentFillColorDefaultBrush") as Brush ?? FallbackAccent;

            foreach (var (button, chip) in this.chips)
            {
                if (input.Buttons.HasFlag(button))
                    chip.Background = accent;
                else
                    chip.Background = Brushes.Transparent;
            }
        }

        private void RenderAdc(AdcSample adc, DateTime now)
        {
            // Position as games see it (filtered by the firmware, steady at rest), then the raw sensor for calibration.
            var input = this.lastInput;
            var leftSensor = Loc.F("Cal.Raw", this.sensors[0].Update(adc.LX), this.sensors[1].Update(adc.LY));
            var rightSensor = Loc.F("Cal.Raw", this.sensors[2].Update(adc.RX), this.sensors[3].Update(adc.RY));
            var ltSensor = Loc.F("Cal.RawTrig", this.sensors[4].Update(adc.LT));
            var rtSensor = Loc.F("Cal.RawTrig", this.sensors[5].Update(adc.RT));

            if (input == null)
            {
                this.LeftRaw.Text = leftSensor;
                this.RightRaw.Text = rightSensor;
                this.LtRaw.Text = ltSensor;
                this.RtRaw.Text = rtSensor;
            }
            else
            {
                // Razer's reading has up = negative Y; shown with up = positive like everywhere else.
                this.LeftRaw.Text = Loc.F("Cal.Position", Percent(input.LX), Percent(-input.LY)) + "\n" + leftSensor;
                this.RightRaw.Text = Loc.F("Cal.Position", Percent(input.RX), Percent(-input.RY)) + "\n" + rightSensor;
                this.LtRaw.Text = Loc.F("Cal.TriggerPosition", Percent(input.LT)) + "\n" + ltSensor;
                this.RtRaw.Text = Loc.F("Cal.TriggerPosition", Percent(input.RT)) + "\n" + rtSensor;
            }

            switch (this.target)
            {
                case CalibrationTarget.LS:
                    this.stick?.Feed(adc.LX, adc.LY, now);
                    break;

                case CalibrationTarget.RS:
                    this.stick?.Feed(adc.RX, adc.RY, now);
                    break;

                case CalibrationTarget.LT:
                    this.trigger?.Feed(adc.LT, now);
                    break;

                case CalibrationTarget.RT:
                    this.trigger?.Feed(adc.RT, now);
                    break;

                default:
                    return;
            }

            this.RenderWizard();
        }

        private void Start_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is string tag && Enum.TryParse<CalibrationTarget>(tag, out var selected))
                this.StartWizard(selected);
        }

        private void StartWizard(CalibrationTarget selected)
        {
            // Not supported on this controller.
            if (selected is CalibrationTarget.LT or CalibrationTarget.RT)
                return;

            this.target = selected;

            // Judge movement against this stick's current calibration (its real travel).
            this.stick = new StickCalibrator(this.CurrentStick(selected));
            this.trigger = null;
            this.WizardCard.Visibility = Visibility.Visible;
            this.StartButtons.IsEnabled = false;
            this.log.Write($"calibration wizard started: {selected}");
            this.RenderWizard();
        }

        private StickCal? CurrentStick(CalibrationTarget selected)
        {
            if (selected == CalibrationTarget.LS)
                return this.current?.LeftStick;

            return this.current?.RightStick;
        }

        private TriggerCal? CurrentTrigger(CalibrationTarget selected)
        {
            if (selected == CalibrationTarget.LT)
                return this.current?.LeftTrigger;

            return this.current?.RightTrigger;
        }

        private void StartOver_Click(object sender, RoutedEventArgs e)
        {
            if (this.target is { } selected)
                this.StartWizard(selected);
        }

        private void CancelWizard_Click(object sender, RoutedEventArgs e)
        {
            this.StopWizard();
        }

        private void StopWizard()
        {
            this.target = null;
            this.stick = null;
            this.trigger = null;
            this.WizardCard.Visibility = Visibility.Collapsed;
            this.StartButtons.IsEnabled = true;
            this.SaveButton.IsEnabled = false;
        }

        private void RenderWizard()
        {
            if (this.target is not { } selected)
                return;

            this.WizardTitle.Text = Loc.F("Cal.WizardTitle", TargetName(selected));
            this.SaveButton.IsEnabled = false;
            this.WizardDetail.Text = string.Empty;

            if (this.stick != null)
                this.RenderStickWizard(this.stick, selected);
            else if (this.trigger != null)
                this.RenderTriggerWizard(this.trigger, selected);
        }

        private void RenderStickWizard(StickCalibrator calibrator, CalibrationTarget selected)
        {
            switch (calibrator.State)
            {
                case StickCalibrationPhase.PushToEdge:
                    var direction = Loc.T(PushDirections[Math.Min(calibrator.CenterCaptures, PushDirections.Length - 1)]);
                    this.WizardStep.Text = Loc.F("Cal.StickPush", direction, calibrator.CenterCaptures + 1, StickCalibrator.RequiredCenterCaptures);
                    break;

                case StickCalibrationPhase.ReturnToCenter:
                case StickCalibrationPhase.Settling:
                    this.WizardStep.Text = Loc.T("Cal.StickWait");
                    break;

                case StickCalibrationPhase.Rotate:
                    this.WizardStep.Text = Loc.F("Cal.StickRotate", calibrator.Rotations, StickCalibrator.RequiredRotations);
                    break;

                case StickCalibrationPhase.Done:
                    this.WizardStep.Text = Loc.F("Cal.Done", calibrator.Result);
                    this.WizardDetail.Text = Loc.F("Cal.Before", this.CurrentStick(selected));
                    this.SaveButton.IsEnabled = true;
                    break;

                default:
                    this.WizardStep.Text = Loc.T(calibrator.FailureKey ?? "Cal.ErrRange");
                    break;
            }

            this.WizardProgress.Value = calibrator.Progress;
        }

        private void RenderTriggerWizard(TriggerCalibrator calibrator, CalibrationTarget selected)
        {
            switch (calibrator.State)
            {
                case TriggerCalibrationPhase.Rest:
                    this.WizardStep.Text = Loc.T("Cal.TrigRelease");
                    break;

                case TriggerCalibrationPhase.Press:
                    this.WizardStep.Text = Loc.T("Cal.TrigPress");
                    break;

                case TriggerCalibrationPhase.Hold:
                    this.WizardStep.Text = Loc.T("Cal.TrigHold");
                    break;

                case TriggerCalibrationPhase.Release:
                    this.WizardStep.Text = Loc.T("Cal.TrigLetGo");
                    break;

                case TriggerCalibrationPhase.Done:
                    this.WizardStep.Text = Loc.F("Cal.Done", calibrator.Result);
                    this.WizardDetail.Text = Loc.F("Cal.Before", this.CurrentTrigger(selected));
                    this.SaveButton.IsEnabled = true;
                    break;

                default:
                    this.WizardStep.Text = Loc.T(calibrator.FailureKey ?? "Cal.ErrRange");
                    break;
            }

            this.WizardProgress.Value = calibrator.Progress;
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (this.target is not { } selected)
                return;

            this.saving = true;
            this.SaveButton.IsEnabled = false;

            try
            {
                // Back up what is on the controller right now, then write + verify.
                var before = await this.device.ReadCalibrationAsync();
                var file = this.store.SaveHistory(this.ControllerId, $"before-{selected}", before);
                this.log.Write($"calibration backup: {file}");

                var ok = await this.WriteResult(selected);
                this.log.Write($"calibration {selected} saved: {ok}");
                await this.LoadCurrent(firstTime: false);
                this.StopWizard();
                MessageDialog.Show(this, ResultText(ok), kind: ResultKind(ok));
            }
            finally
            {
                this.saving = false;
            }
        }

        private Task<bool> WriteResult(CalibrationTarget selected)
        {
            var stickResult = this.stick?.Result;
            var triggerResult = this.trigger?.Result;

            switch (selected)
            {
                case CalibrationTarget.LS when stickResult != null:
                    return this.device.WriteStickCalibrationAsync(1, stickResult);

                case CalibrationTarget.RS when stickResult != null:
                    return this.device.WriteStickCalibrationAsync(2, stickResult);

                case CalibrationTarget.LT when triggerResult != null:
                    return this.device.WriteTriggerCalibrationAsync(1, triggerResult);

                case CalibrationTarget.RT when triggerResult != null:
                    return this.device.WriteTriggerCalibrationAsync(2, triggerResult);

                default:
                    return Task.FromResult(false);
            }
        }

        private async void RestoreFactory_Click(object sender, RoutedEventArgs e)
        {
            await this.Restore(this.store.LoadFactory(this.ControllerId), Loc.T("Cal.FactoryName"));
        }

        private async void RestorePrevious_Click(object sender, RoutedEventArgs e)
        {
            await this.Restore(this.store.LoadLatestBefore(this.ControllerId), Loc.T("Cal.PreviousName"));
        }

        private async Task Restore(CalibrationSet? set, string name)
        {
            if (set == null)
            {
                MessageDialog.Show(this, Loc.T("Cal.NoBackup"));

                return;
            }

            var details = $"{Loc.T("Cal.LeftStick")}: {set.LeftStick}\n{Loc.T("Cal.RightStick")}: {set.RightStick}";

            if (MessageDialog.Show(this, Loc.F("Cal.RestoreConfirm", name, details), DialogButtons.OkCancel, DialogKind.Question, primaryText: Loc.T("Cal.RestoreBtn")) != DialogAnswer.Ok)
                return;

            this.saving = true;

            try
            {
                var before = await this.device.ReadCalibrationAsync();
                this.store.SaveHistory(this.ControllerId, "before-restore", before);
                var ok = true;

                // Sticks only: trigger calibration isn't readable on this controller, so backups don't contain it.
                if (set.LeftStick is { IsPlausible: true } left)
                    ok &= await this.device.WriteStickCalibrationAsync(1, left);

                if (set.RightStick is { IsPlausible: true } right)
                    ok &= await this.device.WriteStickCalibrationAsync(2, right);

                this.log.Write($"calibration restored ({name}): {ok}");
                await this.LoadCurrent(firstTime: false);

                if (ok)
                    MessageDialog.Show(this, Loc.T("Cal.Restored"), kind: DialogKind.Success);
                else
                    MessageDialog.Show(this, Loc.T("Cal.SaveFailed"), kind: DialogKind.Warning);
            }
            finally
            {
                this.saving = false;
            }
        }
    }
}