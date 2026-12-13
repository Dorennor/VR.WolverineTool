using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;

using ControllerAPIs;

using WolverineTool.Helpers;
using WolverineTool.Localization;
using WolverineTool.Models.Device;
using WolverineTool.Models.Enums;
using WolverineTool.Models.Settings;
using WolverineTool.Services;
using WolverineTool.Views;

namespace WolverineTool
{
    /// <summary>Connection: Razer's library, presence, health check, firmware, controller events and reconnects.</summary>
    public partial class MainWindow
    {
        private const int MaxAutoReconnects = 4;
        private const int MaxRefreshRetries = 20;
        private const double StallSeconds = 8;

        /// <summary>Reads that fail this soon after the window lost focus are the foreground rule, not a broken session.</summary>
        private static readonly TimeSpan FocusLossGrace = TimeSpan.FromSeconds(30);

        private readonly HashSet<int> pendingSlotRefresh = [];
        private Hailey? hailey;
        private DispatcherTimer? watchdog;
        private DispatcherTimer? presenceTimer;
        private DispatcherTimer? refreshTimer;
        private DateTime watchStarted;
        private DateTime lastDeactivated = DateTime.MinValue;
        private bool sawAdding;
        private bool pendingHealthCheck;
        private string? pendingAutoReconnect;
        private bool refreshWaitingForFocus;
        private bool pendingInfoRefresh;
        private int refreshRetries;
        private bool firmwareChecked;
        private Presence? presence;
        private ControllerMode? presenceMode;
        private string? libraryError;
        private int pcReconnects;
        private DeviceInfo? lastInfo;

        /// <summary>No cable / dongle, or the controller is off: nothing to wait for.</summary>
        private bool ControllerUnavailable => this.presence is Presence.Absent or Presence.Off && this.device == null;

        /// <summary>Only Razer's Xbox-mode library has the foreground rule; PC mode works in the background too.</summary>
        private bool NeedsFocus
        {
            get
            {
                if (this.device != null)
                    return this.device.NeedsForeground;

                return this.presenceMode != ControllerMode.Pc;
            }
        }

        private void OnControllerAdding()
        {
            this.sawAdding = true;
            this.Log("controller: adding");
        }

        private void WatchdogTick()
        {
            if (this.device != null)
            {
                this.watchdog?.Stop();

                return;
            }

            // The status is shown by PresenceTick; in PC mode Razer's library has nothing to find.
            if (this.ControllerUnavailable || this.presenceMode == ControllerMode.Pc)
            {
                this.watchStarted = DateTime.Now;

                return;
            }

            var started = this.watchStarted;

            try
            {
                var list = this.hailey?.getControllers();

                if (list != null && list.Count > 0)
                {
                    this.OnControllerAdded(list[0]);

                    return;
                }
            }
            catch (Exception)
            {
                // The library throws while it is still initializing; the next tick asks again.
            }

            // The controller only connects while the app is in front (foreground rule): don't count background time as a stall.
            if (!AppInForeground)
            {
                this.watchStarted = DateTime.Now;
                this.ShowNeedFocus();

                return;
            }

            if ((DateTime.Now - started).TotalSeconds <= StallSeconds)
                return;

            if (this.sawAdding)
            {
                this.watchdog?.Stop();
                this.AutoReconnect(Loc.T("S.Stalled"));
            }
            else
            {
                this.SetStatus(ConnectionState.Waiting, "S.NotFound", "S.NotFoundDetail");
            }
        }

        private async void OnControllerAdded(HaileyControllerObject controller)
        {
            if (this.device != null)
                return;

            this.device = this.deviceFactory.CreateXbox(controller);
            this.Log($"controller added: {this.device.Id}");
            this.RaiseCaps();

            if (!AppInForeground)
            {
                this.pendingHealthCheck = true;
                this.ShowNeedFocus();

                return;
            }

            await this.RunHealthCheck(initial: true);
        }

        private void ShowNeedFocus()
        {
            // "Not connected / off" is more important than "click the window".
            if (!this.ControllerUnavailable)
                this.SetStatus(ConnectionState.Waiting, "S.NeedFocus", "S.NeedFocusDetail");
        }

