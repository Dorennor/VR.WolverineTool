using System.Windows;
using System.Windows.Controls;

using WolverineTool.Helpers;
using WolverineTool.Interfaces;
using WolverineTool.Localization;
using WolverineTool.Models.Device;
using WolverineTool.Models.Enums;
using WolverineTool.ViewModels;

namespace WolverineTool
{
    /// <summary>
    /// The controller-wide polling rate (PC mode; Xbox mode when Razer's library reports it). Profiles also carry their own
    /// (PC mode). 1000 Hz is the cable-only mode: on the dongle (or an unknown connection) only 250 Hz is offered.
    /// </summary>
    public partial class MainWindow
    {
        private bool loadingPolling;

        /// <summary>The connected controller reported a polling rate this app understands.</summary>
        private bool pollingAvailable;

        /// <summary>The rate last read from the controller (may be 1000 Hz while on the dongle: kept for the cable).</summary>
        private int? globalPolling;

        /// <summary>Only a confirmed cable connection gets the 1000 Hz option.</summary>
        private bool OnCable => this.lastInfo is { DockFwRaw: DeviceInfo.NoDongle };

        private async Task LoadGlobalPolling()
        {
            if (this.device is not IPollingDevice polling)
                return;

            var hz = await polling.ReadGlobalPollingAsync();
            this.Log($"global polling: {hz?.ToString() ?? "?"} Hz");
            this.pollingAvailable = hz != null;
            this.globalPolling = hz;
            this.UpdateGlobalPollingCaps();
        }

        private async void GlobalPolling_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (this.loadingPolling || this.device is not IPollingDevice polling || this.GlobalPollingCombo.SelectedValue is not int hz)
                return;

            if (hz == this.globalPolling)
                return;

            this.SetBusy(true);

            try
            {
                var ok = await polling.WriteGlobalPollingAsync(hz);

                if (ok)
                {
                    this.Log($"global polling set to {hz} Hz: verified");
                    this.globalPolling = hz;

                    // Slots whose profile follows the global rate (or has no profile assigned) follow it on the controller too.
                    var following = this.Slots
                        .Where(s => this.FindProfile(s.AssignedId) is not { } profile || profile.PollingHz == PollingRates.Global)
                        .Select(s => s.Slot)
                        .ToList();
                    await polling.SyncProfilePollingAsync(following);
                    this.Log($"global polling: slots following it: {string.Join(", ", following)}");
                }
                else
                {
                    this.Log($"global polling set to {hz} Hz: FAILED");
                    this.Tell(Loc.F("E.PollingFailed", hz), DialogKind.Warning);
                    await this.LoadGlobalPolling();
                }
            }
            finally
            {
                this.SetBusy(false);
            }
        }

        /// <summary>Visibility, the offered rates (by connection) and the note. Called whenever device or connection changes.</summary>
        private void UpdateGlobalPollingCaps()
        {
            if (this.device is not IPollingDevice || !this.pollingAvailable)
            {
                this.GlobalPollingPanel.Visibility = Visibility.Collapsed;

                return;
            }

            this.GlobalPollingPanel.Visibility = Visibility.Visible;
            this.GlobalPollingCombo.IsEnabled = this.CanWrite;
            var onCable = this.OnCable;
            IntOption[] offered;

            if (onCable)
                offered = EditorOptions.GlobalPollingRates;
            else
                offered = EditorOptions.WirelessPollingRates;

            this.loadingPolling = true;

            try
            {
                if (!ReferenceEquals(this.GlobalPollingCombo.ItemsSource, offered))
                    this.GlobalPollingCombo.ItemsSource = offered;

                // 1000 Hz stored but not usable here: shown as the greyed-out "1000 Hz (cable only)".
                this.GlobalPollingCombo.SelectedValue = this.globalPolling;
            }
            finally
            {
                this.loadingPolling = false;
            }
        }
    }
}