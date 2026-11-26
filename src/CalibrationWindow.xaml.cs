using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WolverineTool.Device;
using WolverineTool.Dialogs;
using WolverineTool.Localization;
using WolverineTool.Storage;
using GB = Windows.Gaming.Input.GamepadButtons;

namespace WolverineTool;

/// <summary>
/// Calibration &amp; input tester. Modal on purpose: while it is open it polls the analog sensors
/// continuously, so nothing else (slot writes, event-driven re-reads) may talk to the controller.
/// The calibration in use is backed up before every change and can be restored.
/// </summary>
public partial class CalibrationWindow : Window
{
    private readonly WolverineDevice _device;
    private readonly string _controllerId;
    private readonly CalibrationStore _store;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private bool _polling;
    private CalibrationSet? _current;

    private enum Target { LS, RS, LT, RT }
    private Target? _target;
    private StickCalibrator? _stick;
    private TriggerCalibrator? _trigger;
    private bool _saving;

    private readonly (GB Button, string Label)[] _buttons =
    [
        (GB.A, "A"), (GB.B, "B"), (GB.X, "X"), (GB.Y, "Y"),
        (GB.LeftShoulder, "LB"), (GB.RightShoulder, "RB"), (GB.LeftThumbstick, "L3"), (GB.RightThumbstick, "R3"),
        (GB.View, "View"), (GB.Menu, "Menu"),
        (GB.DPadUp, "↑"), (GB.DPadDown, "↓"), (GB.DPadLeft, "←"), (GB.DPadRight, "→"),
    ];
    private readonly Dictionary<GB, Border> _chips = new();

    public CalibrationWindow(WolverineDevice device, string controllerId, CalibrationStore store)
    {
        InitializeComponent();
        _device = device;
        _controllerId = controllerId;
        _store = store;

        foreach (var (b, label) in _buttons)
        {
            var chip = new Border
            {
                Width = 52, Height = 30, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 6, 6),
                BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80)),
                Child = new TextBlock { Text = label, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            _chips[b] = chip;
            ButtonsPanel.Children.Add(chip);
        }