        /// <summary>Presence polling, firmware-update check and automatic backup — all independent of the controller.</summary>
        private void StartBackgroundChecks()
        {
            this.PresenceTick();
            this.presenceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            this.presenceTimer.Tick += (_, _) => this.PresenceTick();
            this.presenceTimer.Start();

            this.UpdateFirmwareNotice();
            _ = this.CheckFirmwareUpdatesAsync();

            _ = Task.Run(() =>
            {
                var zip = this.backup.AutoBackupIfDue();

                if (zip != null)
                    this.Log(Loc.F("L.AutoBackupDone", zip));
            });
        }

        private void PresenceTick()
        {
            // Query failed: don't guess.
            if (this.presenceService.Check() is not { } result)
                return;

            this.FollowPcConnection(result);

            // Switched to the other mode, or a PC-mode controller went away (Razer's library reports Xbox-mode removals itself).
            if (this.device != null && (result.Mode != this.device.Mode || (result.Mode == ControllerMode.Pc && result.State != Presence.On)))
                this.OnControllerRemoved(this.device.Id);

            if (result.State == this.presence && result.Mode == this.presenceMode)
                return;

            var first = this.presence == null;
            this.presence = result.State;
            this.presenceMode = result.Mode;

            switch (result.State)
            {
                case Presence.Absent:
                    this.Log("Windows doesn't see the controller (no cable / dongle)");

                    if (this.device != null)
                        this.OnControllerRemoved(this.device.Id);

                    this.SetStatus(ConnectionState.Absent, "S.Absent", "S.AbsentDetail");
                    break;

                case Presence.Off:
                    this.Log($"cable / dongle connected, controller not answering (off, {result.Mode} mode): {string.Join(", ", result.Ids)}");

                    // The library tells us itself if a connected controller goes away; only update the status.
                    if (this.device == null)
                        this.SetStatus(ConnectionState.Absent, "S.Off", "S.OffDetail");

                    break;

                case Presence.On:
                    this.Log($"controller is on ({result.Mode} mode): {string.Join(", ", result.Ids)}");

                    if (result.Mode == ControllerMode.Pc)
                        this.ConnectPc(this.ChoosePcPath(result));
                    else if (this.libraryError is { } error)
                        this.SetStatus(ConnectionState.Bad, () => Loc.T("S.LibFailed"), () => error);
                    else if (!first && this.device == null)
                        this.OnControllerPoweredOn();

                    break;

                default:
                    break;
            }
        }

        /// <summary>PC mode: open the HID configuration interface ourselves (no Razer library, no foreground rule).</summary>
        private async void ConnectPc(string? configPath)
        {
            if (this.device != null || configPath == null)
                return;

            try
            {
                this.device = this.deviceFactory.CreatePc(configPath);
                this.pcPath = configPath;
            }
            catch (Exception ex)
            {
                this.Log("PC mode: can't open the controller: " + ex.Message);
                this.SetStatus(ConnectionState.Bad, () => Loc.T("S.PcOpenFailed"), () => ex.Message);

                return;
            }

            this.Log($"controller connected in PC mode: {this.device.Id}");
            this.RaiseCaps();
            await this.RunHealthCheck(initial: true);
        }

        /// <summary>PC mode needs no app restart: drop the session and let the next presence check open a new one.</summary>
        private void ReconnectPc(string reason)
        {
            if (this.pcReconnects >= MaxAutoReconnects)
            {
                this.Log($"PC mode: gave up reconnecting after {this.pcReconnects} attempts: {reason}");
                this.ShowConnectionProblem(reason);

                return;
            }

            this.pcReconnects++;
            this.Log($"PC mode: reconnect {this.pcReconnects}/{MaxAutoReconnects}: {reason}");

            // Cable and dongle both plugged in: when this one doesn't work, the other may be the one that reaches the controller.
            if (!this.healthy)
                this.nextPcPath = this.seenPcPaths.FirstOrDefault(p => !string.Equals(p, this.pcPath, StringComparison.OrdinalIgnoreCase));

            if (this.device != null)
                this.OnControllerRemoved(this.device.Id);

            this.presence = null;
        }

        /// <summary>Turned on / plugged in: the Razer library picks it up (while the app is in front).</summary>
        private void OnControllerPoweredOn()
        {
            this.sawAdding = false;
            this.watchStarted = DateTime.Now;

            if (AppInForeground)
                this.SetStatus(ConnectionState.Waiting, "S.Searching", "S.SearchingDetail");
            else
                this.ShowNeedFocus();

            this.watchdog?.Start();
        }

