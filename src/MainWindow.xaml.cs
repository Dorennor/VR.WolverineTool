using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ControllerAPIs;
using WolverineTool.Device;
using WolverineTool.Model;
using WolverineTool.Native;
using WolverineTool.Storage;

namespace WolverineTool;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    // <project>\layout\WolverineTool.exe -> <project>
    private static readonly string ProjectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
    private static readonly string LogFile = Path.Combine(ProjectRoot, "logs", $"app_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");

    private readonly ProfileStore _store = new(Path.Combine(ProjectRoot, "profiles"));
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
    private List<string> _customColors;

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
        }
    }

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
    }

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
        SlotsList.ItemsSource = Slots;
        Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
        _customColors = _store.LoadCustomColors();
        CustomColorBox.TextChanged += (_, _) =>
        {
            if (Catalog.IsHexColor(CustomColorBox.Text))
                CustomColorPreview.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + CustomColorBox.Text.Trim().TrimStart('#')));
        };
        Loaded += (_, _) => Startup();
        Closing += MainWindow_Closing;
    }

    // ================================================================ logging / status

    private void Log(string s)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff}  {s}";
        try { File.AppendAllText(LogFile, line + Environment.NewLine); } catch { }
        Dispatcher.BeginInvoke(() =>
        {
            LogBox.AppendText(line + Environment.NewLine);
            LogBox.ScrollToEnd();
        });
    }

    private enum Conn { Starting, Waiting, Checking, Healthy, Bad, Disconnected }

    private void SetStatus(Conn c, string text, string detail = "")
    {
        StatusText.Text = text;
        StatusDetail.Text = detail;
        StatusDot.Fill = new SolidColorBrush(c switch
        {
            Conn.Healthy => Color.FromRgb(0x5E, 0xD0, 0x6A),
            Conn.Bad => Color.FromRgb(0xF0, 0x5A, 0x5A),
            Conn.Checking or Conn.Waiting => Color.FromRgb(0xF0, 0xB4, 0x3C),
            _ => Color.FromRgb(0x9A, 0x9A, 0x9A),
        });
    }

    // ================================================================ startup / connection

    private void Startup()
    {
        Log($"Wolverine Tool started. Project: {ProjectRoot}");
        LoadLibrary();
        AutoImportIfEmpty();

        SetStatus(Conn.Waiting, "Шукаю геймпад…", "Якщо довго не з'являється — поворуши стік або натисни «Перепідключити».");
        try
        {
            // Razer's library needs a CoreWindow on this thread (see CoreWindowShim).
            CoreWindowShim.EnsureForCurrentThread(Log);
            _hailey = new Hailey();
        }
        catch (Exception ex)
        {
            Log("Failed to init Razer library: " + ex);
            SetStatus(Conn.Bad, "Не вдалося завантажити бібліотеку Razer", ex.Message);
            return;
        }

        _hailey.haileyAdding += () => Dispatcher.BeginInvoke(() => { _sawAdding = true; Log("controller: adding"); });
        _hailey.haileyAdded += c => Dispatcher.BeginInvoke(() => OnControllerAdded(c));
        _hailey.haileyRemoved += id => Dispatcher.BeginInvoke(() => OnControllerRemoved(id));

        // Watchdog: the library sometimes stalls half-way through connecting.
        _watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var started = DateTime.Now;
        _watchdog.Tick += (_, _) =>
        {
            if (_device != null) { _watchdog.Stop(); return; }
            try
            {
                var list = _hailey.getControllers();
                if (list != null && list.Count > 0) { OnControllerAdded(list[0]); return; }
            }
            catch { }
            var waited = (DateTime.Now - started).TotalSeconds;
            if (_sawAdding && waited > 8)
            {
                // the library started connecting and got stuck half-way
                _watchdog.Stop();
                AutoReconnect("підключення зависло на півдорозі");
            }
            else if (!_sawAdding && waited > 8)
                SetStatus(Conn.Waiting, "Геймпад не знайдено",
                    "Увімкни геймпад (кнопка Xbox) або підключи донгл/кабель. Застосунок підхопить його сам.");
        };
        _watchdog.Start();
    }

    private async void OnControllerAdded(HaileyControllerObject c)
    {
        if (_device != null) return;
        _device = new WolverineDevice(c, Log);
        Log($"controller added: {_device.Id}");
        RaiseCaps();
        await RunHealthCheck(initial: true);
    }

    private void OnControllerRemoved(string id)
    {
        Log($"controller removed: {id}");
        _device?.Dispose();
        _device = null;
        _healthy = false;
        foreach (var s in Slots) { s.State = SlotState.Unknown; s.IsActive = false; }
        ConnectionText.Text = "—";
        SetStatus(Conn.Disconnected, "Геймпад відключено", "Підключи його знову (донгл або кабель).");
        RaiseCaps();
    }

    private async Task RunHealthCheck(bool initial)
    {
        if (_device == null) return;
        _busy = true; _healthy = false; RaiseCaps();
        SetStatus(Conn.Checking, "Перевіряю з'єднання…", "Після підключення геймпаду потрібно кілька секунд, щоб «прогрітися».");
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
            DeviceInfoText.Text = $"FW {info.Firmware} · батарея {(info.Battery >= 0 ? info.Battery + "%" : "?")}";
            ConnectionText.Text = info.Connection;
            ConnectionText.ToolTip = info.ConnectionDebug;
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
            SetStatus(Conn.Healthy, "Підключено, з'єднання стабільне", "Можна читати й записувати.");
            RaiseCaps();
            if (await ReadAllSlots(snapshotLabel: "on-connect")) ResetAutoReconnect();
        }
        else
        {
            SetStatus(Conn.Bad, "З'єднання погане — запис заблоковано",
                $"Причина: {reason}. Натисни «Перепідключити» (і поворуши стік), поки не стане зеленим.");
            RaiseCaps();
            AutoReconnect(reason);
        }
    }

    // ---------------------------------------------------------------- auto-reconnect

    private const int MaxAutoReconnects = 4;
    private static readonly string AutoReconnectFile = Path.Combine(ProjectRoot, "logs", "autoreconnect.txt");

    /// <summary>
    /// Restart the app to get a fresh connection, at most MaxAutoReconnects times in a row
    /// (counter survives the restart via a small file). Never while edits are unsaved.
    /// </summary>
    private async void AutoReconnect(string reason)
    {
        if (_dirty)
        {
            Log($"auto-reconnect skipped (unsaved edits): {reason}");
            return; // status already tells the user to press «Перепідключити»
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
            SetStatus(Conn.Bad, $"Автоперепідключення не допомогло ({count} спроби)",
                "Вийми й встав донгл або підключи кабель, поворуши стік, потім натисни «Перепідключити».");
            return;
        }

        count++;
        try { File.WriteAllText(AutoReconnectFile, count.ToString()); } catch { }
        Log($"auto-reconnect {count}/{MaxAutoReconnects}: {reason}");
        SetStatus(Conn.Checking, $"Автоматично перепідключаюсь… (спроба {count}/{MaxAutoReconnects})", $"Причина: {reason}. Поворуши стік — це іноді допомагає.");
        await Task.Delay(1500);
        if (_dirty) return;
        RestartApp();
    }

    private static void ResetAutoReconnect()
    {
        try { if (File.Exists(AutoReconnectFile)) File.Delete(AutoReconnectFile); } catch { }
    }

    private void RestartApp()
    {
        try
        {
            var pfn = global::Windows.ApplicationModel.Package.Current.Id.FamilyName;
            Log("restarting app for a fresh connection");
            // Start the new instance only ~3 s after this one has exited: launching it while the
            // old process still holds the controller makes the new connection stall.
            Process.Start(new ProcessStartInfo("cmd.exe",
                $"/c ping -n 4 127.0.0.1 >nul & start \"\" explorer.exe shell:AppsFolder\\{pfn}!App")
            { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
            _dirty = false;
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            Log("restart failed: " + ex.Message);
            MessageBox.Show(this, "Не вдалося перезапуститись: " + ex.Message, "Wolverine Tool");
        }
    }

    private async void Recheck_Click(object sender, RoutedEventArgs e) => await RunHealthCheck(initial: false);

    private void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardEdits()) return;
        // The Razer library registers itself with Windows when created and can't be
        // re-created in the same process, so a clean reconnect = restart the app.
        ResetAutoReconnect(); // a manual reconnect starts a fresh series of auto attempts
        RestartApp();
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
            MarkSessionBad($"слоти {string.Join(", ", failed)} перестали читатися");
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
        Log($"session marked BAD: {reason}");
        SetStatus(Conn.Bad, "З'єднання деградувало — запис заблоковано",
            $"{reason}. Натисни «Перепідключити» (і поворуши стік), поки не стане зеленим. Геймпад не змінено.");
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
            s.Detail = "з'єднання повертає сміття — потрібне перепідключення";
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
        if (!string.Equals(assigned.Name, s.DeviceName, StringComparison.Ordinal)) diff.Insert(0, $"ім'я «{s.DeviceName}»");
        s.State = diff.Count == 0 ? SlotState.Synced : SlotState.Different;
        s.Detail = diff.Count == 0 ? "" : string.Join("; ", diff.Take(4)) + (diff.Count > 4 ? $" … (+{diff.Count - 4})" : "");
        if (diff.Count == 0 && s.DeviceSettings.Lighting.Effect == Lighting.Unknown)
            s.Detail = "колір перевіряється лише для активного слоту";
    }

    private void UpdateAllSlotStates() { foreach (var s in Slots) UpdateSlotState(s); }

    private void SlotAssignment_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressSlotSave) return;
        _store.SaveSlots(Slots.ToDictionary(s => s.Slot, s => s.AssignedId));
        UpdateAllSlotStates();
    }

    private async void ReadSlot_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s || _device == null) return;
        _busy = true; RaiseCaps();
        var ok = await ReadSlot(s);
        _busy = false; RaiseCaps();
        if (!ok) MarkSessionBad($"слот {s.Slot} перестав читатися");
    }

    /// <summary>Open the profile assigned to this slot in the editor.</summary>
    private void EditSlotProfile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s) return;
        var p = Library.FirstOrDefault(x => x.Id == s.AssignedId);
        if (p == null) { MessageBox.Show(this, "Цьому слоту ще не призначено профіль з бібліотеки.", "Wolverine Tool"); return; }
        LibraryList.SelectedItem = p;
        LibraryList.ScrollIntoView(p);
    }

    private async void ReadAll_Click(object sender, RoutedEventArgs e) => await ReadAllSlots(snapshotLabel: "manual-read");

    private async void WriteSlot_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s) return;
        var p = Library.FirstOrDefault(x => x.Id == s.AssignedId);
        if (p == null) { MessageBox.Show(this, "Спершу вибери профіль з бібліотеки для цього слоту.", "Wolverine Tool"); return; }
        if (_dirty && _original?.Id == p.Id &&
            MessageBox.Show(this, "У редакторі є незбережені зміни цього профілю. Записати в геймпад ВЕРСІЮ З ФАЙЛУ (без цих змін)?",
                "Wolverine Tool", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        if (MessageBox.Show(this, $"Записати «{p.Name}» у слот {s.Slot}?", "Wolverine Tool", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        await WriteSlots(new[] { (s, p) });
    }

    private async void WriteAll_Click(object sender, RoutedEventArgs e)
    {
        var jobs = Slots.Select(s => (s, p: Library.FirstOrDefault(x => x.Id == s.AssignedId)))
                        .Where(j => j.p != null).Select(j => (j.s, j.p!)).ToArray();
        if (jobs.Length == 0) { MessageBox.Show(this, "Жодному слоту не призначено профіль.", "Wolverine Tool"); return; }
        var list = string.Join("\n", jobs.Select(j => $"  слот {j.s.Slot}: {j.Item2.Name}"));
        if (MessageBox.Show(this, $"Записати з файлів:\n{list}", "Wolverine Tool", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        await WriteSlots(jobs);
    }

    private async Task WriteSlots(IEnumerable<(SlotVM Slot, Profile Profile)> jobs)
    {
        if (_device == null || !_healthy) return;
        _busy = true; RaiseCaps();

        // Safety net: snapshot of what is on the controller right now.
        if (Slots.All(x => x.DeviceSettings != null))
            Log($"snapshot saved: {Path.GetFileName(_store.SaveSnapshot("before-write", Slots.Select(x => (x.Slot, x.DeviceName, x.DeviceSettings))))}");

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
                s.Detail = $"записано та перевірено {DateTime.Now:HH:mm:ss}";
                UpdateSlotState(s);
                if (s.State == SlotState.Synced) s.Detail = $"записано та перевірено {DateTime.Now:HH:mm:ss}";
            }
            else
            {
                failures.Add($"Слот {s.Slot}: {string.Join("; ", diff)}");
                await ReadSlot(s);
            }
        }
        _busy = false; RaiseCaps();

        if (failures.Count > 0)
        {
            Log("write failures: " + string.Join(" | ", failures));
            MessageBox.Show(this, "Не все записалось після 3 спроб:\n\n" + string.Join("\n", failures) +
                "\n\nСпробуй «Перепідключити» і повторити.", "Wolverine Tool", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        var readOk = info.ActiveSlot == s.Slot ? await ReadSlot(s) : true;
        _busy = false; RaiseCaps();
        if (!readOk) MarkSessionBad($"слот {s.Slot} перестав читатися");
    }

    private void SlotToLibrary_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotVM s) return;
        if (s.DeviceSettings == null) { MessageBox.Show(this, "Слот ще не прочитано (або читання не вдалося).", "Wolverine Tool"); return; }
        var p = s.DeviceSettings.Clone();
        p.Id = Guid.NewGuid().ToString("N")[..12];
        p.Name = UniqueName(Profile.Sanitize(s.DeviceName) is { Length: > 0 } n ? n : $"Slot {s.Slot}");
        p.Source = $"прочитано зі слоту {s.Slot} {DateTime.Now:yyyy-MM-dd HH:mm}";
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
        Library.Add(p);
        SortLibrary();
        s.AssignedId = p.Id;
        _store.SaveSlots(Slots.ToDictionary(x => x.Slot, x => x.AssignedId));
        UpdateAllSlotStates();
        LibraryList.SelectedItem = p;
        Log($"slot {s.Slot} saved to library as '{p.Name}'");
    }

    private async void RenameController_Click(object sender, RoutedEventArgs e)
    {
        if (_device == null) return;
        _busy = true; RaiseCaps();
        var err = await _device.SetControllerNameAsync(ControllerNameBox.Text);
        _busy = false; RaiseCaps();
        Log(err == null ? $"controller renamed to '{ControllerNameBox.Text}'" : $"rename failed: {err}");
        MessageBox.Show(this, err ?? "Ім'я геймпада змінено.", "Wolverine Tool");
    }

    // ================================================================ library

    private void LoadLibrary()
    {
        _suppressSlotSave = true;
        Library.Clear();
        foreach (var p in _store.LoadAll()) Library.Add(p);
        _suppressSlotSave = false;
        var slots = _store.LoadSlots();
        foreach (var s in Slots) s.AssignedId = slots[s.Slot] is { } id && Library.Any(p => p.Id == id) ? id : null;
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
        _store.SaveSlots(Slots.ToDictionary(s => s.Slot, s => s.AssignedId));
        UpdateAllSlotStates();
        Log($"import from {dir}: {imported} imported, {skipped} skipped");
        if (!silent) MessageBox.Show(this, $"Імпортовано: {imported}\nПропущено (вже є з такою назвою): {skipped}", "Wolverine Tool");
    }

    private void ImportRazer_Click(object sender, RoutedEventArgs e)
    {
        var latest = ProfileStore.FindLatestRazerBackup();
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Папка бекапу (з onboard-slots.json / cloud-profiles.json)",
            InitialDirectory = latest ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (dlg.ShowDialog(this) == true) ImportFrom(dlg.FolderName, silent: false);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.Root}\"") { UseShellExecute = true });

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardEdits()) return;
        var p = new Profile { Name = UniqueName("New profile") };
        p.HookChildren();
        _store.Save(p);
        Library.Add(p);
        SortLibrary();
        LibraryList.SelectedItem = p;
    }

    private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_original == null || !ConfirmDiscardEdits()) return;
        var p = _original.Clone();
        p.Id = Guid.NewGuid().ToString("N")[..12];
        p.Name = UniqueName(Profile.Sanitize(_original.Name + " copy"));
        _store.Save(p);
        Library.Add(p);
        SortLibrary();
        LibraryList.SelectedItem = p;
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_original == null) return;
        var usedIn = Slots.Where(s => s.AssignedId == _original.Id).Select(s => s.Slot).ToList();
        var msg = $"Видалити «{_original.Name}»?" + (usedIn.Count > 0 ? $"\nВін призначений слотам: {string.Join(", ", usedIn)}." : "") +
                  "\n(Файл переїде в profiles\\deleted, геймпад не змінюється.)";
        if (MessageBox.Show(this, msg, "Wolverine Tool", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        _store.Delete(_original);
        foreach (var s in Slots.Where(s => s.AssignedId == _original.Id)) s.AssignedId = null;
        _store.SaveSlots(Slots.ToDictionary(s => s.Slot, s => s.AssignedId));
        var removed = _original;
        PreserveAssignments(() => Library.Remove(removed));
        _dirty = false;
        ShowInEditor(null);
        UpdateAllSlotStates();
    }

    // ================================================================ editor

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

    private void ShowInEditor(Profile? p)
    {
        _original = p;
        _editing = p?.Clone();
        if (_editing != null) _editing.Changed = MarkDirty;
        _editing?.HookChildren();
        if (_editing != null)
        {
            // HookChildren forwards to Changed, which we just set
            foreach (var m in _editing.Mapping) m.Changed = MarkDirty;
            _editing.LeftTrigger.Changed = MarkDirty;
            _editing.RightTrigger.Changed = MarkDirty;
            _editing.Lighting.Changed = MarkDirty;
        }
        Editor.DataContext = _editing;
        RebuildColorList();
        UpdateLightingPanels();
        Editor.Visibility = _editing != null ? Visibility.Visible : Visibility.Collapsed;
        EditorHint.Visibility = _editing != null ? Visibility.Collapsed : Visibility.Visible;
        SourceText.Text = p == null ? "" : $"Файл змінено: {p.Modified:yyyy-MM-dd HH:mm}" + (p.Source != null ? $" · джерело: {p.Source}" : "");
        SetDirty(false);
    }

    private void MarkDirty() => SetDirty(true);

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
        if (!Catalog.IsHexColor(CustomColorBox.Text))
        { MessageBox.Show(this, "Колір має бути у форматі #RRGGBB, наприклад #FF8800.", "Wolverine Tool"); return; }
        if (_customColors.Count >= Catalog.MaxCustomColors)
        { MessageBox.Show(this, $"Можна мати максимум {Catalog.MaxCustomColors} власних кольорів (як і в оригінальній програмі).", "Wolverine Tool"); return; }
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
        var msg = $"Видалити власний колір {item.Hex}?" +
                  (users.Count > 0 ? $"\nЙого використовують: {string.Join(", ", users)} — вони отримають зелений (стандартний 1)." : "") +
                  "\nНаступні власні кольори зсунуться на одну позицію (профілі оновляться автоматично).";
        if (MessageBox.Show(this, msg, "Wolverine Tool", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;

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
        var r = MessageBox.Show(this, "Є незбережені зміни в профілі. Зберегти?", "Wolverine Tool", MessageBoxButton.YesNoCancel);
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return SaveEditing();
        SetDirty(false);
        return true;
    }

    private bool SaveEditing()
    {
        if (_editing == null || _original == null) return true;
        var name = Profile.Sanitize(_editing.Name);
        if (name.Length == 0) { MessageBox.Show(this, "Назва не може бути порожньою (тільки латиниця, цифри, пробіли, символи).", "Wolverine Tool"); return false; }
        if (Library.Any(p => p.Id != _original.Id && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        { MessageBox.Show(this, "Профіль з такою назвою вже існує.", "Wolverine Tool"); return false; }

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
        UpdateAllSlotStates();
        return true;
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveEditing();

    private void Revert_Click(object sender, RoutedEventArgs e) => ShowInEditor(_original);

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!ConfirmDiscardEdits()) e.Cancel = true;
    }
}
