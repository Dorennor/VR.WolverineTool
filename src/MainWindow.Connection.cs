using System.Windows;
using System.Windows.Threading;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Models.Settings;
using VR.WolverineTool.Views;

namespace VR.WolverineTool
{
    /// <summary>Connection: presence, health check, firmware, following changes made on the controller, and reconnects.</summary>
    public partial class MainWindow
    {
        private const int MaxAutoReconnects = 4;
        private const int MaxRefreshRetries = 20;

        /// <summary>Reads that fail this soon after the window lost focus are the foreground rule, not a broken session.</summary>
        private static readonly TimeSpan FocusLossGrace = TimeSpan.FromSeconds(30);

        private static readonly TimeSpan InfoRefreshInterval = TimeSpan.FromMinutes(1);

        private readonly HashSet<int> pendingSlotRefresh = [];
        private DispatcherTimer? presenceTimer;
        private DispatcherTimer? refreshTimer;
        private DateTime lastDeactivated = DateTime.MinValue;
        private bool pendingHealthCheck;
        private bool pendingConnect;
        private bool connecting;
        private bool refreshWaitingForFocus;
        private bool pendingInfoRefresh;
        private int refreshRetries;
        private bool firmwareChecked;
        private Presence? presence;
        private ControllerMode? presenceMode;
        private PresenceResult? lastPresence;
        private int reconnects;
        private DeviceInfo? lastInfo;
        private DateTime lastInfoRefresh;
        private bool following;

        /// <summary>No cable / dongle, or the controller is off: nothing to wait for.</summary>
        private bool ControllerUnavailable => this.presence is Presence.Absent or Presence.Off && this.device == null;

        /// <summary>Windows passes the controller's replies to the app in front only; that is Xbox mode, PC mode works in the background too.</summary>
        private bool NeedsFocus
        {
            get
            {
                if (this.device != null)
                    return this.device.NeedsForeground;

                return this.presenceMode != ControllerMode.Pc;
            }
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
            _ = this.CheckAppUpdateAsync();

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

            this.lastPresence = result;
            this.FollowPcConnection(result);

            // Switched to the other mode, turned off or unplugged.
            if (this.device != null && (result.Mode != this.device.Mode || result.State != Presence.On))
                this.OnControllerRemoved(this.device.Id);

            if (result.State == this.presence && result.Mode == this.presenceMode)
            {
                _ = this.FollowController();

                return;
            }

            this.presence = result.State;
            this.presenceMode = result.Mode;

            switch (result.State)
            {
                case Presence.Absent:
                    this.Log("Windows doesn't see the controller (no cable / dongle)");

                    this.SetStatus(ConnectionState.Absent, "S.Absent", "S.AbsentDetail");
                    break;

                case Presence.Off:
                    this.Log($"cable / dongle connected, controller not answering (off, {result.Mode} mode): {string.Join(", ", result.Ids)}");

                    this.SetStatus(ConnectionState.Absent, "S.Off", "S.OffDetail");
                    break;

                case Presence.On:
                    this.Log($"controller is on ({result.Mode} mode): {string.Join(", ", result.Ids)}");
                    _ = this.ConnectAsync();
                    break;

                default:
                    break;
            }
        }

        /// <summary>
        /// Opens the connection for the mode the controller is in. In Xbox mode only while the app is in front, otherwise as
        /// soon as the user comes back.
        /// </summary>
        private async Task ConnectAsync()
        {
            if (this.device != null || this.connecting || this.lastPresence is not { State: Presence.On } target)
                return;

            if (target.Mode == ControllerMode.Xbox && !AppInForeground)
            {
                this.pendingConnect = true;
                this.ShowNeedFocus();

                return;
            }

            this.pendingConnect = false;
            this.connecting = true;
            this.SetStatus(ConnectionState.Waiting, "S.Searching", "S.SearchingDetail");

            try
            {
                string? configPath = null;

                if (target.Mode == ControllerMode.Pc)
                    configPath = this.ChoosePcPath(target);

                // Off the UI thread: Windows can take a few seconds to list the controller.
                var session = await Task.Run(() => this.OpenSession(target.Mode, configPath));

                // Unplugged or switched to the other mode meanwhile.
                if (this.lastPresence is not { State: Presence.On } now || now.Mode != target.Mode)
                {
                    session.Dispose();
                    this.presence = null;

                    return;
                }

                this.device = session;
                this.pcPath = configPath;
            }
            catch (Exception ex)
            {
                this.Log($"can't open the controller ({target.Mode} mode): {ex.Message}");
                this.Reconnect(ex.Message);

                return;
            }
            finally
            {
                this.connecting = false;
            }

            this.Log($"controller connected in {target.Mode} mode");
            this.RaiseCaps();
            await this.RunHealthCheck(initial: true);
        }

        private IControllerSession OpenSession(ControllerMode mode, string? configPath)
        {
            if (mode == ControllerMode.Xbox)
                return this.deviceFactory.CreateXbox();

            if (configPath == null)
                throw new InvalidOperationException("no configuration interface");

            return this.deviceFactory.CreatePc(configPath);
        }