        private async Task CheckFirmwareUpdatesAsync()
        {
            try
            {
                var latest = await this.firmwareUpdates.FetchAsync();

                if (latest == null)
                {
                    this.Log("firmware check: Razer's server not reachable");

                    return;
                }

                this.settings.Current.LatestFirmware = new FirmwareRecord
                {
                    Controller = latest.Controller,
                    Radio = latest.Radio,
                    Dongle = latest.Dongle,
                    SeenAt = DateTime.Now,
                };

                this.settings.Save();
                this.Log($"firmware check: latest from Razer — controller {latest.Controller}, radio {latest.Radio}, dongle {latest.Dongle}");
                this.UpdateFirmwareNotice();
            }
            catch (Exception ex)
            {
                this.Log("firmware check failed: " + ex.Message);
            }
        }

        /// <summary>Show "update available" when Razer publishes newer firmware than the controller had on its last healthy connect.</summary>
        private void UpdateFirmwareNotice()
        {
            var latest = this.settings.Current.LatestFirmware;
            var mine = this.settings.Current.LastSeenFirmware();
            var lines = new List<string>();

            if (latest != null && mine != null)
            {
                if (FirmwareVersion.IsNewer(latest.Controller, mine.Controller))
                    lines.Add($"{Loc.T("Set.FwController")} {mine.Controller} → {latest.Controller}");

                if (FirmwareVersion.IsNewer(latest.Radio, mine.Radio))
                    lines.Add($"{Loc.T("Set.FwRadio")} {mine.Radio} → {latest.Radio}");

                if (FirmwareVersion.IsNewer(latest.Dongle, mine.Dongle))
                    lines.Add($"{Loc.T("Set.FwDongle")} {mine.Dongle} → {latest.Dongle}");
            }

            if (lines.Count == 0)
            {
                this.FirmwareNotice.Visibility = Visibility.Collapsed;

                return;
            }

            this.FirmwareNoticeText.Text = Loc.T("H.FwUpdate");
            this.FirmwareNotice.ToolTip = string.Join("\n", lines);
            this.FirmwareNotice.Visibility = Visibility.Visible;
        }

        private void GetUpdater_Click(object sender, RoutedEventArgs e)
        {
            this.shell.OpenUrl(this.firmwareUpdates.UpdaterPage);
        }

        private async void OnAppActivated()
        {
            if (this.pendingAutoReconnect is { } reason)
            {
                this.pendingAutoReconnect = null;
                this.AutoReconnect(reason);

                return;
            }

            if (this.pendingHealthCheck && this.device != null && !this.busy)
            {
                this.pendingHealthCheck = false;
                await this.RunHealthCheck(initial: true);

                return;
            }

            if (this.healthy && this.statusState == ConnectionState.Waiting)
                this.ShowHealthy();

            if (this.refreshWaitingForFocus)
            {
                this.refreshWaitingForFocus = false;
                this.refreshTimer?.Start();
            }
        }

        private void OnAppDeactivated()
        {
            this.lastDeactivated = DateTime.Now;

            if (this.healthy && !this.busy && this.NeedsFocus)
                this.SetStatus(ConnectionState.Waiting, "S.Paused", "S.NeedFocusDetail");
        }

        private void OnControllerRemoved(string id)
        {
            this.Log($"controller removed: {id}");
            this.device?.Dispose();
            this.device = null;
            this.healthy = false;
            this.pollingAvailable = false;

            foreach (var slot in this.Slots)
            {
                slot.State = SlotState.Unknown;
                slot.IsActive = false;
            }

            this.ConnectionText.Text = "—";
            this.SetStatus(ConnectionState.Disconnected, "S.Disconnected", "S.DisconnectedDetail");
            this.RaiseCaps();
        }