        _poll.Tick += async (_, _) => await PollOnce();
        Loaded += async (_, _) => { await LoadCurrent(firstTime: true); _poll.Start(); };
        Closing += (_, e) => { if (_saving) e.Cancel = true; };
        Closed += (_, _) => _poll.Stop();
        Loc.Changed += OnLanguageChanged;
        Closed += (_, _) => Loc.Changed -= OnLanguageChanged;
    }

    private void OnLanguageChanged() { RenderCurrent(); RenderWizard(); }

    // ------------------------------------------------------------------ current calibration

    private async Task LoadCurrent(bool firstTime)
    {
        _current = await _device.ReadCalibrationAsync();
        AppLog.Write($"calibration read: LS {_current.LeftStick}; RS {_current.RightStick}; LT {_current.LeftTrigger}; RT {_current.RightTrigger}");
        if (firstTime && _store.SaveFactoryIfMissing(_controllerId, _current))
            AppLog.Write($"original calibration saved: {_store.FactoryFile(_controllerId)}");
        RenderCurrent();
    }

    private void RenderCurrent()
    {
        CurrentGrid.Children.Clear();
        CurrentGrid.RowDefinitions.Clear();
        void Row(string label, object? value)
        {
            int r = CurrentGrid.RowDefinitions.Count;
            CurrentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = new TextBlock { Text = label, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 2) };
            var t = new TextBlock { Text = value?.ToString() ?? "—", FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 2, 0, 2) };
            Grid.SetRow(l, r); Grid.SetRow(t, r); Grid.SetColumn(t, 1);
            CurrentGrid.Children.Add(l); CurrentGrid.Children.Add(t);
        }
        Row(Loc.T("Cal.LeftStick"), _current?.LeftStick);
        Row(Loc.T("Cal.RightStick"), _current?.RightStick);
        Row(Loc.T("Cal.LeftTrigger"), _current?.LeftTrigger);
        Row(Loc.T("Cal.RightTrigger"), _current?.RightTrigger);
        FactoryNote.Text = Loc.T("Cal.FactoryNote");
    }

    // ------------------------------------------------------------------ live polling

    private async Task PollOnce()
    {
        if (_polling || _saving) return;
        _polling = true;
        try
        {
            var adc = await _device.ReadAdcAsync();
            var input = await _device.ReadInputAsync();
            var now = DateTime.Now;

            if (input != null)
            {
                PlaceDot(LeftDot, input.LX, input.LY);
                PlaceDot(RightDot, input.RX, input.RY);
                LtBar.Value = input.LT;
                RtBar.Value = input.RT;
                var accent = (Brush?)TryFindResource("AccentFillColorDefaultBrush") ?? new SolidColorBrush(Color.FromRgb(0x44, 0xD6, 0x2C));
                foreach (var (b, chip) in _chips)
                    chip.Background = input.Buttons.HasFlag(b) ? accent : Brushes.Transparent;
            }
            if (adc != null)
            {
                LeftRaw.Text = Loc.F("Cal.Raw", adc.LX, adc.LY);
                RightRaw.Text = Loc.F("Cal.Raw", adc.RX, adc.RY);
                LtRaw.Text = Loc.F("Cal.RawTrig", adc.LT);
                RtRaw.Text = Loc.F("Cal.RawTrig", adc.RT);

                switch (_target)
                {
                    case Target.LS: _stick?.Feed(adc.LX, adc.LY, now); break;
                    case Target.RS: _stick?.Feed(adc.RX, adc.RY, now); break;
                    case Target.LT: _trigger?.Feed(adc.LT, now); break;
                    case Target.RT: _trigger?.Feed(adc.RT, now); break;
                }
                if (_target != null) RenderWizard();
            }
        }
        catch (Exception ex) { AppLog.Write("calibration poll failed: " + ex.Message); }
        finally { _polling = false; }
    }

    private static void PlaceDot(FrameworkElement dot, double x, double y)
    {
        const double r = 85, d = 8;
        Canvas.SetLeft(dot, r + Math.Clamp(x, -1, 1) * (r - d) - d);
        // Razer's GetCurrentReading reports Y with the opposite sign to standard Windows.Gaming.Input
        // (pushing the stick up gives a negative value), so up on screen = negative Y here.
        Canvas.SetTop(dot, r + Math.Clamp(y, -1, 1) * (r - d) - d);
    }

    // ------------------------------------------------------------------ wizard

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string tag || !Enum.TryParse<Target>(tag, out var t)) return;
        StartWizard(t);
    }

    private void StartWizard(Target t)
    {
        _target = t;
        _stick = t is Target.LS or Target.RS ? new StickCalibrator() : null;
        _trigger = t is Target.LT or Target.RT ? new TriggerCalibrator() : null;
        WizardCard.Visibility = Visibility.Visible;
        StartButtons.IsEnabled = false;
        AppLog.Write($"calibration wizard started: {t}");
        RenderWizard();
    }

    private void StartOver_Click(object sender, RoutedEventArgs e) { if (_target is { } t) StartWizard(t); }

    private void CancelWizard_Click(object sender, RoutedEventArgs e) => StopWizard();

    private void StopWizard()
    {
        _target = null; _stick = null; _trigger = null;
        WizardCard.Visibility = Visibility.Collapsed;
        StartButtons.IsEnabled = true;
        SaveButton.IsEnabled = false;
    }

    private string TargetName(Target t) => Loc.T(t switch
    {
        Target.LS => "Cal.LeftStick", Target.RS => "Cal.RightStick", Target.LT => "Cal.LeftTrigger", _ => "Cal.RightTrigger",
    });

    private void RenderWizard()
    {
        if (_target is not { } t) return;
        WizardTitle.Text = Loc.F("Cal.WizardTitle", TargetName(t));
        SaveButton.IsEnabled = false;
        WizardDetail.Text = "";

        if (_stick is { } s)
        {
            string[] dirs = ["Cal.DirRight", "Cal.DirUp", "Cal.DirLeft", "Cal.DirDown"];
            switch (s.State)
            {
                case StickCalibrator.Phase.PushToEdge:
                    WizardStep.Text = Loc.F("Cal.StickPush", Loc.T(dirs[Math.Min(s.CenterCaptures, 3)]), s.CenterCaptures + 1, StickCalibrator.RequiredCenterCaptures);
                    break;
                case StickCalibrator.Phase.ReturnToCenter:
                case StickCalibrator.Phase.Settling:
                    WizardStep.Text = Loc.T("Cal.StickWait");
                    break;
                case StickCalibrator.Phase.Rotate:
                    WizardStep.Text = Loc.F("Cal.StickRotate", s.Rotations, StickCalibrator.RequiredRotations);
                    break;
                case StickCalibrator.Phase.Done:
                    WizardStep.Text = Loc.F("Cal.Done", s.Result);
                    WizardDetail.Text = Loc.F("Cal.Before", t == Target.LS ? _current?.LeftStick : _current?.RightStick);
                    SaveButton.IsEnabled = true;
                    break;
                case StickCalibrator.Phase.Failed:
                    WizardStep.Text = Loc.T(s.FailureKey ?? "Cal.ErrRange");
                    break;
            }
            var centering = (double)s.CenterCaptures / StickCalibrator.RequiredCenterCaptures;
            var rotating = (s.Rotations + s.SectorsHit / 8.0) / StickCalibrator.RequiredRotations;
            WizardProgress.Value = s.State == StickCalibrator.Phase.Done ? 1 : 0.4 * centering + 0.6 * Math.Min(1, rotating);
        }
        else if (_trigger is { } tr)
        {
            WizardStep.Text = tr.State switch
            {
                TriggerCalibrator.Phase.Rest => Loc.T("Cal.TrigRelease"),
                TriggerCalibrator.Phase.Press => Loc.T("Cal.TrigPress"),
                TriggerCalibrator.Phase.Hold => Loc.T("Cal.TrigHold"),
                TriggerCalibrator.Phase.Release => Loc.T("Cal.TrigLetGo"),
                TriggerCalibrator.Phase.Done => Loc.F("Cal.Done", tr.Result),
                _ => Loc.T(tr.FailureKey ?? "Cal.ErrRange"),
            };
            WizardProgress.Value = tr.State switch
            {
                TriggerCalibrator.Phase.Rest => 0.05,
                TriggerCalibrator.Phase.Press => 0.2,
                TriggerCalibrator.Phase.Hold => 0.2 + 0.6 * tr.HoldProgress,
                TriggerCalibrator.Phase.Release => 0.85,
                TriggerCalibrator.Phase.Done => 1,
                _ => 0,
            };
            if (tr.State == TriggerCalibrator.Phase.Done)
            {
                WizardDetail.Text = Loc.F("Cal.Before", t == Target.LT ? _current?.LeftTrigger : _current?.RightTrigger);
                SaveButton.IsEnabled = true;
            }
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_target is not { } t) return;
        _saving = true;
        SaveButton.IsEnabled = false;
        try
        {
            // back up what is on the controller right now, then write + verify
            var before = await _device.ReadCalibrationAsync();
            var file = _store.SaveHistory(_controllerId, $"before-{t}", before);
            AppLog.Write($"calibration backup: {file}");

            bool ok = t switch
            {
                Target.LS when _stick?.Result is { } c => await _device.WriteStickCalibrationAsync(1, c),
                Target.RS when _stick?.Result is { } c => await _device.WriteStickCalibrationAsync(2, c),
                Target.LT when _trigger?.Result is { } c => await _device.WriteTriggerCalibrationAsync(1, c),
                Target.RT when _trigger?.Result is { } c => await _device.WriteTriggerCalibrationAsync(2, c),
                _ => false,
            };
            AppLog.Write($"calibration {t} saved: {ok}");
            await LoadCurrent(firstTime: false);
            StopWizard();
            MessageDialog.Show(this, Loc.T(ok ? "Cal.Saved" : "Cal.SaveFailed"), kind: ok ? DialogKind.Success : DialogKind.Warning);
        }
        finally { _saving = false; }
    }

    // ------------------------------------------------------------------ restore

    private async void RestoreFactory_Click(object sender, RoutedEventArgs e) =>
        await Restore(_store.LoadFactory(_controllerId), Loc.T("Cal.FactoryName"));

    private async void RestorePrevious_Click(object sender, RoutedEventArgs e) =>
        await Restore(_store.LoadLatestBefore(_controllerId), Loc.T("Cal.PreviousName"));

    private async Task Restore(CalibrationSet? set, string name)
    {
        if (set == null) { MessageDialog.Show(this, Loc.T("Cal.NoBackup")); return; }
        var details = $"{Loc.T("Cal.LeftStick")}: {set.LeftStick}\n{Loc.T("Cal.RightStick")}: {set.RightStick}\n" +
                      $"{Loc.T("Cal.LeftTrigger")}: {set.LeftTrigger}\n{Loc.T("Cal.RightTrigger")}: {set.RightTrigger}";
        if (MessageDialog.Show(this, Loc.F("Cal.RestoreConfirm", name, details), DialogButtons.OkCancel, DialogKind.Question,
                primaryText: Loc.T("Cal.RestoreBtn")) != DialogAnswer.Ok) return;

        _saving = true;
        try
        {
            var before = await _device.ReadCalibrationAsync();
            _store.SaveHistory(_controllerId, "before-restore", before);
            bool ok = true;
            if (set.LeftStick is { IsPlausible: true } ls) ok &= await _device.WriteStickCalibrationAsync(1, ls);
            if (set.RightStick is { IsPlausible: true } rs) ok &= await _device.WriteStickCalibrationAsync(2, rs);
            if (set.LeftTrigger is { IsPlausible: true } lt) ok &= await _device.WriteTriggerCalibrationAsync(1, lt);
            if (set.RightTrigger is { IsPlausible: true } rt) ok &= await _device.WriteTriggerCalibrationAsync(2, rt);
            AppLog.Write($"calibration restored ({name}): {ok}");
            await LoadCurrent(firstTime: false);
            MessageDialog.Show(this, Loc.T(ok ? "Cal.Restored" : "Cal.SaveFailed"), kind: ok ? DialogKind.Success : DialogKind.Warning);
        }
        finally { _saving = false; }
    }
}