        /// <summary>
        /// Drops the session and lets the next presence check open a new one, at most <see cref="MaxAutoReconnects"/> times in a
        /// row. Unsaved edits are not touched. In the background Xbox mode waits instead: there the "failure" is only Windows'
        /// foreground rule.
        /// </summary>
        private void Reconnect(string reason)
        {
            if (this.NeedsFocus && !AppInForeground)
            {
                this.Log($"reconnect deferred (app in background): {reason}");

                if (this.device != null)
                    this.pendingHealthCheck = true;
                else
                    this.pendingConnect = true;

                this.ShowNeedFocus();

                return;
            }

            if (this.reconnects >= MaxAutoReconnects)
            {
                this.Log($"gave up reconnecting after {this.reconnects} attempts: {reason}");
                this.ShowConnectionProblem(reason);

                return;
            }

            this.reconnects++;
            this.Log($"reconnect {this.reconnects}/{MaxAutoReconnects}: {reason}");

            // Cable and dongle both plugged in: when this one doesn't work, the other may be the one that reaches the controller.
            if (!this.healthy)
                this.nextPcPath = this.seenPcPaths.FirstOrDefault(p => !string.Equals(p, this.pcPath, StringComparison.OrdinalIgnoreCase));

            if (this.device != null)
                this.OnControllerRemoved(this.device.Id);

            this.presence = null;
        }

        private void Reconnect_Click(object sender, RoutedEventArgs e)
        {
            this.reconnects = 0;
            this.Reconnect("manual reconnect");
        }

        /// <summary>
        /// Notices a slot switched with the controller's own shortcut, and refreshes the battery once a minute. Runs with the
        /// presence check while nothing else uses the controller.
        /// </summary>
        private async Task FollowController()
        {
            if (this.device is not { } session || !this.healthy || this.busy || this.following || (this.NeedsFocus && !AppInForeground))
                return;

            this.following = true;

            try
            {
                var active = await session.ReadActiveSlotAsync();

                if (this.device != session || this.busy)
                    return;

                if (active is int slot && this.lastInfo is { } info && info.ActiveSlot != slot)
                {
                    this.Log($"slot {slot} is active now (switched on the controller)");
                    this.OnActiveSlotSwitched(slot);
                }

                if (DateTime.Now - this.lastInfoRefresh > InfoRefreshInterval)
                {
                    this.lastInfoRefresh = DateTime.Now;
                    this.ScheduleRefresh(null);
                }
            }
            catch (ObjectDisposedException)
            {
                // Reconnected meanwhile.
            }
            finally
            {
                this.following = false;
            }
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
            if (this.pendingConnect)
            {
                await this.ConnectAsync();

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
            else if (this.busy && this.statusState == ConnectionState.Waiting)
                this.SetStatus(ConnectionState.Checking, "S.Checking", "S.CheckingDetail");

            if (this.refreshWaitingForFocus)
            {
                this.refreshWaitingForFocus = false;
                this.refreshTimer?.Start();
            }
        }

        private void OnAppDeactivated()
        {
            this.lastDeactivated = DateTime.Now;

            if (!this.NeedsFocus)
                return;

            // A running read or write waits too and goes on when the user comes back.
            if (this.busy)
                this.ShowNeedFocus();
            else if (this.healthy)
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
                this.Reconnect(reason);

                return;
            }

            this.ShowHealthy();
            this.RaiseCaps();
            await this.LoadGlobalPolling();

            if (await this.ReadAllSlots(snapshotLabel: "on-connect"))
            {
                this.reconnects = 0;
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
            this.lastInfoRefresh = DateTime.Now;
            this.RenderDeviceInfo();
            this.Log($"connection: {info.Connection}, serial '{info.Serial}'");

            if (ControllerName.IsSane(info.Name))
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

            var battery = BatteryText.Format(info.Battery, info.Charging, info.Path == ConnectionPath.Cable);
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
            if (this.firmwareChecked || this.lastInfo is not { } info || info.Id.Length == 0)
                return;

            this.firmwareChecked = true;

            if (info.Firmware == FirmwareVersion.Zero)
                return;

            var known = this.settings.Current.KnownFirmware;

            // Up to 0.9.1 the record was kept under the scrambled id Razer's library reported: carry it over.
            if (known.Count == 1 && !known.ContainsKey(info.Id))
            {
                var (oldId, previous) = known.First();
                known.Remove(oldId);
                known[info.Id] = previous;
            }

            known.TryGetValue(info.Id, out var old);
            var record = new FirmwareRecord
            {
                Name = KnownOr(ControllerName.IsSane(info.Name), info.Name, old?.Name),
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

            var line = $"firmware: controller {record.Controller}, radio {record.Radio}, dongle {info.DongleFirmware ?? "not readable"}";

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
            this.Reconnect(reason);
        }

        private async void RecheckSoon()
        {
            await Task.Delay(1000);

            if (this.device != null && !this.busy)
                await this.RunHealthCheck(initial: false);
        }

        private void ShowConnectionProblem(string reason)
        {
            this.SetStatus(ConnectionState.Bad, () => Loc.T("S.ConnProblem"), () => Loc.F("S.ConnProblemDetail", reason));
        }

        private async void Recheck_Click(object sender, RoutedEventArgs e)
        {
            await this.RunHealthCheck(initial: false);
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