        private async Task RunHealthCheck(bool initial)
        {
            if (this.device == null)
                return;

            this.healthy = false;
            this.SetBusy(true);
            this.SetStatus(ConnectionState.Checking, "S.Checking", "S.CheckingDetail");

            // Razer's library needs a moment after it reports the controller.
            if (initial && this.device.NeedsForeground)
                await Task.Delay(2500);

            var reason = string.Empty;
            DeviceInfo? info = null;

            for (var attempt = 1; attempt <= 4 && this.device != null; attempt++)
            {
                var result = await this.device.HealthCheckAsync();
                info = result.Info;
                reason = result.Reason;
                this.Log($"health check #{attempt}: {DescribeHealth(result)}  name='{info.Name}' fw={info.Firmware} battery={info.Battery} charging={info.Charging} active={info.ActiveSlot}");

                if (result.Healthy)
                {
                    this.healthy = true;

                    break;
                }

                await Task.Delay(1500);
            }

            this.busy = false;

            if (info != null)
                this.ApplyDeviceInfo(info);

            if (!this.healthy)
            {
                this.SetStatus(ConnectionState.Bad, () => Loc.T("S.Bad"), () => Loc.F("S.BadDetail", reason));
                this.RaiseCaps();
                this.AutoReconnect(reason);

                return;
            }

            this.ShowHealthy();
            this.RaiseCaps();
            await this.LoadGlobalPolling();

            if (await this.ReadAllSlots(snapshotLabel: "on-connect"))
            {
                this.ResetAutoReconnect();
                this.pcReconnects = 0;
                await this.CheckInterruptedWrite();
                this.CheckFirmware();
            }
        }

        private void ShowHealthy()
        {
            if (this.device is { Mode: ControllerMode.Pc })
                this.SetStatus(ConnectionState.Healthy, "S.HealthyPc", "S.HealthyPcDetail");
            else
                this.SetStatus(ConnectionState.Healthy, "S.Healthy", "S.HealthyDetail");
        }

        private static string DescribeHealth(HealthCheckResult result)
        {
            if (result.Healthy)
                return "OK";

            return "BAD: " + result.Reason;
        }

        private void ApplyDeviceInfo(DeviceInfo info)
        {
            this.lastInfo = info;
            this.RenderDeviceInfo();
            this.Log($"connection: {info.Connection} ({info.ConnectionDebug}), serial '{info.Serial}'");

            if (WolverineDevice.IsSaneName(info.Name))
            {
                this.ControllerNameBox.Text = info.Name;
                this.RememberControllerName(info.Name);
            }
            else if (info.Mode == ControllerMode.Pc && this.settings.Current.LastControllerName is { } known)
            {
                this.ControllerNameBox.Text = known;
            }

            foreach (var slot in this.Slots)
                slot.IsActive = slot.Slot == info.ActiveSlot;

            // Open the active slot's profile in the editor if nothing is being edited.
            if (this.original == null && this.Slots.FirstOrDefault(s => s.IsActive)?.AssignedId is { } id && this.FindProfile(id) is { } profile)
                this.LibraryList.SelectedItem = profile;
        }

        private void RenderDeviceInfo()
        {
            if (this.lastInfo is not { } info)
                return;

            var battery = BatteryText.Format(info.Battery, info.Charging, info.DockFwRaw == DeviceInfo.NoDongle);
            this.DeviceInfoText.Text = Loc.F("H.DeviceInfo", info.Firmware, battery);

            if (info.Battery >= 0)
                this.DeviceInfoText.ToolTip = Loc.F("Tip.Battery", info.Battery);
            else
                this.DeviceInfoText.ToolTip = null;
            this.SerialBox.Text = info.Serial;

            if (string.IsNullOrWhiteSpace(info.Serial))
                this.SerialPanel.Visibility = Visibility.Collapsed;
            else
                this.SerialPanel.Visibility = Visibility.Visible;
            this.ConnectionText.Text = info.ConnectionAndMode;
            this.ConnectionText.ToolTip = info.ConnectionDebug;

            // Cable <-> dongle changes which polling rates are offered.
            this.UpdateGlobalPollingCaps();
        }

