using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ControllerAPIs;
using WolverineTool.Device;
using WolverineTool.Dialogs;
using WolverineTool.Localization;
using WolverineTool.Model;
using WolverineTool.Native;
using WolverineTool.Storage;

namespace WolverineTool;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly ProfileStore _store = new(AppPaths.ProfilesDir);
    private Hailey? _hailey;
    private WolverineDevice? _device;
    private bool _healthy;
    private bool _busy;
    private DispatcherTimer? _watchdog;

    private Profile? _original;   // the saved library profile being edited
    private Profile? _editing;    // working copy shown in the editor
    private bool _dirty;
    private bool _suppressSelection;
    private bool _suppressSlotSave;
    private bool _syncingColor;
    private bool _sawAdding;
    private bool _writing;
    private bool _journalChecked;
    private readonly List<string> _customColors;

    public ObservableCollection<Profile> Library { get; } = new();
    public ObservableCollection<SlotVM> Slots { get; } = new(new[]
    {
        new SlotVM { Slot = 1, Shortcut = "O + A" },
        new SlotVM { Slot = 2, Shortcut = "O + B" },
        new SlotVM { Slot = 3, Shortcut = "O + X" },
        new SlotVM { Slot = 4, Shortcut = "O + Y" },
    });

    public bool CanRead => _device != null && !_busy;
    public bool CanWrite => _device != null && _healthy && !_busy;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    private void RaiseCaps()
    {
        Raise(nameof(CanRead));
        Raise(nameof(CanWrite));
        ReadAllButton.IsEnabled = CanRead;
        WriteAllButton.IsEnabled = CanWrite;
        RecheckButton.IsEnabled = _device != null && !_busy;
        RenameControllerButton.IsEnabled = CanWrite;
        ControllerNameBox.IsEnabled = CanWrite;
        CalibrationButton.IsEnabled = CanWrite;
    }

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
        SlotsList.ItemsSource = Slots;
        // the library list gets its own view: filtering it must not hide profiles in the slot pickers
        _libraryView = new ListCollectionView(Library) { Filter = o => o is Profile p && (p == _original || ProfileSearch.Matches(p.Name, _librarySearch)) };
        LibraryList.ItemsSource = _libraryView;
        Library.CollectionChanged += (_, _) => UpdateLibraryCount();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { LibrarySearchBox.Focus(); LibrarySearchBox.SelectAll(); e.Handled = true; }
        };
        foreach (var s in Slots)
            s.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SlotVM.State)) RefreshSlotsWarning(); };
        _customColors = _store.LoadCustomColors();
        CustomColorBox.TextChanged += (_, _) =>
        {
            if (Catalog.IsHexColor(CustomColorBox.Text))
                CustomColorPreview.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + CustomColorBox.Text.Trim().TrimStart('#')));
        };
        AppLog.Line += line => Dispatcher.BeginInvoke(() =>
        {
            LogBox.AppendText(line + Environment.NewLine);
            if (LogBox.LineCount > 3000) LogBox.Text = string.Join(Environment.NewLine, LogBox.Text.Split(Environment.NewLine).TakeLast(2000));
            LogBox.ScrollToEnd();
        });
        App.CanRestart = () => ConfirmDiscardEdits();
        Loc.Changed += OnLanguageChanged;
        _session = LoadSession();
        ApplySessionBounds();
        Application.Current.Activated += (_, _) => OnAppActivated();
        Application.Current.Deactivated += (_, _) => OnAppDeactivated();
        Loaded += (_, _) =>
        {
            Activate(); // the controller only talks to the app in front — make sure that's us
            Startup();
        };
        Closing += MainWindow_Closing;
    }

    // ---------------------------------------------------------------- session (survives a restart)

    private static string SessionFile => Path.Combine(AppPaths.DataDir, "session.json");
    private System.Text.Json.Nodes.JsonNode? _session;
    private bool _restarting;

    /// <summary>
    /// Called right before the app restarts itself (reconnect): remember where the user was —
    /// window placement, selected profile, editor scroll, log panel and any UNSAVED edits (as a draft).
    /// </summary>
    public void SaveSession()
    {
        try
        {
            var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            var o = new System.Text.Json.Nodes.JsonObject
            {
                ["savedAt"] = DateTime.Now.ToString("o"),
                ["left"] = b.Left, ["top"] = b.Top, ["width"] = b.Width, ["height"] = b.Height,
                ["maximized"] = WindowState == WindowState.Maximized,
                ["selected"] = _original?.Id,
                ["scroll"] = EditorScroll.VerticalOffset,
                ["logOpen"] = LogExpander.IsExpanded,
                ["draft"] = _dirty && _editing != null ? System.Text.Json.JsonSerializer.SerializeToNode(_editing, Json.Options) : null,
            };
            SafeFile.WriteAllText(SessionFile, o.ToJsonString(Json.Options));
            _restarting = true;   // no "save changes?" prompt on the way out: the draft is kept
            Log($"session saved for restart (draft: {o["draft"] != null})");
        }
        catch (Exception ex) { Log("session save failed: " + ex.Message); }
    }

    private static System.Text.Json.Nodes.JsonNode? LoadSession()
    {
        try
        {
            if (!File.Exists(SessionFile)) return null;
            var s = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(SessionFile));
            File.Delete(SessionFile); // one-shot
            var at = DateTime.Parse(s?["savedAt"]?.GetValue<string>() ?? "");
            return DateTime.Now - at < TimeSpan.FromMinutes(5) ? s : null;
        }
        catch { return null; }
    }

    private void ApplySessionBounds()
    {
        if (_session is not { } s) return;
        try
        {
            double l = s["left"]!.GetValue<double>(), t = s["top"]!.GetValue<double>();
            double w = s["width"]!.GetValue<double>(), h = s["height"]!.GetValue<double>();
            if (w > 200 && h > 200)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t; Width = w; Height = h;
            }
            if (s["maximized"]?.GetValue<bool>() == true) WindowState = WindowState.Maximized;
            if (s["logOpen"]?.GetValue<bool>() == true) LogExpander.IsExpanded = true;
        }
        catch { }
    }

    /// <summary>After the library is loaded: reopen the profile, its unsaved draft and the scroll position.</summary>
    private void ApplySessionEditor()
    {
        if (_session is not { } s) return;
        _session = null;
        try
        {
            if (s["selected"]?.GetValue<string>() is not { } id || Library.FirstOrDefault(p => p.Id == id) is not { } p) return;
            LibraryList.SelectedItem = p;
            LibraryList.ScrollIntoView(p);
            if (s["draft"] is { } d && System.Text.Json.JsonSerializer.Deserialize<Profile>(d.ToJsonString(), Json.Options) is { } draft)
            {
                draft.Id = p.Id;
                ShowInEditor(p, draft);
                Log($"unsaved edits of '{p.Name}' restored after restart");
            }
            var scroll = s["scroll"]?.GetValue<double>() ?? 0;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => EditorScroll.ScrollToVerticalOffset(scroll));
        }
        catch (Exception ex) { Log("session restore failed: " + ex.Message); }
    }

    private static void Log(string s) => AppLog.Write(s);

    private DialogAnswer Ask(string message, DialogButtons buttons = DialogButtons.OkCancel, DialogKind kind = DialogKind.Question, string? primary = null) =>
        MessageDialog.Show(this, message, buttons, kind, primaryText: primary);

    private void Tell(string message, DialogKind kind = DialogKind.Info) => MessageDialog.Show(this, message, DialogButtons.Ok, kind);

    // ================================================================ status

    private enum Conn { Starting, Waiting, Checking, Healthy, Bad, Disconnected, Absent }

    // Status texts are kept as functions so they can be re-rendered when the language changes.
    private Conn _statusConn = Conn.Starting;
    private Func<string> _statusText = () => Loc.T("H.Starting");
    private Func<string> _statusDetail = () => "";

    private void SetStatus(Conn c, Func<string> text, Func<string> detail)
    {
        _statusConn = c; _statusText = text; _statusDetail = detail;
        StatusText.Text = text();
        StatusDetail.Text = detail();
        StatusDot.Fill = new SolidColorBrush(c switch
        {
            Conn.Healthy => Color.FromRgb(0x3F, 0xB9, 0x50),
            Conn.Bad or Conn.Absent => Color.FromRgb(0xE8, 0x4A, 0x4A),
            Conn.Checking or Conn.Waiting => Color.FromRgb(0xE0, 0x9A, 0x20),
            _ => Color.FromRgb(0x90, 0x90, 0x90),
        });
    }

    private DeviceInfo? _lastInfo;

    private void RenderDeviceInfo()
    {
        if (_lastInfo is not { } info) return;
        DeviceInfoText.Text = Loc.F("H.DeviceInfo", info.Firmware, info.Battery >= 0 ? info.Battery + "%" : "?");
        ConnectionText.Text = info.Connection;
        ConnectionText.ToolTip = info.ConnectionDebug;
    }

    /// <summary>Runtime language switch: re-render every text that is built in code.</summary>
    private void OnLanguageChanged()
    {
        StatusText.Text = _statusText();
        StatusDetail.Text = _statusDetail();
        if (_device != null) RenderDeviceInfo();
        UpdateFirmwareNotice();
        foreach (var s in Slots)
        {
            if (s.State == SlotState.ReadFailed) s.Detail = Loc.T("Slot.GarbageDetail");
            else UpdateSlotState(s);
        }
        RefreshSlotsWarning();
        foreach (var p in Library) p.RefreshTexts();
        RebuildColorList();
        UpdateSourceText();
        Log($"language switched to {Loc.Current}");
    }

    // ================================================================ startup / connection

    private void Startup()
    {
        var v = global::Windows.ApplicationModel.Package.Current.Id.Version;
        Log($"Wolverine Tool {v.Major}.{v.Minor}.{v.Build} started. Data: {AppPaths.DataDir}  Language: {Loc.Current}  Theme: {AppSettings.Current.Theme}  Verbose: {AppSettings.Current.VerboseLogging}");
        Storage.DataMove.RunPendingCleanup(Log); // finish a data-folder move (delete the verified old copy)
        LoadLibrary();
        AutoImportIfEmpty();
        ApplySessionEditor();
        StartBackgroundChecks();

        SetStatus(Conn.Waiting, () => Loc.T("S.Searching"), () => Loc.T("S.SearchingDetail"));
        try
        {
            // Razer's library needs a CoreWindow on this thread (see CoreWindowShim).
            CoreWindowShim.EnsureForCurrentThread(Log);
            _hailey = new Hailey();
        }
        catch (Exception ex)
        {
            Log("Failed to init Razer library: " + ex);
            SetStatus(Conn.Bad, () => Loc.T("S.LibFailed"), () => ex.Message);
            return;
        }

        _hailey.haileyAdding += () => Dispatcher.BeginInvoke(() => { _sawAdding = true; Log("controller: adding"); });
        _hailey.haileyAdded += c => Dispatcher.BeginInvoke(() => OnControllerAdded(c));
        _hailey.haileyRemoved += id => Dispatcher.BeginInvoke(() => OnControllerRemoved(id));
        _hailey.deviceCallback += json => Dispatcher.BeginInvoke(() => OnDeviceNotification(json));

        // Watchdog: the library sometimes stalls half-way through connecting.
        _watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _watchStarted = DateTime.Now;
        _watchdog.Tick += (_, _) =>
        {
            if (_device != null) { _watchdog.Stop(); return; }
            // no cable/dongle, or the controller is off: nothing to wait for (status is shown by PresenceTick)
            if (ControllerUnavailable) { _watchStarted = DateTime.Now; return; }
            var started = _watchStarted;
            try
            {
                var list = _hailey.getControllers();
                if (list != null && list.Count > 0) { OnControllerAdded(list[0]); return; }
            }
            catch { }
            // The controller only connects while the app is in front (foreground rule) — don't
            // count background time as a stall.
            if (!AppInForeground) { _watchStarted = DateTime.Now; ShowNeedFocus(); return; }
            var waited = (DateTime.Now - started).TotalSeconds;
            if (_sawAdding && waited > 8)
            {
                _watchdog.Stop();
                AutoReconnect(Loc.T("S.Stalled"));
            }
            else if (!_sawAdding && waited > 8)
                SetStatus(Conn.Waiting, () => Loc.T("S.NotFound"), () => Loc.T("S.NotFoundDetail"));
        };
        _watchdog.Start();
    }

    private async void OnControllerAdded(HaileyControllerObject c)
    {
        if (_device != null) return;
        _device = new WolverineDevice(c, Log);
        Log($"controller added: {_device.Id}");
        RaiseCaps();
        if (!AppInForeground) { _pendingHealthCheck = true; ShowNeedFocus(); return; }
        await RunHealthCheck(initial: true);
    }

    // ---------------------------------------------------------------- foreground rule

    /// <summary>
    /// Razer's library talks to the controller ONLY while this process owns the foreground window
    /// (verified: in the background reads return zeros and connecting stalls). So the controller is
    /// touched only while a window of the app is active; anything that comes up in the background
    /// waits until the user comes back.
    /// </summary>
    private static bool AppInForeground => Application.Current.Windows.OfType<Window>().Any(w => w.IsActive);

    private bool _pendingHealthCheck;
    private string? _pendingAutoReconnect;
    private bool _refreshWaitingForFocus;

    private void ShowNeedFocus()
    {
        if (ControllerUnavailable) return; // "not connected / off" is more important than "click the window"
        SetStatus(Conn.Waiting, () => Loc.T("S.NeedFocus"), () => Loc.T("S.NeedFocusDetail"));
    }

    // ---------------------------------------------------------------- presence (Windows sees the controller?)

    private Services.Presence? _presence;
    private bool ControllerUnavailable => _presence is Services.Presence.Absent or Services.Presence.Off && _device == null;
    private DateTime _watchStarted;
    private DispatcherTimer? _presenceTimer;

    /// <summary>Presence polling, firmware-update check and automatic backup — all independent of the controller.</summary>
    private void StartBackgroundChecks()
    {
        PresenceTick();
        _presenceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _presenceTimer.Tick += (_, _) => PresenceTick();
        _presenceTimer.Start();

        UpdateFirmwareNotice();
        _ = CheckFirmwareUpdatesAsync();

        _ = Task.Run(() =>
        {
            var zip = DataTools.AutoBackupIfDue(s => Dispatcher.BeginInvoke(() => Log(s)));
            if (zip != null) Dispatcher.BeginInvoke(() => Log(Loc.F("L.AutoBackupDone", zip)));
        });
    }

    private void PresenceTick()
    {
        if (Services.DevicePresence.Check() is not { } r) return; // query failed: don't guess
        if (r.State == _presence) return;
        var first = _presence == null;
        var was = _presence;
        _presence = r.State;
        switch (r.State)
        {
            case Services.Presence.Absent:
                Log("Windows doesn't see the controller (no cable / dongle)");
                if (_device != null) OnControllerRemoved(_device.Id);
                SetStatus(Conn.Absent, () => Loc.T("S.Absent"), () => Loc.T("S.AbsentDetail"));
                break;

            case Services.Presence.Off:
                Log($"cable / dongle connected, controller not answering (off): {string.Join(", ", r.Ids)}");
                // the library tells us itself if a connected controller goes away; only update the status
                if (_device == null) SetStatus(Conn.Absent, () => Loc.T("S.Off"), () => Loc.T("S.OffDetail"));
                break;

            case Services.Presence.On:
                Log($"controller is on: {string.Join(", ", r.Ids)}");
                if (first || _device != null) break;
                // turned on / plugged in: the Razer library picks it up (while the app is in front)
                _sawAdding = false;
                _watchStarted = DateTime.Now;
                if (AppInForeground) SetStatus(Conn.Waiting, () => Loc.T("S.Searching"), () => Loc.T("S.SearchingDetail"));
                else ShowNeedFocus();
                _watchdog?.Start();
                break;
        }
    }

    // ---------------------------------------------------------------- firmware updates (check only)

    private async Task CheckFirmwareUpdatesAsync()
    {
        try
        {
            var latest = await Services.FirmwareUpdates.FetchAsync(s => Log(s));
            if (latest == null) { Log("firmware check: Razer's server not reachable"); return; }
            AppSettings.Current.LatestFirmware = new FirmwareRecord
            {
                Controller = latest.Controller, Radio = latest.Radio, Dongle = latest.Dongle, SeenAt = DateTime.Now,
            };
            AppSettings.Save();
            Log($"firmware check: latest from Razer — controller {latest.Controller}, radio {latest.Radio}, dongle {latest.Dongle}");
            UpdateFirmwareNotice();
        }
        catch (Exception ex) { Log("firmware check failed: " + ex.Message); }
    }

    /// <summary>Show "update available" when Razer publishes newer firmware than the controller had on its last healthy connect.</summary>
    private void UpdateFirmwareNotice()
    {
        var latest = AppSettings.Current.LatestFirmware;
        var mine = AppSettings.Current.KnownFirmware.Values.OrderByDescending(x => x.SeenAt).FirstOrDefault();
        if (latest == null || mine == null) { FirmwareNotice.Visibility = Visibility.Collapsed; return; }
        var lines = new List<string>();
        if (Services.FirmwareUpdates.IsNewer(latest.Controller, mine.Controller)) lines.Add($"{Loc.T("Set.FwController")} {mine.Controller} → {latest.Controller}");
        if (Services.FirmwareUpdates.IsNewer(latest.Radio, mine.Radio)) lines.Add($"{Loc.T("Set.FwRadio")} {mine.Radio} → {latest.Radio}");
        if (Services.FirmwareUpdates.IsNewer(latest.Dongle, mine.Dongle)) lines.Add($"{Loc.T("Set.FwDongle")} {mine.Dongle} → {latest.Dongle}");
        if (lines.Count == 0) { FirmwareNotice.Visibility = Visibility.Collapsed; return; }
        FirmwareNoticeText.Text = Loc.T("H.FwUpdate");
        FirmwareNotice.ToolTip = string.Join("\n", lines);
        FirmwareNotice.Visibility = Visibility.Visible;
    }

    private void GetUpdater_Click(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Services.FirmwareUpdates.UpdaterPage) { UseShellExecute = true }); }
        catch (Exception ex) { Log("can't open the browser: " + ex.Message); }
    }

    private async void OnAppActivated()
    {
        if (_pendingAutoReconnect is { } reason)
        {
            _pendingAutoReconnect = null;
            AutoReconnect(reason);
            return;
        }
        if (_pendingHealthCheck && _device != null && !_busy)
        {
            _pendingHealthCheck = false;
            await RunHealthCheck(initial: true);
            return;
        }
        if (_healthy && _statusConn == Conn.Waiting)
            SetStatus(Conn.Healthy, () => Loc.T("S.Healthy"), () => Loc.T("S.HealthyDetail"));
        if (_refreshWaitingForFocus)
        {
            _refreshWaitingForFocus = false;
            _refreshTimer?.Start();
        }
    }

    private DateTime _lastDeactivated = DateTime.MinValue;

    private void OnAppDeactivated()
    {
        _lastDeactivated = DateTime.Now;
        if (_healthy && !_busy)
            SetStatus(Conn.Waiting, () => Loc.T("S.Paused"), () => Loc.T("S.NeedFocusDetail"));
    }

    private void OnControllerRemoved(string id)
    {
        Log($"controller removed: {id}");
        _device?.Dispose();
        _device = null;
        _healthy = false;
        foreach (var s in Slots) { s.State = SlotState.Unknown; s.IsActive = false; }
        ConnectionText.Text = "—";
        SetStatus(Conn.Disconnected, () => Loc.T("S.Disconnected"), () => Loc.T("S.DisconnectedDetail"));
        RaiseCaps();
    }

    private async Task RunHealthCheck(bool initial)
    {
        if (_device == null) return;
        _busy = true; _healthy = false; RaiseCaps();
        SetStatus(Conn.Checking, () => Loc.T("S.Checking"), () => Loc.T("S.CheckingDetail"));
        if (initial) await Task.Delay(2500);

        string reason = "";
        DeviceInfo? info = null;
        for (int attempt = 1; attempt <= 4 && _device != null; attempt++)
        {
            var (ok, inf, why) = await _device.HealthCheckAsync();
            info = inf; reason = why;
            Log($"health check #{attempt}: {(ok ? "OK" : "BAD: " + why)}  name='{inf.Name}' fw={inf.Firmware} battery={inf.Battery} active={inf.ActiveSlot}");
            if (ok) { _healthy = true; break; }
            await Task.Delay(1500);
        }
        _busy = false;

        if (info != null)
        {
            _lastInfo = info;
            RenderDeviceInfo();
            Log($"connection: {info.Connection} ({info.ConnectionDebug})");
            if (WolverineDevice.IsSaneName(info.Name)) ControllerNameBox.Text = info.Name;
            foreach (var s in Slots) s.IsActive = s.Slot == info.ActiveSlot;

            // open the active slot's profile in the editor if nothing is being edited
            if (_original == null && Slots.FirstOrDefault(s => s.IsActive)?.AssignedId is { } aid &&
                Library.FirstOrDefault(p => p.Id == aid) is { } ap)
                LibraryList.SelectedItem = ap;
        }

        if (_healthy)
        {
            SetStatus(Conn.Healthy, () => Loc.T("S.Healthy"), () => Loc.T("S.HealthyDetail"));
            RaiseCaps();
            if (await ReadAllSlots(snapshotLabel: "on-connect"))
            {
                ResetAutoReconnect();
                await CheckInterruptedWrite();
                CheckFirmware();
            }
        }
        else
        {
            SetStatus(Conn.Bad, () => Loc.T("S.Bad"), () => Loc.F("S.BadDetail", reason));
            RaiseCaps();
            AutoReconnect(reason);
        }
    }

    // ---------------------------------------------------------------- firmware tracking

    private bool _firmwareChecked;

    /// <summary>
    /// Remember the firmware versions of this controller and warn when they changed since the
    /// last healthy connect (a firmware update may change how the controller talks to us).
    /// Only called from a healthy session, so the versions are trustworthy.
    /// </summary>
    private void CheckFirmware()
    {
        if (_firmwareChecked || _lastInfo is not { } info || _device == null) return;
        _firmwareChecked = true;
        if (info.Firmware == "0.0.0.0") return;

        var known = AppSettings.Current.KnownFirmware;
        known.TryGetValue(info.Id, out var old);
        var radio = info.RadioFirmware != "0.0.0.0" ? info.RadioFirmware : old?.Radio ?? "";
        var record = new FirmwareRecord
        {
            Name = WolverineDevice.IsSaneName(info.Name) ? info.Name : old?.Name ?? "",
            Controller = info.Firmware,
            Radio = radio,
            Dongle = info.DongleFirmware ?? old?.Dongle ?? "",   // dongle FW is only readable over the dongle
            SeenAt = DateTime.Now,
        };

        var changes = new List<string>();
        if (old != null)
        {
            void Cmp(string label, string before, string now)
            {
                if (!string.IsNullOrEmpty(before) && !string.IsNullOrEmpty(now) && before != now)
                    changes.Add(Loc.F("M.FirmwareChangeLine", Loc.T(label), before, now));
            }
            Cmp("Set.FwController", old.Controller, record.Controller);
            Cmp("Set.FwRadio", old.Radio, record.Radio);
            if (info.DongleFirmware != null) Cmp("Set.FwDongle", old.Dongle, record.Dongle);
        }

        known[info.Id] = record;
        AppSettings.Save();
        UpdateFirmwareNotice();
        Log($"firmware: controller {record.Controller}, radio {record.Radio}, dongle {(info.DongleFirmware ?? "n/a (cable)")}" +
            (changes.Count > 0 ? $" — CHANGED since {old!.SeenAt:yyyy-MM-dd HH:mm}" : ""));

        if (changes.Count > 0)
            Tell(Loc.F("M.FirmwareChanged", string.Join("\n", changes),
                TestedFirmware.Controller, TestedFirmware.Radio, TestedFirmware.Dongle), DialogKind.Warning);
    }

    // ---------------------------------------------------------------- controller events

    private DispatcherTimer? _refreshTimer;
    private readonly HashSet<int> _pendingSlotRefresh = new();
    private bool _pendingInfoRefresh;
    private int _refreshRetries;

    /// <summary>
    /// The controller reports changes made on the controller itself (profile switch via shortcut,
    /// remapping, haptics, lighting) and battery events as JSON:
    /// {"notification":{"serialNumber":..,"type":..,"value":..}}. Keep the UI in sync with them.
    /// </summary>
    private void OnDeviceNotification(string json)
    {
        if (AppLog.Verbose) Log($"device callback: {json}");
        System.Text.Json.Nodes.JsonNode? note;
        try { note = System.Text.Json.Nodes.JsonNode.Parse(json)?["notification"]; } catch { return; }
        if (note == null || _device == null) return; // e.g. firmware-update progress uses "command"
        var serial = note["serialNumber"]?.ToString();
        if (!string.IsNullOrEmpty(serial) && serial != _device.Id) return;

        var type = note["type"]?.ToString() ?? "";
        var value = note["value"]?.ToString() ?? "";
        Log($"controller event: {type} {value}");

        switch (type)
        {
            case "profileswitching":
                if (int.TryParse(value, out var slot) && slot is >= 1 and <= 4)
                {
                    foreach (var s in Slots) s.IsActive = s.Slot == slot;
                    if (_lastInfo != null) _lastInfo = _lastInfo with { ActiveSlot = slot };
                    ScheduleRefresh(slot); // its color is readable now that it's active
                }
                break;
            case "remapping":
            case "hapticstrength":
            case "chromabrightness":
            case "chromaeffect":
            case "chromaanimationspeed":
            case "chromacolor":
                // changed with the controller's own shortcuts → re-read the active slot
                if (Slots.FirstOrDefault(s => s.IsActive) is { } active) ScheduleRefresh(active.Slot);
                break;
            default:
                if (type.Contains("charg", StringComparison.OrdinalIgnoreCase) || type.Contains("batt", StringComparison.OrdinalIgnoreCase) || type == "low")
                    ScheduleRefresh(null);
                break;
        }
    }

    /// <summary>Debounced re-read of slots / device info; waits while a read or write is running.</summary>
    private void ScheduleRefresh(int? slot)
    {
        if (slot is int s) _pendingSlotRefresh.Add(s);
        else _pendingInfoRefresh = true;
        _refreshRetries = 0;
        if (_refreshTimer == null)
        {
            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            _refreshTimer.Tick += async (_, _) =>
            {
                _refreshTimer.Stop();
                if (_device == null) { _pendingSlotRefresh.Clear(); _pendingInfoRefresh = false; return; }
                if (!AppInForeground) { _refreshWaitingForFocus = true; return; } // resumes on activation
                if (_busy || !_healthy)
                {
                    if (++_refreshRetries < 20) _refreshTimer.Start(); // try again a bit later
                    return;
                }
                var slots = _pendingSlotRefresh.ToList();
                var info = _pendingInfoRefresh;
                _pendingSlotRefresh.Clear();
                _pendingInfoRefresh = false;

                _busy = true; RaiseCaps();
                var failed = new List<int>();
                if (info)
                {
                    var fresh = await _device.ReadInfoAsync();
                    if (fresh.Battery >= 0) { _lastInfo = fresh; RenderDeviceInfo(); }
                }
                foreach (var n in slots)
                    if (Slots.FirstOrDefault(x => x.Slot == n) is { } vm && !await ReadSlot(vm)) failed.Add(n);
                _busy = false; RaiseCaps();
                if (failed.Count > 0) MarkSessionBad(Loc.F("S.SlotsStoppedReading", string.Join(", ", failed)));
            };
        }
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    // ---------------------------------------------------------------- auto-reconnect

    private const int MaxAutoReconnects = 4;
    private static string AutoReconnectFile => Path.Combine(AppPaths.LogsDir, "autoreconnect.txt");

    /// <summary>
    /// Restart the app to get a fresh connection, at most MaxAutoReconnects times in a row
    /// (counter survives the restart via a small file). Unsaved edits survive as a draft
    /// (see SaveSession). Never while the app is in the background: there the "failure" is just
    /// the foreground rule — re-check when the user comes back instead.
    /// </summary>
    private async void AutoReconnect(string reason)
    {
        if (!AppInForeground)
        {
            Log($"auto-reconnect deferred (app in background): {reason}");
            if (_device != null) _pendingHealthCheck = true;
            else _pendingAutoReconnect = reason;
            ShowNeedFocus();
            return;
        }

        if (!AppSettings.Current.AutoReconnect)
        {
            // default: never restart on our own — tell the user and let them choose the moment
            Log($"connection problem (auto-reconnect is off): {reason}");
            SetStatus(Conn.Bad, () => Loc.T("S.ConnProblem"), () => Loc.F("S.ConnProblemDetail", reason));
            return;
        }

        int count = 0;
        try
        {
            if (File.Exists(AutoReconnectFile) && DateTime.Now - File.GetLastWriteTime(AutoReconnectFile) < TimeSpan.FromMinutes(3))
                int.TryParse(File.ReadAllText(AutoReconnectFile).Trim(), out count);
        }
        catch { }

        if (count >= MaxAutoReconnects)
        {
            Log($"auto-reconnect gave up after {count} attempts: {reason}");
            ResetAutoReconnect();
            SetStatus(Conn.Bad, () => Loc.F("S.AutoGaveUp", count), () => Loc.T("S.AutoGaveUpDetail"));
            return;
        }

        count++;
        try { Directory.CreateDirectory(AppPaths.LogsDir); File.WriteAllText(AutoReconnectFile, count.ToString()); } catch { }
        Log($"auto-reconnect {count}/{MaxAutoReconnects}: {reason}");
        SetStatus(Conn.Checking, () => Loc.F("S.AutoReconnecting", count, MaxAutoReconnects), () => Loc.F("S.AutoReconnectingDetail", reason));
        await Task.Delay(1500);
        if (!AppInForeground) { _pendingAutoReconnect = reason; ShowNeedFocus(); return; }
        if (!ConfirmRestartWithEdits())
        {
            SetStatus(Conn.Bad, () => Loc.T("S.ConnProblem"), () => Loc.F("S.ConnProblemDetail", reason));
            return;
        }
        App.Restart();
    }

    /// <summary>
    /// Reconnecting restarts the app. With unsaved edits ask first: save them to the file,
    /// keep them as an unsaved draft (restored after the restart), or don't reconnect now.
    /// </summary>
    private bool ConfirmRestartWithEdits()
    {
        if (!_dirty || _editing == null) return true;
        var answer = MessageDialog.Show(this, Loc.F("M.SaveBeforeReconnect", _editing.Name), DialogButtons.YesNoCancel,
            DialogKind.Question, primaryText: Loc.T("M.SaveAndReconnect"), secondaryText: Loc.T("M.ReconnectNoSave"));
        return answer switch
        {
            DialogAnswer.Yes => SaveEditing(),
            DialogAnswer.No => true,      // SaveSession keeps them as a draft
            _ => false,
        };
    }

    private static void ResetAutoReconnect()
    {
        try { if (File.Exists(AutoReconnectFile)) File.Delete(AutoReconnectFile); } catch { }
    }

    private async void Recheck_Click(object sender, RoutedEventArgs e) => await RunHealthCheck(initial: false);

    private void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        // The Razer library can't be re-created in the same process and can't live in a helper
        // process (foreground rule), so a clean reconnect = restart the app. The window position,
        // selected profile and unsaved edits are carried over (SaveSession/RestoreSession).
        if (!ConfirmRestartWithEdits()) return;
        ResetAutoReconnect(); // a manual reconnect starts a fresh series of auto attempts
        App.Restart();
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => new SettingsWindow { Owner = this }.ShowDialog();

    /// <summary>Calibration &amp; input tester. While it is open the main window doesn't touch the controller.</summary>
    private void Calibration_Click(object sender, RoutedEventArgs e)
    {
        if (_device == null || !_healthy) return;
        _busy = true; RaiseCaps();
        try
        {
            new CalibrationWindow(_device, _device.Id, new CalibrationStore(AppPaths.ProfilesDir)) { Owner = this }.ShowDialog();
        }
        finally { _busy = false; RaiseCaps(); }
    }

    private async void TestVibration_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        var percent = Catalog.VibrationPercent[Math.Clamp(_editing.VibrationLevel, 0, 6)];
        if (percent == 0) { Tell(Loc.T("Ed.VibrationOff")); return; }
        if (_device == null || !_healthy || _busy) return;
        VibrationTestButton.IsEnabled = false;
        try { await _device.VibrateAsync(percent, 500); }
        finally { VibrationTestButton.IsEnabled = true; }
    }

    /// <summary>Reset the edited profile to Razer's defaults for the Wolverine V3 Pro (name is kept; nothing is written until saved).</summary>
    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        if (Ask(Loc.F("M.ResetDefaultsConfirm", _editing.Name), kind: DialogKind.Warning, primary: Loc.T("Ed.ResetDefaults")) != DialogAnswer.Ok) return;
        var p = _editing;
        foreach (var m in p.Mapping) m.Target = "NONE";
        p.ClutchLeft = 5; p.ClutchRight = 5;
        foreach (var t in new[] { p.LeftTrigger, p.RightTrigger })
        { t.Mode = "analog"; t.RangeFrom = 0; t.RangeTo = 100; t.ActuationPoint = 10; t.RapidTrigger = false; }
        p.DeadzoneLeft = 7; p.DeadzoneRight = 7; p.PreventDoubleDeadzone = true;
        p.Circularity = "standard"; p.IgnoreDiagonals = false;
        p.VibrationLevel = 4; p.SleepMinutes = 15;
        p.Lighting.Effect = "spectrum"; p.Lighting.Brightness = 100; p.Lighting.Speed = 0;
        p.Lighting.StaticMode = 0; p.Lighting.StaticIndex = 0;
        RebuildColorList();
        UpdateLightingPanels();
        Log($"editor: '{p.Name}' reset to defaults (unsaved)");
    }

    // ================================================================ slots

    private async Task<bool> ReadAllSlots(string? snapshotLabel)
    {
        if (_device == null) return false;
        _busy = true; RaiseCaps();
        var failed = new List<int>();
        foreach (var s in Slots)
            if (!await ReadSlot(s)) failed.Add(s.Slot);
        _busy = false; RaiseCaps();

        if (failed.Count > 0)
        {
            MarkSessionBad(Loc.F("S.SlotsStoppedReading", string.Join(", ", failed)));
            return false;
        }
        if (snapshotLabel != null)
        {
            var f = _store.SaveSnapshot(snapshotLabel, Slots.Select(s => (s.Slot, s.DeviceName, s.DeviceSettings)));
            Log($"snapshot saved: {Path.GetFileName(f)}");
        }
        return true;
    }

    /// <summary>The connection degraded mid-session: block writes until reconnect.</summary>
    private void MarkSessionBad(string reason)
    {
        _healthy = false;
        // Reads that ran while the app was (even briefly) in the background return garbage — that is
        // the foreground rule, not a broken session: check again once the app is in front.
        if (!AppInForeground || DateTime.Now - _lastDeactivated < TimeSpan.FromSeconds(30))
        {
            Log($"reads failed while the app was in the background ({reason}) — re-checking when it is active");
            RaiseCaps();
            if (!AppInForeground) { _pendingHealthCheck = true; ShowNeedFocus(); return; }
            _lastDeactivated = DateTime.MinValue; // don't loop: a second failure in front is a real one
            Dispatcher.BeginInvoke(async () => { await Task.Delay(1000); if (_device != null && !_busy) await RunHealthCheck(initial: false); });
            return;
        }
        Log($"session marked BAD: {reason}");
        SetStatus(Conn.Bad, () => Loc.T("S.Degraded"), () => Loc.F("S.DegradedDetail", reason));
        RaiseCaps();
        AutoReconnect(reason);
    }

    private async Task<bool> ReadSlot(SlotVM s)
    {
        if (_device == null) return false;
        s.State = SlotState.Reading;
        var r = await _device.ReadSlotAsync(s.Slot);
        if (r.Settings == null)
        {
            s.State = SlotState.ReadFailed;
            s.Detail = Loc.T("Slot.GarbageDetail");
            Log($"slot {s.Slot}: read failed: {string.Join("; ", r.Problems)}");
            return false;
        }
        s.DeviceName = r.Name;
        s.DeviceSettings = r.Settings;
        s.State = SlotState.Unknown;
        UpdateSlotState(s);
        return true;
    }

    private void UpdateSlotState(SlotVM s)
    {
        if (s.State is SlotState.Reading or SlotState.Writing) return;
        if (s.DeviceSettings == null) { if (s.State != SlotState.ReadFailed) s.State = SlotState.Unknown; return; }
        var assigned = Library.FirstOrDefault(p => p.Id == s.AssignedId);
        if (assigned == null) { s.State = SlotState.NotAssigned; s.Detail = ""; return; }
        var diff = assigned.DiffOnDevice(s.DeviceSettings);
        if (!string.Equals(assigned.Name, s.DeviceName, StringComparison.Ordinal)) diff.Insert(0, Loc.F("Slot.NameDiff", s.DeviceName));
        s.State = diff.Count == 0 ? SlotState.Synced : SlotState.Different;
        s.Detail = diff.Count == 0 ? "" : string.Join("; ", diff.Take(4)) + (diff.Count > 4 ? $" … (+{diff.Count - 4})" : "");
        if (diff.Count == 0 && s.DeviceSettings.Lighting.Effect == Lighting.Unknown)
            s.Detail = Loc.T("Slot.ColorActiveOnly");
    }

    private void UpdateAllSlotStates() { foreach (var s in Slots) UpdateSlotState(s); }

    private IEnumerable<SlotVM> ProblemSlots() => Slots.Where(s => s.State is SlotState.Different or SlotState.ReadFailed);

    /// <summary>Visible banner above the slot list, so a problem in a scrolled-away slot is never missed.</summary>
    private void RefreshSlotsWarning()
    {
        var problems = ProblemSlots().ToList();
        SlotsWarning.Visibility = problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (problems.Count == 0) return;
        SlotsWarningText.Text = Loc.F("Slots.Warn", string.Join(", ", problems.Select(s =>
            $"{s.Slot} ({Loc.T(s.State == SlotState.ReadFailed ? "Slots.WarnFailed" : "Slots.WarnDiff")})")));
    }

    private void ShowProblemSlot_Click(object sender, RoutedEventArgs e)
    {
        if (ProblemSlots().FirstOrDefault() is not { } s) return;
        (SlotsList.ItemContainerGenerator.ContainerFromItem(s) as FrameworkElement)?.BringIntoView();
    }

    private void SaveSlotAssignments()
    {
        _store.SaveSlots(Slots.ToDictionary(s => s.Slot, s => s.AssignedId));
        RefreshAssignedSlots();
    }

    /// <summary>Tell every library profile which slot (if any) it belongs to — drives the "slot N" badges.</summary>
    private void RefreshAssignedSlots()
    {
        foreach (var p in Library)
            p.AssignedSlot = Slots.FirstOrDefault(s => s.AssignedId == p.Id)?.Slot;
    }

    private void SlotAssignment_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressSlotSave) return;

        // One profile = one slot (like Razer's app): picking a profile that another slot already
        // uses is reverted. Use «Duplicate» in the library to get a copy for a second slot.
        if (sender is ComboBox { DataContext: SlotVM slot } && slot.AssignedId is { } id &&
            Slots.FirstOrDefault(s => s != slot && s.AssignedId == id) is { } other)
        {
            var previous = e.RemovedItems.Count > 0 ? (e.RemovedItems[0] as Profile)?.Id : null;
            var name = Library.FirstOrDefault(p => p.Id == id)?.Name ?? "";
            Dispatcher.BeginInvoke(() =>
            {
                _suppressSlotSave = true;
                slot.AssignedId = previous;
                _suppressSlotSave = false;
                Tell(Loc.F("M.ProfileInOtherSlot", name, other.Slot));
            });
            return;
        }
        SaveSlotAssignments();
        UpdateAllSlotStates();
    }

    private async void ReadSlot_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s || _device == null) return;
        _busy = true; RaiseCaps();
        var ok = await ReadSlot(s);
        _busy = false; RaiseCaps();
        if (!ok) MarkSessionBad(Loc.F("S.SlotStoppedReading", s.Slot));
    }

    /// <summary>Open the profile assigned to this slot in the editor.</summary>
    private void EditSlotProfile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s) return;
        var p = Library.FirstOrDefault(x => x.Id == s.AssignedId);
        if (p == null) { Tell(Loc.T("M.NoProfileForSlot")); return; }
        LibraryList.SelectedItem = p;
        LibraryList.ScrollIntoView(p);
    }

    private async void ReadAll_Click(object sender, RoutedEventArgs e) => await ReadAllSlots(snapshotLabel: "manual-read");

    private async void WriteSlot_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s) return;
        var p = Library.FirstOrDefault(x => x.Id == s.AssignedId);
        if (p == null) { Tell(Loc.T("M.PickProfileFirst")); return; }
        if (_dirty && _original?.Id == p.Id &&
            Ask(Loc.T("M.UnsavedWriteFile"), kind: DialogKind.Warning) != DialogAnswer.Ok) return;
        if (Ask(Loc.F("M.ConfirmWrite", p.Name, s.Slot), primary: Loc.T("M.WriteBtn")) != DialogAnswer.Ok) return;
        await WriteSlots(new[] { (s, p) });
    }

    private async void WriteAll_Click(object sender, RoutedEventArgs e)
    {
        var jobs = Slots.Select(s => (s, p: Library.FirstOrDefault(x => x.Id == s.AssignedId)))
                        .Where(j => j.p != null).Select(j => (j.s, j.p!)).ToArray();
        if (jobs.Length == 0) { Tell(Loc.T("M.NoAssignments")); return; }
        var list = string.Join("\n", jobs.Select(j => Loc.F("M.WriteAllLine", j.s.Slot, j.Item2.Name)));
        if (Ask(Loc.F("M.ConfirmWriteAll", list), primary: Loc.T("M.WriteBtn")) != DialogAnswer.Ok) return;
        await WriteSlots(jobs);
    }

    private async Task WriteSlots(IEnumerable<(SlotVM Slot, Profile Profile)> jobs)
    {
        if (_device == null || !_healthy) return;
        _busy = true; RaiseCaps();

        // Safety net: snapshot of what is on the controller right now.
        string? snapshot = null;
        if (Slots.All(x => x.DeviceSettings != null))
        {
            snapshot = _store.SaveSnapshot("before-write", Slots.Select(x => (x.Slot, x.DeviceName, x.DeviceSettings)));
            Log($"snapshot saved: {Path.GetFileName(snapshot)}");
        }

        // Journal: if we die mid-write, the next start knows which slots may be half-written.
        var jobList = jobs.ToList();
        _store.BeginWriteJournal(jobList.Select(j => (j.Slot.Slot, j.Profile.Id, j.Profile.Name)), snapshot);
        _writing = true;
        try
        {
            await WriteSlotsCore(jobList);
        }
        finally
        {
            _writing = false;
            _store.EndWriteJournal();
            _busy = false; RaiseCaps();
        }
    }

    private async Task WriteSlotsCore(List<(SlotVM Slot, Profile Profile)> jobs)
    {
        var failures = new List<string>();
        foreach (var (s, p) in jobs)
        {
            s.State = SlotState.Writing;
            s.Detail = "";
            var progress = new Progress<string>(m => s.Detail = m);
            var diff = await _device.WriteSlotAsync(s.Slot, p, _customColors.Select(Catalog.HexToBgr).ToList(), progress);
            s.State = SlotState.Unknown;
            if (diff.Count == 0)
            {
                s.DeviceName = Profile.Sanitize(p.Name);
                s.DeviceSettings = p.Clone();
                UpdateSlotState(s);
                if (s.State == SlotState.Synced) s.Detail = Loc.F("Slot.WrittenAt", DateTime.Now.ToString("HH:mm:ss"));
            }
            else
            {
                failures.Add(Loc.F("M.WriteFailedLine", s.Slot, string.Join("; ", diff)));
                await ReadSlot(s);
            }
        }
        _busy = false; RaiseCaps();

        if (failures.Count > 0)
        {
            Log("write failures: " + string.Join(" | ", failures));
            Tell(Loc.F("M.WriteFailed", string.Join("\n", failures)), DialogKind.Warning);
        }
    }

    /// <summary>
    /// The previous run died while writing (crash, Alt+F4 kill, BSOD, power loss): offer to write
    /// the affected slots again from the files. Asked once per run, after a healthy connect.
    /// </summary>
    private async Task CheckInterruptedWrite()
    {
        if (_journalChecked) return;
        _journalChecked = true;
        var journal = _store.ReadWriteJournal();
        if (journal is not { } j) return;

        var jobs = j.Slots
            .Select(x => (slot: Slots.FirstOrDefault(s => s.Slot == x.Slot), profile: Library.FirstOrDefault(p => p.Id == x.ProfileId)))
            .Where(x => x.slot != null && x.profile != null)
            .Select(x => (x.slot!, x.profile!))
            .ToList();
        Log($"interrupted write found (started {j.StartedAt:yyyy-MM-dd HH:mm:ss}): {string.Join(", ", j.Slots.Select(x => $"slot {x.Slot} '{x.ProfileName}'"))}");
        if (jobs.Count == 0) { _store.EndWriteJournal(); return; }

        var list = string.Join("\n", jobs.Select(x => Loc.F("M.WriteAllLine", x.Item1.Slot, x.Item2.Name)));
        if (Ask(Loc.F("M.InterruptedWrite", j.StartedAt.ToString("yyyy-MM-dd HH:mm"), list), kind: DialogKind.Warning,
                primary: Loc.T("M.RewriteBtn")) == DialogAnswer.Ok)
            await WriteSlots(jobs);
        else
        {
            Log("interrupted write: user declined to rewrite");
            _store.EndWriteJournal();
        }
    }

    private async void ActivateSlot_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s || _device == null) return;
        _busy = true; RaiseCaps();
        var ok = await _device.SetActiveSlotAsync(s.Slot);
        var info = await _device.ReadInfoAsync();
        foreach (var x in Slots) x.IsActive = x.Slot == info.ActiveSlot;
        Log($"activate slot {s.Slot}: result={ok}, active now {info.ActiveSlot}");
        // now this slot's color is readable — refresh it
        var readOk = info.ActiveSlot != s.Slot || await ReadSlot(s);
        _busy = false; RaiseCaps();
        if (!readOk) MarkSessionBad(Loc.F("S.SlotStoppedReading", s.Slot));
    }

    private void SlotToLibrary_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s) return;
        if (s.DeviceSettings == null) { Tell(Loc.T("M.SlotNotRead")); return; }
        if (!ConfirmDiscardEdits()) return;
        var p = s.DeviceSettings.Clone();
        p.Id = Guid.NewGuid().ToString("N")[..12];
        p.Name = UniqueName(Profile.Sanitize(s.DeviceName) is { Length: > 0 } n ? n : $"Slot {s.Slot}");
        p.Source = Loc.F("M.ReadFromSlot", s.Slot, DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        if (p.Lighting.Effect == Lighting.Unknown)
        {
            // color is only readable for the active slot: take it from the assigned profile, else default
            var assigned = Library.FirstOrDefault(x => x.Id == s.AssignedId);
            p.Lighting.Effect = assigned?.Lighting.Effect ?? "static";
            p.Lighting.StaticMode = assigned?.Lighting.StaticMode ?? 0;
            p.Lighting.StaticIndex = assigned?.Lighting.StaticIndex ?? 0;
            p.Lighting.Speed = assigned?.Lighting.Speed ?? 0;
        }
        _store.Save(p);
        AddToLibraryTop(p);
        s.AssignedId = p.Id;
        SaveSlotAssignments();
        UpdateAllSlotStates();
        Log($"slot {s.Slot} saved to library as '{p.Name}'");
    }

    private async void RenameController_Click(object sender, RoutedEventArgs e)
    {
        if (_device == null) return;
        _busy = true; RaiseCaps();
        var err = await _device.SetControllerNameAsync(ControllerNameBox.Text);
        _busy = false; RaiseCaps();
        Log(err == null ? $"controller renamed to '{ControllerNameBox.Text}'" : $"rename failed: {err}");
        Tell(err ?? Loc.T("M.Renamed"), err == null ? DialogKind.Success : DialogKind.Warning);
    }

    // ================================================================ library

    /// <summary>
    /// Replacing/moving/clearing items in Library makes the slot ComboBoxes push null
    /// into AssignedId. Run such changes through here so assignments survive.
    /// </summary>
    private void PreserveAssignments(Action change)
    {
        var saved = Slots.ToDictionary(s => s.Slot, s => s.AssignedId);
        _suppressSlotSave = true;
        try { change(); }
        finally
        {
            foreach (var s in Slots)
                s.AssignedId = saved[s.Slot] is { } id && Library.Any(p => p.Id == id) ? id : null;
            _suppressSlotSave = false;
            RefreshAssignedSlots();
        }
    }

    private void LoadLibrary()
    {
        _suppressSlotSave = true;
        Library.Clear();
        foreach (var p in _store.LoadAll()) Library.Add(p);
        _suppressSlotSave = false;
        var slots = _store.LoadSlots();
        foreach (var s in Slots) s.AssignedId = slots[s.Slot] is { } id && Library.Any(p => p.Id == id) ? id : null;
        RefreshAssignedSlots();
        Log($"library: {Library.Count} profile(s) in {_store.LibraryDir}");
    }

    private void SortLibrary()
    {
        var sorted = Library.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        _suppressSelection = true;
        var sel = LibraryList.SelectedItem;
        PreserveAssignments(() =>
        {
            for (int i = 0; i < sorted.Count; i++)
            {
                var cur = Library.IndexOf(sorted[i]);
                if (cur != i) Library.Move(cur, i);
            }
        });
        LibraryList.SelectedItem = sel;
        _suppressSelection = false;
    }

    /// <summary>New/duplicated profiles go to the top so they are easy to find; they get sorted once saved.</summary>
    private void AddToLibraryTop(Profile p)
    {
        PreserveAssignments(() => Library.Insert(0, p));
        LibraryList.SelectedItem = p;
        LibraryList.ScrollIntoView(p);
    }

    private string UniqueName(string baseName)
    {
        var n = baseName;
        for (int i = 2; Library.Any(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)); i++)
            n = Profile.Sanitize($"{baseName} {i}");
        return n;
    }

    private void AutoImportIfEmpty()
    {
        if (Library.Count > 0) return;
        var dir = ProfileStore.FindLatestRazerBackup();
        if (dir == null) return;
        ImportFrom(dir, silent: true);
    }

    private void ImportFrom(string dir, bool silent)
    {
        var list = Library.ToList();
        var (imported, skipped, slotNames) = _store.ImportRazerBackup(dir, list);
        LoadLibrary();
        // assign slots by name if not assigned yet
        foreach (var s in Slots)
            if (s.AssignedId == null && slotNames.TryGetValue(s.Slot, out var nm))
                s.AssignedId = Library.FirstOrDefault(p => p.Name == nm)?.Id;
        SaveSlotAssignments();
        UpdateAllSlotStates();
        Log($"import from {dir}: {imported} imported, {skipped} skipped");
        if (!silent) Tell(Loc.F("M.Imported", imported, skipped), DialogKind.Success);
    }

    private void ImportRazer_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardEdits()) return;
        var latest = ProfileStore.FindLatestRazerBackup();
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Loc.T("Lib.ImportFolderTitle"),
            InitialDirectory = latest ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (dlg.ShowDialog(this) == true) ImportFrom(dlg.FolderName, silent: false);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_store.Root);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.Root}\"") { UseShellExecute = true });
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardEdits()) return;
        var p = new Profile { Name = UniqueName("New profile") };
        p.HookChildren();
        _store.Save(p);
        AddToLibraryTop(p);
    }

    private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_original == null || !ConfirmDiscardEdits()) return;
        var p = _original.Clone();
        p.Id = Guid.NewGuid().ToString("N")[..12];
        p.Name = UniqueName(Profile.Sanitize(_original.Name + " copy"));
        _store.Save(p);
        AddToLibraryTop(p);
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_original == null) return;
        var usedIn = Slots.Where(s => s.AssignedId == _original.Id).Select(s => s.Slot).ToList();
        var msg = Loc.F("M.ConfirmDelete", _original.Name) +
                  (usedIn.Count > 0 ? Loc.F("M.DeleteAssigned", string.Join(", ", usedIn)) : "") +
                  Loc.T("M.DeleteNote");
        if (Ask(msg, kind: DialogKind.Warning, primary: Loc.T("M.DeleteBtn")) != DialogAnswer.Ok) return;
        _store.Delete(_original);
        foreach (var s in Slots.Where(s => s.AssignedId == _original.Id)) s.AssignedId = null;
        SaveSlotAssignments();
        var removed = _original;
        PreserveAssignments(() => Library.Remove(removed));
        _dirty = false;
        ShowInEditor(null);
        UpdateAllSlotStates();
    }

    // ================================================================ editor

    // ---------------------------------------------------------------- library search

    private ListCollectionView _libraryView = null!;
    private string _librarySearch = "";

    private void LibrarySearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _librarySearch = LibrarySearchBox.Text;
        var empty = string.IsNullOrEmpty(_librarySearch);
        LibrarySearchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        LibrarySearchClear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        _suppressSelection = true;                 // refreshing the view must not count as a selection change
        try { _libraryView.Refresh(); }
        finally { _suppressSelection = false; }
        if (_original != null) LibraryList.SelectedItem = _original;
        UpdateLibraryCount();
    }

    private void UpdateLibraryCount()
    {
        if (_libraryView == null) return;
        var shown = _libraryView.Count;
        var filtering = !string.IsNullOrWhiteSpace(_librarySearch);
        LibraryCountText.Text = filtering ? Loc.F("Lib.SearchCount", Library.Count(p => ProfileSearch.Matches(p.Name, _librarySearch)), Library.Count) : "";
        LibraryNoResults.Visibility = filtering && !Library.Any(p => ProfileSearch.Matches(p.Name, _librarySearch)) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LibrarySearch_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && LibrarySearchBox.Text.Length > 0) { LibrarySearchBox.Clear(); e.Handled = true; }
        else if (e.Key is Key.Down or Key.Enter)
        {
            // jump into the results: first match (not the pinned open profile, unless it is the only one)
            var first = _libraryView.Cast<Profile>().FirstOrDefault(p => ProfileSearch.Matches(p.Name, _librarySearch));
            if (first != null) { LibraryList.SelectedItem = first; LibraryList.ScrollIntoView(first); (LibraryList.ItemContainerGenerator.ContainerFromItem(first) as ListBoxItem)?.Focus(); }
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- type-ahead in the slot profile pickers

    private string _typeAhead = "";
    private DateTime _typeAheadAt;

    /// <summary>
    /// Typing letters in a slot's profile picker opens the list and HIGHLIGHTS the first profile starting
    /// with them (the same letter again → the next one). Nothing is selected until Enter / click — a
    /// closed combo must never change a slot assignment by itself.
    /// </summary>
    private void ProfileCombo_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not ComboBox combo || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
        e.Handled = true;
        var now = DateTime.Now;
        var ch = e.Text.ToLowerInvariant();
        bool cycle = false;
        if (now - _typeAheadAt > TimeSpan.FromSeconds(1)) _typeAhead = ch;
        else if (_typeAhead.Length == 1 && _typeAhead == ch) cycle = true;     // "s", "s" → next S…
        else _typeAhead += ch;
        _typeAheadAt = now;

        var items = combo.Items.Cast<Profile>().ToList();
        if (items.Count == 0) return;
        var current = (combo.IsDropDownOpen ? Keyboard.FocusedElement as ComboBoxItem : null)?.DataContext as Profile ?? combo.SelectedItem as Profile;
        int start = current != null ? items.IndexOf(current) : -1;
        var prefix = ProfileSearch.Normalize(_typeAhead).Trim();
        if (prefix.Length == 0) return;
        bool Starts(Profile p) => ProfileSearch.Normalize(p.Name).TrimStart().StartsWith(prefix);
        Profile? match = cycle
            ? items.Skip(start + 1).Concat(items.Take(start + 1)).FirstOrDefault(Starts)
            : (current != null && Starts(current) ? current : null) ?? items.FirstOrDefault(Starts);
        if (match == null) return;

        void Highlight()
        {
            if (combo.ItemContainerGenerator.ContainerFromItem(match) is ComboBoxItem item)
            {
                item.BringIntoView();
                item.Focus();
            }
        }
        if (!combo.IsDropDownOpen)
        {
            combo.IsDropDownOpen = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Highlight); // containers exist once the popup is laid out
        }
        else Highlight();
    }

    private void LibrarySearchClear_Click(object sender, RoutedEventArgs e)
    {
        LibrarySearchBox.Clear();
        LibrarySearchBox.Focus();
    }

    private void LibraryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        var selected = LibraryList.SelectedItem as Profile;
        if (selected == _original) return;
        if (!ConfirmDiscardEdits())
        {
            _suppressSelection = true;
            LibraryList.SelectedItem = _original;
            _suppressSelection = false;
            return;
        }
        ShowInEditor(selected);
    }

    /// <param name="draft">unsaved edits to show instead of the saved profile (restored after a restart)</param>
    private void ShowInEditor(Profile? p, Profile? draft = null)
    {
        _original = p;
        _editing = draft ?? p?.Clone();
        if (_editing != null)
        {
            _editing.Changed = MarkDirty;
            _editing.HookChildren(); // children forward to Changed
        }
        Editor.DataContext = _editing;
        RebuildColorList();
        UpdateLightingPanels();
        Editor.Visibility = _editing != null ? Visibility.Visible : Visibility.Collapsed;
        EditorHint.Visibility = _editing != null ? Visibility.Collapsed : Visibility.Visible;
        ResetDefaultsButton.IsEnabled = _editing != null;
        EditorScroll.ScrollToTop();
        UpdateSourceText();
        SetDirty(draft != null);
    }

    private void UpdateSourceText()
    {
        var p = _original;
        SourceText.Text = p == null ? "" :
            Loc.F("Ed.FileInfo", p.Modified.ToString("yyyy-MM-dd HH:mm")) + (p.Source != null ? Loc.F("Ed.Source", p.Source) : "");
    }

    private void MarkDirty() => SetDirty(true);

    // ---------------------------------------------------------------- controller picture (M1–M6)

    private string? _hoverButton;   // row under the mouse
    private string? _openButton;    // combo whose drop-down is open (wins over everything)
    private string? _focusButton;   // combo focused from the keyboard (Tab); only shown when nothing is hovered

    private static readonly Dictionary<string, System.Windows.Media.Imaging.BitmapImage> _pics = new();

    private static System.Windows.Media.Imaging.BitmapImage Pic(string name)
    {
        if (!_pics.TryGetValue(name, out var b))
        {
            b = new System.Windows.Media.Imaging.BitmapImage(new Uri($"pack://application:,,,/Assets/controller/{name}.png"));
            b.Freeze();
            _pics[name] = b;
        }
        return b;
    }

    private void UpdateControllerImage()
    {
        var button = _openButton ?? _hoverButton ?? _focusButton;
        var key = button is { Length: 2 } && button[0] == 'M' && button[1] is >= '1' and <= '6' ? "m" + button[1] : "main";
        ControllerImage.Source = Pic(key);
        if (key == "main") ControllerImageCaption.SetResourceReference(TextBlock.TextProperty, "Ed.ImageHint");
        else ControllerImageCaption.Text = Loc.F("Ed.ImageEditing", button!);
    }

    private static string? ButtonOf(object sender) => (sender as FrameworkElement)?.Tag as string;

    private void MappingRow_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) { _hoverButton = ButtonOf(sender); UpdateControllerImage(); }
    private void MappingRow_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) { _hoverButton = null; UpdateControllerImage(); }
    private void MappingCombo_DropDownOpened(object? sender, EventArgs e) { _openButton = ButtonOf(sender!); UpdateControllerImage(); }
    private void MappingCombo_DropDownClosed(object? sender, EventArgs e)
    {
        // Picked with the mouse: the combo keeps keyboard focus, but that must not pin the picture —
        // from now on the picture follows the mouse again. (Keyboard users get it back on the next Tab.)
        _openButton = null;
        _focusButton = null;
        _hoverButton = RowUnderMouse();
        UpdateControllerImage();
    }
    private void MappingCombo_GotFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed) return; // clicked, not tabbed
        _focusButton = ButtonOf(sender); UpdateControllerImage();
    }
    private void MappingCombo_LostFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (sender is ComboBox { IsKeyboardFocusWithin: true } or ComboBox { IsDropDownOpen: true }) return;
        if (_focusButton == ButtonOf(sender)) { _focusButton = null; UpdateControllerImage(); }
    }

    /// <summary>
    /// The mapping row under the mouse right now. MouseEnter/MouseLeave don't fire while a drop-down
    /// holds mouse capture, so after it closes the hover state has to be re-read.
    /// </summary>
    private string? RowUnderMouse()
    {
        // the only DockPanel with a string Tag in this window is a mapping row
        for (var d = Mouse.DirectlyOver as DependencyObject; d != null;
             d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is DockPanel { Tag: string button }) return button;
        return null;
    }

    private void SetDirty(bool d)
    {
        _dirty = d;
        DirtyMark.Visibility = d ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsEnabled = d;
        RevertButton.IsEnabled = d;
    }

    private bool ConfirmDiscardEdits()
    {
        if (!_dirty) return true;
        var r = Ask(Loc.T("M.UnsavedSave"), DialogButtons.YesNoCancel);
        if (r == DialogAnswer.Cancel) return false;
        if (r == DialogAnswer.Yes) return SaveEditing();
        SetDirty(false);
        return true;
    }

    private bool SaveEditing()
    {
        if (_editing == null || _original == null) return true;
        var name = Profile.Sanitize(_editing.Name);
        if (name.Length == 0) { Tell(Loc.T("M.NameEmpty"), DialogKind.Warning); return false; }
        if (Library.Any(p => p.Id != _original.Id && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        { Tell(Loc.T("M.NameExists"), DialogKind.Warning); return false; }

        _editing.Name = name;
        _store.Save(_editing);
        var idx = Library.IndexOf(_original);
        var saved = _editing;
        _suppressSelection = true;
        PreserveAssignments(() => Library[idx] = saved);
        LibraryList.SelectedItem = saved;
        _suppressSelection = false;
        SortLibrary();
        Log($"profile saved: '{saved.Name}'");
        ShowInEditor(saved);
        LibraryList.ScrollIntoView(saved);
        UpdateAllSlotStates();
        return true;
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveEditing();

    private void Revert_Click(object sender, RoutedEventArgs e) => ShowInEditor(_original);

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_writing)
        {
            // don't let Alt+F4 / the close button cut a write in half
            e.Cancel = true;
            Tell(Loc.T("M.WriteInProgress"), DialogKind.Warning);
            return;
        }
        if (_restarting) return; // unsaved edits were saved as a draft for the next start
        if (!ConfirmDiscardEdits()) e.Cancel = true;
    }

    // ---------------------------------------------------------------- lighting

    private void RebuildColorList()
    {
        _syncingColor = true;
        var items = Options.PresetColors().Concat(Options.CustomColors(_customColors)).ToList();
        ColorList.ItemsSource = items;
        var l = _editing?.Lighting;
        ColorList.SelectedItem = l == null ? null : items.FirstOrDefault(i => i.Mode == l.StaticMode && i.Index == l.StaticIndex);
        RemoveCustomColorButton.IsEnabled = (ColorList.SelectedItem as ColorItem)?.IsCustom == true;
        _syncingColor = false;
    }

    private void UpdateLightingPanels()
    {
        var fx = _editing?.Lighting.Effect;
        StaticPanel.Visibility = fx == "static" ? Visibility.Visible : Visibility.Collapsed;
        SpectrumPanel.Visibility = fx == "spectrum" ? Visibility.Visible : Visibility.Collapsed;
        BrightnessPanel.Visibility = fx is "static" or "spectrum" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Effect_Changed(object sender, SelectionChangedEventArgs e) => UpdateLightingPanels();

    private void ColorList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var item = ColorList.SelectedItem as ColorItem;
        RemoveCustomColorButton.IsEnabled = item?.IsCustom == true;
        if (_syncingColor || _editing == null || item == null) return;
        _editing.Lighting.StaticMode = item.Mode;
        _editing.Lighting.StaticIndex = item.Index;
    }

    private void AddCustomColor_Click(object sender, RoutedEventArgs e)
    {
        if (!Catalog.IsHexColor(CustomColorBox.Text)) { Tell(Loc.T("M.BadHex"), DialogKind.Warning); return; }
        if (_customColors.Count >= Catalog.MaxCustomColors) { Tell(Loc.F("M.MaxCustom", Catalog.MaxCustomColors), DialogKind.Warning); return; }
        var hex = "#" + CustomColorBox.Text.Trim().TrimStart('#').ToUpperInvariant();
        _customColors.Add(hex);
        _store.SaveCustomColors(_customColors);
        Log($"custom color added: {hex}");
        if (_editing != null) { _editing.Lighting.StaticMode = 1; _editing.Lighting.StaticIndex = _customColors.Count - 1; }
        RebuildColorList();
    }

    private void RemoveCustomColor_Click(object sender, RoutedEventArgs e)
    {
        if (ColorList.SelectedItem is not ColorItem { IsCustom: true } item) return;
        var users = Library.Where(p => p.Lighting.StaticMode == 1 && p.Lighting.StaticIndex == item.Index).Select(p => p.Name).ToList();
        var msg = Loc.F("M.RemoveCustom", item.Hex) +
                  (users.Count > 0 ? Loc.F("M.RemoveCustomUsers", string.Join(", ", users)) : "") +
                  Loc.T("M.RemoveCustomShift");
        if (Ask(msg, kind: DialogKind.Warning, primary: Loc.T("M.DeleteBtn")) != DialogAnswer.Ok) return;

        _customColors.RemoveAt(item.Index);
        _store.SaveCustomColors(_customColors);
        // keep every library profile pointing at the same actual color
        foreach (var p in Library.Where(p => p.Lighting.StaticMode == 1 && p.Lighting.StaticIndex >= item.Index).ToList())
        {
            if (p.Lighting.StaticIndex == item.Index) { p.Lighting.StaticMode = 0; p.Lighting.StaticIndex = 0; }
            else p.Lighting.StaticIndex--;
            _store.Save(p);
        }
        if (_editing != null && _editing.Lighting.StaticMode == 1)
        {
            if (_editing.Lighting.StaticIndex == item.Index) { _editing.Lighting.StaticMode = 0; _editing.Lighting.StaticIndex = 0; }
            else if (_editing.Lighting.StaticIndex > item.Index) _editing.Lighting.StaticIndex--;
        }
        Log($"custom color removed: {item.Hex}");
        RebuildColorList();
        UpdateAllSlotStates();
    }
}