        /// <summary>
        /// Remember the firmware versions of this controller and warn when they changed since the
        /// last healthy connect (a firmware update may change how the controller talks to us).
        /// Only called from a healthy session, so the versions are trustworthy.
        /// </summary>
        private void CheckFirmware()
        {
            // Firmware records are keyed by the Xbox-mode id; PC mode reports the plain serial (linking them is still open).
            if (this.firmwareChecked || this.lastInfo is not { } info || this.device is not { Mode: ControllerMode.Xbox })
                return;

            this.firmwareChecked = true;

            if (info.Firmware == FirmwareVersion.Zero)
                return;

            var known = this.settings.Current.KnownFirmware;
            known.TryGetValue(info.Id, out var old);
            var record = new FirmwareRecord
            {
                Name = KnownOr(WolverineDevice.IsSaneName(info.Name), info.Name, old?.Name),
                Controller = info.Firmware,
                Radio = KnownOr(info.RadioFirmware != FirmwareVersion.Zero, info.RadioFirmware, old?.Radio),

                // Dongle firmware is only readable over the dongle.
                Dongle = info.DongleFirmware ?? old?.Dongle ?? string.Empty,
                SeenAt = DateTime.Now,
            };

            var changes = new List<string>();

            if (old != null)
            {
                AddFirmwareChange(changes, "Set.FwController", old.Controller, record.Controller);
                AddFirmwareChange(changes, "Set.FwRadio", old.Radio, record.Radio);

                if (info.DongleFirmware != null)
                    AddFirmwareChange(changes, "Set.FwDongle", old.Dongle, record.Dongle);
            }

            known[info.Id] = record;
            this.settings.Save();
            this.UpdateFirmwareNotice();

            var line = $"firmware: controller {record.Controller}, radio {record.Radio}, dongle {info.DongleFirmware ?? "n/a (cable)"}";

            if (changes.Count == 0)
            {
                this.Log(line);

                return;
            }

            this.Log($"{line} — CHANGED since {old!.SeenAt:yyyy-MM-dd HH:mm}");
            this.Tell(Loc.F("M.FirmwareChanged", string.Join("\n", changes), TestedFirmware.Controller, TestedFirmware.Radio, TestedFirmware.Dongle), DialogKind.Warning);
        }

        private static string KnownOr(bool isKnown, string value, string? fallback)
        {
            if (isKnown)
                return value;

            return fallback ?? string.Empty;
        }

        private static void AddFirmwareChange(List<string> changes, string labelKey, string before, string now)
        {
            if (!string.IsNullOrEmpty(before) && !string.IsNullOrEmpty(now) && before != now)
                changes.Add(Loc.F("M.FirmwareChangeLine", Loc.T(labelKey), before, now));
        }

        /// <summary>
        /// The controller reports changes made on the controller itself (profile switch via shortcut,
        /// remapping, haptics, lighting) and battery events as JSON:
        /// {"notification":{"serialNumber":..,"type":..,"value":..}}. Keep the UI in sync with them.
        /// </summary>
        private void OnDeviceNotification(string json)
        {
            if (this.log.Verbose)
                this.Log($"device callback: {json}");

            JsonNode? note;

            try
            {
                note = JsonNode.Parse(json)?["notification"];
            }
            catch (Exception)
            {
                return;
            }

            // E.g. firmware-update progress uses "command".
            if (note == null || this.device == null)
                return;

            var serial = note["serialNumber"]?.ToString();

            if (!string.IsNullOrEmpty(serial) && serial != this.device.Id)
                return;

            var type = note["type"]?.ToString() ?? string.Empty;
            var value = note["value"]?.ToString() ?? string.Empty;
            this.Log($"controller event: {type} {value}");

            switch (type)
            {
                case "profileswitching":
                    if (int.TryParse(value, out var slot) && slot is >= 1 and <= 4)
                        this.OnActiveSlotSwitched(slot);

                    break;

                case "remapping":
                case "hapticstrength":
                case "chromabrightness":
                case "chromaeffect":
                case "chromaanimationspeed":
                case "chromacolor":
                    // Changed with the controller's own shortcuts → re-read the active slot.
                    if (this.Slots.FirstOrDefault(s => s.IsActive) is { } active)
                        this.ScheduleRefresh(active.Slot);

                    break;

                default:
                    if (type.Contains("charg", StringComparison.OrdinalIgnoreCase) || type.Contains("batt", StringComparison.OrdinalIgnoreCase) || type == "low")
                        this.ScheduleRefresh(null);

                    break;
            }
        }

        private void OnActiveSlotSwitched(int slot)
        {
            foreach (var item in this.Slots)
                item.IsActive = item.Slot == slot;

            if (this.lastInfo != null)
                this.lastInfo = this.lastInfo with { ActiveSlot = slot };

            // Its color is readable now that it's active.
            this.ScheduleRefresh(slot);
        }

        /// <summary>Debounced re-read of slots (null = device info); waits while a read or write is running.</summary>
        private void ScheduleRefresh(int? slot)
        {
            if (slot is int number)
                this.pendingSlotRefresh.Add(number);
            else
                this.pendingInfoRefresh = true;

            this.refreshRetries = 0;

            if (this.refreshTimer == null)
            {
                this.refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                this.refreshTimer.Tick += async (_, _) => await this.RefreshTick();
            }

            this.refreshTimer.Stop();
            this.refreshTimer.Start();
        }

        private async Task RefreshTick()
        {
            this.refreshTimer?.Stop();

            if (this.device == null)
            {
                this.pendingSlotRefresh.Clear();
                this.pendingInfoRefresh = false;

                return;
            }

            // Resumes on activation.
            if (this.NeedsFocus && !AppInForeground)
            {
                this.refreshWaitingForFocus = true;

                return;
            }

            if (this.busy || !this.healthy)
            {
                // Try again a bit later.
                if (++this.refreshRetries < MaxRefreshRetries)
                    this.refreshTimer?.Start();

                return;
            }

            var slots = this.pendingSlotRefresh.ToList();
            var info = this.pendingInfoRefresh;
            this.pendingSlotRefresh.Clear();
            this.pendingInfoRefresh = false;

            this.SetBusy(true);
            var failed = new List<int>();

            if (info)
            {
                var fresh = await this.device.ReadInfoAsync();

                if (fresh.Battery >= 0)
                {
                    this.lastInfo = fresh;
                    this.RenderDeviceInfo();
                }
            }

            foreach (var number in slots)
            {
                if (this.Slots.FirstOrDefault(x => x.Slot == number) is { } slot && !await this.ReadSlot(slot))
                    failed.Add(number);
            }

            this.SetBusy(false);

            if (failed.Count > 0)
                this.MarkSessionBad(Loc.F("S.SlotsStoppedReading", string.Join(", ", failed)));
        }

        /// <summary>The connection degraded mid-session: block writes until reconnect.</summary>
        private void MarkSessionBad(string reason)
        {
            this.healthy = false;

            // Reads that ran while the app was (even briefly) in the background return garbage — that is
            // the foreground rule, not a broken session: check again once the app is in front.
            if (this.NeedsFocus && (!AppInForeground || DateTime.Now - this.lastDeactivated < FocusLossGrace))
            {
                this.Log($"reads failed while the app was in the background ({reason}) — re-checking when it is active");
                this.RaiseCaps();

                if (!AppInForeground)
                {
                    this.pendingHealthCheck = true;
                    this.ShowNeedFocus();

                    return;
                }

                // Don't loop: a second failure in front is a real one.
                this.lastDeactivated = DateTime.MinValue;
                this.Dispatcher.BeginInvoke(this.RecheckSoon);

                return;
            }

            this.Log($"session marked BAD: {reason}");
            this.SetStatus(ConnectionState.Bad, () => Loc.T("S.Degraded"), () => Loc.F("S.DegradedDetail", reason));
            this.RaiseCaps();
            this.AutoReconnect(reason);
        }

        private async void RecheckSoon()
        {
            await Task.Delay(1000);

            if (this.device != null && !this.busy)
                await this.RunHealthCheck(initial: false);
        }

        /// <summary>
        /// Restart the app to get a fresh connection, at most MaxAutoReconnects times in a row
        /// (counter survives the restart via a small file). Unsaved edits survive as a draft
        /// (see SaveSession). Never while the app is in the background: there the "failure" is just
        /// the foreground rule — re-check when the user comes back instead.
        /// </summary>
        private async void AutoReconnect(string reason)
        {
            if (this.presenceMode == ControllerMode.Pc)
            {
                this.ReconnectPc(reason);

                return;
            }

            if (!AppInForeground)
            {
                this.Log($"auto-reconnect deferred (app in background): {reason}");

                if (this.device != null)
                    this.pendingHealthCheck = true;
                else
                    this.pendingAutoReconnect = reason;

                this.ShowNeedFocus();

                return;
            }

            if (!this.settings.Current.AutoReconnect)
            {
                // Default: never restart on our own — tell the user and let them choose the moment.
                this.Log($"connection problem (auto-reconnect is off): {reason}");
                this.ShowConnectionProblem(reason);

                return;
            }

            var count = this.ReadAutoReconnectCount();

            if (count >= MaxAutoReconnects)
            {
                this.Log($"auto-reconnect gave up after {count} attempts: {reason}");
                this.ResetAutoReconnect();
                this.SetStatus(ConnectionState.Bad, () => Loc.F("S.AutoGaveUp", count), () => Loc.T("S.AutoGaveUpDetail"));

                return;
            }

            count++;
            this.WriteAutoReconnectCount(count);
            this.Log($"auto-reconnect {count}/{MaxAutoReconnects}: {reason}");
            this.SetStatus(ConnectionState.Checking, () => Loc.F("S.AutoReconnecting", count, MaxAutoReconnects), () => Loc.F("S.AutoReconnectingDetail", reason));
            await Task.Delay(1500);

            if (!AppInForeground)
            {
                this.pendingAutoReconnect = reason;
                this.ShowNeedFocus();

                return;
            }

            if (!this.ConfirmRestartWithEdits())
            {
                this.ShowConnectionProblem(reason);

                return;
            }

            this.restart.Restart();
        }

        private void ShowConnectionProblem(string reason)
        {
            this.SetStatus(ConnectionState.Bad, () => Loc.T("S.ConnProblem"), () => Loc.F("S.ConnProblemDetail", reason));
        }

        /// <summary>Attempts in a row; a counter older than 3 minutes belongs to an earlier series.</summary>
        private int ReadAutoReconnectCount()
        {
            var file = this.paths.AutoReconnectFile;

            try
            {
                if (File.Exists(file) && DateTime.Now - File.GetLastWriteTime(file) < TimeSpan.FromMinutes(3) && int.TryParse(File.ReadAllText(file).Trim(), out var count))
                    return count;
            }
            catch (Exception)
            {
                // Unreadable counter: start a new series.
            }

            return 0;
        }

        private void WriteAutoReconnectCount(int count)
        {
            try
            {
                Directory.CreateDirectory(this.paths.LogsDir);
                File.WriteAllText(this.paths.AutoReconnectFile, count.ToString());
            }
            catch (Exception)
            {
                // Without the counter the limit can't hold across restarts; the user can still turn auto-reconnect off.
            }
        }

        private void ResetAutoReconnect()
        {
            try
            {
                if (File.Exists(this.paths.AutoReconnectFile))
                    File.Delete(this.paths.AutoReconnectFile);
            }
            catch (Exception)
            {
                // Expires by itself after 3 minutes.
            }
        }

        /// <summary>
        /// Reconnecting restarts the app. With unsaved edits ask first: save them to the file,
        /// keep them as an unsaved draft (restored after the restart), or don't reconnect now.
        /// </summary>
        private bool ConfirmRestartWithEdits()
        {
            if (!this.dirty || this.editing == null)
                return true;

            var answer = MessageDialog.Show(this, Loc.F("M.SaveBeforeReconnect", this.editing.Name), DialogButtons.YesNoCancel, DialogKind.Question, primaryText: Loc.T("M.SaveAndReconnect"), secondaryText: Loc.T("M.ReconnectNoSave"));

            switch (answer)
            {
                case DialogAnswer.Yes:
                    return this.SaveEditing();

                case DialogAnswer.No:
                    // SaveSession keeps them as a draft.
                    return true;

                default:
                    return false;
            }
        }

        private async void Recheck_Click(object sender, RoutedEventArgs e)
        {
            await this.RunHealthCheck(initial: false);
        }

        private void Reconnect_Click(object sender, RoutedEventArgs e)
        {
            if (this.presenceMode == ControllerMode.Pc)
            {
                this.pcReconnects = 0;
                this.ReconnectPc("manual reconnect");

                return;
            }

            // Razer's library can't be re-created in the same process and can't live in a helper process
            // (foreground rule), so a clean reconnect = restart the app; the session is carried over.
            if (!this.ConfirmRestartWithEdits())
                return;

            // A manual reconnect starts a fresh series of auto attempts.
            this.ResetAutoReconnect();
            this.restart.Restart();
        }

        /// <summary>PC mode can't read the controller's name: keep the one from Xbox mode to show there.</summary>
        private void RememberControllerName(string name)
        {
            if (this.settings.Current.LastControllerName == name)
                return;

            this.settings.Current.LastControllerName = name;
            this.settings.Save();
        }

        private async void RenameController_Click(object sender, RoutedEventArgs e)
        {
            if (this.device == null)
                return;

            this.SetBusy(true);
            var error = await this.device.SetControllerNameAsync(this.ControllerNameBox.Text);
            this.SetBusy(false);

            if (error == null)
            {
                this.Log($"controller renamed to '{this.ControllerNameBox.Text}'");
                this.RememberControllerName(this.ControllerNameBox.Text);
                this.Tell(Loc.T("M.Renamed"), DialogKind.Success);
            }
            else
            {
                this.Log($"rename failed: {error}");
                this.Tell(error, DialogKind.Warning);
            }
        }
    }
}