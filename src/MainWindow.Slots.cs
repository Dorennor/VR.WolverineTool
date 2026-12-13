using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

using WolverineTool.Interfaces;
using WolverineTool.Localization;
using WolverineTool.Models;
using WolverineTool.Models.Enums;
using WolverineTool.Models.Storage;
using WolverineTool.Services;
using WolverineTool.ViewModels;

namespace WolverineTool
{
    /// <summary>Slots: reading, writing (with snapshot and journal), assignments and the warning banner.</summary>
    public partial class MainWindow
    {
        /// <summary>Differences shown in a slot's detail line before "… (+N)".</summary>
        private const int ShownDifferences = 4;

        private bool writing;
        private bool journalChecked;
        private bool suppressSlotSave;

        private static SlotViewModel? SlotOf(object sender)
        {
            return (sender as FrameworkElement)?.Tag as SlotViewModel;
        }

        private Profile? FindProfile(string? id)
        {
            if (id == null)
                return null;

            return this.Library.FirstOrDefault(p => p.Id == id);
        }

        private IEnumerable<SnapshotSlot> CurrentSnapshot()
        {
            return this.Slots.Select(s => new SnapshotSlot(s.Slot, s.DeviceName, s.DeviceSettings));
        }

        private async Task<bool> ReadAllSlots(string? snapshotLabel)
        {
            if (this.device == null)
                return false;

            this.SetBusy(true);
            var failed = new List<int>();

            foreach (var slot in this.Slots)
            {
                if (!await this.ReadSlot(slot))
                    failed.Add(slot.Slot);
            }

            this.SetBusy(false);

            if (failed.Count > 0)
            {
                this.MarkSessionBad(Loc.F("S.SlotsStoppedReading", string.Join(", ", failed)));

                return false;
            }

            if (snapshotLabel != null)
            {
                var file = this.store.SaveSnapshot(snapshotLabel, this.CurrentSnapshot());
                this.Log($"snapshot saved: {Path.GetFileName(file)}");
            }

            return true;
        }

        private async Task<bool> ReadSlot(SlotViewModel slot)
        {
            if (this.device == null)
                return false;

            slot.State = SlotState.Reading;
            var read = await this.device.ReadSlotAsync(slot.Slot);

            if (read.Settings == null)
            {
                slot.State = SlotState.ReadFailed;
                slot.Detail = Loc.T("Slot.GarbageDetail");
                this.Log($"slot {slot.Slot}: read failed: {string.Join("; ", read.Problems)}");

                return false;
            }

            slot.DeviceName = read.Name;
            slot.DeviceSettings = read.Settings;
            slot.State = SlotState.Unknown;
            this.UpdateSlotState(slot);

            return true;
        }

        private void UpdateSlotState(SlotViewModel slot)
        {
            if (slot.State is SlotState.Reading or SlotState.Writing)
                return;

            if (slot.DeviceSettings == null)
            {
                if (slot.State != SlotState.ReadFailed)
                    slot.State = SlotState.Unknown;

                return;
            }

            var assigned = this.FindProfile(slot.AssignedId);

            if (assigned == null)
            {
                slot.State = SlotState.NotAssigned;
                slot.Detail = string.Empty;

                return;
            }

            var differences = assigned.DiffOnDevice(slot.DeviceSettings);

            if (!string.Equals(assigned.Name, slot.DeviceName, StringComparison.Ordinal))
                differences.Insert(0, Loc.F("Slot.NameDiff", slot.DeviceName));

            if (differences.Count > 0)
            {
                slot.State = SlotState.Different;
                slot.Detail = DescribeDifferences(differences);

                return;
            }

            slot.State = SlotState.Synced;

            if (slot.DeviceSettings.Lighting.Effect == Lighting.Unknown)
                slot.Detail = Loc.T("Slot.ColorActiveOnly");
            else
                slot.Detail = string.Empty;
        }

        private static string DescribeDifferences(List<string> differences)
        {
            var text = string.Join("; ", differences.Take(ShownDifferences));

            if (differences.Count > ShownDifferences)
                text += $" … (+{differences.Count - ShownDifferences})";

            return text;
        }

        private void UpdateAllSlotStates()
        {
            foreach (var slot in this.Slots)
                this.UpdateSlotState(slot);
        }

        private IEnumerable<SlotViewModel> ProblemSlots()
        {
            return this.Slots.Where(s => s.State is SlotState.Different or SlotState.ReadFailed);
        }

        /// <summary>Visible banner above the slot list, so a problem in a scrolled-away slot is never missed.</summary>
        private void RefreshSlotsWarning()
        {
            var problems = this.ProblemSlots().ToList();

            if (problems.Count == 0)
            {
                this.SlotsWarning.Visibility = Visibility.Collapsed;

                return;
            }

            this.SlotsWarning.Visibility = Visibility.Visible;
            this.SlotsWarningText.Text = Loc.F("Slots.Warn", string.Join(", ", problems.Select(DescribeProblem)));
        }

        private static string DescribeProblem(SlotViewModel slot)
        {
            var key = "Slots.WarnDiff";

            if (slot.State == SlotState.ReadFailed)
                key = "Slots.WarnFailed";

            return $"{slot.Slot} ({Loc.T(key)})";
        }

        private void ShowProblemSlot_Click(object sender, RoutedEventArgs e)
        {
            if (this.ProblemSlots().FirstOrDefault() is { } slot)
                (this.SlotsList.ItemContainerGenerator.ContainerFromItem(slot) as FrameworkElement)?.BringIntoView();
        }

        private void SaveSlotAssignments()
        {
            this.store.SaveSlots(this.Slots.ToDictionary(s => s.Slot, s => s.AssignedId));
            this.RefreshAssignedSlots();
        }

        /// <summary>Tell every library profile which slot (if any) it belongs to — drives the "slot N" badges.</summary>
        private void RefreshAssignedSlots()
        {
            foreach (var profile in this.Library)
                profile.AssignedSlot = this.Slots.FirstOrDefault(s => s.AssignedId == profile.Id)?.Slot;
        }

        private void SlotAssignment_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!this.IsLoaded || this.suppressSlotSave)
                return;

            // One profile = one slot (like Razer's app): picking a profile that another slot already
            // uses is reverted. Use «Duplicate» in the library to get a copy for a second slot.
            if (sender is ComboBox { DataContext: SlotViewModel slot } && slot.AssignedId is { } id && this.Slots.FirstOrDefault(s => s != slot && s.AssignedId == id) is { } other)
            {
                string? previous = null;

                if (e.RemovedItems.Count > 0 && e.RemovedItems[0] is Profile removed)
                    previous = removed.Id;

                var name = this.FindProfile(id)?.Name ?? string.Empty;

                this.Dispatcher.BeginInvoke(() =>
                {
                    this.suppressSlotSave = true;
                    slot.AssignedId = previous;
                    this.suppressSlotSave = false;
                    this.Tell(Loc.F("M.ProfileInOtherSlot", name, other.Slot));
                });

                return;
            }

            this.SaveSlotAssignments();
            this.UpdateAllSlotStates();
        }

        private async void ReadSlot_Click(object sender, RoutedEventArgs e)
        {
            if (SlotOf(sender) is not { } slot || this.device == null)
                return;

            this.SetBusy(true);
            var ok = await this.ReadSlot(slot);
            this.SetBusy(false);

            if (!ok)
                this.MarkSessionBad(Loc.F("S.SlotStoppedReading", slot.Slot));
        }

        /// <summary>Open the profile assigned to this slot in the editor.</summary>
        /// <summary>A click on a slot card (not on its buttons or lists) opens the slot's profile in the library.</summary>
        private void SlotCard_Click(object sender, MouseButtonEventArgs e)
        {
            if (SlotOf(sender) is not { } slot || IsInsideControl(e.OriginalSource as DependencyObject, sender))
                return;

            if (this.FindProfile(slot.AssignedId) is { } profile)
            {
                this.LibraryList.SelectedItem = profile;
                this.LibraryList.ScrollIntoView(profile);
            }
        }

        private static bool IsInsideControl(DependencyObject? source, object card)
        {
            for (var node = source; node != null && !ReferenceEquals(node, card); node = VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node))
            {
                if (node is ButtonBase or ComboBox or TextBoxBase)
                    return true;
            }

            return false;
        }

        private void EditSlotProfile_Click(object sender, RoutedEventArgs e)
        {
            if (SlotOf(sender) is not { } slot)
                return;

            if (this.FindProfile(slot.AssignedId) is not { } profile)
            {
                this.Tell(Loc.T("M.NoProfileForSlot"));

                return;
            }

            this.LibraryList.SelectedItem = profile;
            this.LibraryList.ScrollIntoView(profile);
        }

        private async void ReadAll_Click(object sender, RoutedEventArgs e)
        {
            await this.ReadAllSlots(snapshotLabel: "manual-read");
        }

        private async void WriteSlot_Click(object sender, RoutedEventArgs e)
        {
            if (SlotOf(sender) is not { } slot)
                return;

            if (this.FindProfile(slot.AssignedId) is not { } profile)
            {
                this.Tell(Loc.T("M.PickProfileFirst"));

                return;
            }

            if (this.dirty && this.original?.Id == profile.Id && this.Ask(Loc.T("M.UnsavedWriteFile"), kind: DialogKind.Warning) != DialogAnswer.Ok)
                return;

            if (this.Ask(Loc.F("M.ConfirmWrite", profile.Name, slot.Slot), primary: Loc.T("M.WriteBtn")) != DialogAnswer.Ok)
                return;

            await this.WriteSlots([(slot, profile)]);
        }

        private async void WriteAll_Click(object sender, RoutedEventArgs e)
        {
            var jobs = new List<(SlotViewModel Slot, Profile Profile)>();

            foreach (var slot in this.Slots)
            {
                if (this.FindProfile(slot.AssignedId) is { } profile)
                    jobs.Add((slot, profile));
            }

            if (jobs.Count == 0)
            {
                this.Tell(Loc.T("M.NoAssignments"));

                return;
            }

            var list = string.Join("\n", jobs.Select(j => Loc.F("M.WriteAllLine", j.Slot.Slot, j.Profile.Name)));

            if (this.Ask(Loc.F("M.ConfirmWriteAll", list), primary: Loc.T("M.WriteBtn")) == DialogAnswer.Ok)
                await this.WriteSlots(jobs);
        }

        private async Task WriteSlots(List<(SlotViewModel Slot, Profile Profile)> jobs)
        {
            if (this.device == null || !this.healthy)
                return;

            this.SetBusy(true);

            // Safety net: snapshot of what is on the controller right now.
            string? snapshot = null;

            if (this.Slots.All(x => x.DeviceSettings != null))
            {
                snapshot = this.store.SaveSnapshot("before-write", this.CurrentSnapshot());
                this.Log($"snapshot saved: {Path.GetFileName(snapshot)}");
            }

            // Journal: if we die mid-write, the next start knows which slots may be half-written.
            this.store.BeginWriteJournal(jobs.Select(j => new WriteJournalEntry(j.Slot.Slot, j.Profile.Id, j.Profile.Name)), snapshot);
            this.writing = true;

            try
            {
                await this.WriteSlotsCore(this.device, jobs);
            }
            finally
            {
                this.writing = false;
                this.store.EndWriteJournal();
                this.SetBusy(false);
            }
        }

        private async Task WriteSlotsCore(IControllerSession target, List<(SlotViewModel Slot, Profile Profile)> jobs)
        {
            var failures = new List<string>();
            var colors = this.customColors.Select(Catalog.HexToBgr).ToList();

            foreach (var (slot, profile) in jobs)
            {
                slot.State = SlotState.Writing;
                slot.Detail = string.Empty;
                var progress = new Progress<string>(message => slot.Detail = message);
                var differences = await target.WriteSlotAsync(slot.Slot, profile, colors, progress);
                slot.State = SlotState.Unknown;

                if (differences.Count == 0)
                {
                    slot.DeviceName = Profile.Sanitize(profile.Name);
                    slot.DeviceSettings = profile.Clone();
                    this.UpdateSlotState(slot);

                    if (slot.State == SlotState.Synced)
                        slot.Detail = Loc.F("Slot.WrittenAt", DateTime.Now.ToString("HH:mm:ss"));
                }
                else
                {
                    failures.Add(Loc.F("M.WriteFailedLine", slot.Slot, string.Join("; ", differences)));
                    await this.ReadSlot(slot);
                }
            }

            this.SetBusy(false);

            if (failures.Count > 0)
            {
                this.Log("write failures: " + string.Join(" | ", failures));
                this.Tell(Loc.F("M.WriteFailed", string.Join("\n", failures)), DialogKind.Warning);
            }
        }

        /// <summary>
        /// The previous run died while writing (crash, Alt+F4 kill, BSOD, power loss): offer to write
        /// the affected slots again from the files. Asked once per run, after a healthy connect.
        /// </summary>
        private async Task CheckInterruptedWrite()
        {
            // A read-only connection can't finish the write; check again on the next connection that can.
            if (this.journalChecked || this.device is not { CanWrite: true })
                return;

            this.journalChecked = true;

            if (this.store.ReadWriteJournal() is not { } journal)
                return;

            var jobs = new List<(SlotViewModel Slot, Profile Profile)>();

            foreach (var entry in journal.Slots)
            {
                if (this.Slots.FirstOrDefault(s => s.Slot == entry.Slot) is { } slot && this.FindProfile(entry.ProfileId) is { } profile)
                    jobs.Add((slot, profile));
            }

            this.Log($"interrupted write found (started {journal.StartedAt:yyyy-MM-dd HH:mm:ss}): {string.Join(", ", journal.Slots.Select(x => $"slot {x.Slot} '{x.ProfileName}'"))}");

            if (jobs.Count == 0)
            {
                this.store.EndWriteJournal();

                return;
            }

            var list = string.Join("\n", jobs.Select(j => Loc.F("M.WriteAllLine", j.Slot.Slot, j.Profile.Name)));

            if (this.Ask(Loc.F("M.InterruptedWrite", journal.StartedAt.ToString("yyyy-MM-dd HH:mm"), list), kind: DialogKind.Warning, primary: Loc.T("M.RewriteBtn")) == DialogAnswer.Ok)
            {
                await this.WriteSlots(jobs);
            }
            else
            {
                this.Log("interrupted write: user declined to rewrite");
                this.store.EndWriteJournal();
            }
        }

        private async void ActivateSlot_Click(object sender, RoutedEventArgs e)
        {
            if (SlotOf(sender) is not { } slot || this.device == null)
                return;

            this.SetBusy(true);
            var ok = await this.device.SetActiveSlotAsync(slot.Slot);
            var info = await this.device.ReadInfoAsync();

            foreach (var item in this.Slots)
                item.IsActive = item.Slot == info.ActiveSlot;

            this.Log($"activate slot {slot.Slot}: result={ok}, active now {info.ActiveSlot}");

            // Now this slot's color is readable — refresh it.
            var readOk = info.ActiveSlot != slot.Slot || await this.ReadSlot(slot);
            this.SetBusy(false);

            if (!readOk)
                this.MarkSessionBad(Loc.F("S.SlotStoppedReading", slot.Slot));
        }

        private void SlotToLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (SlotOf(sender) is not { } slot)
                return;

            if (slot.DeviceSettings == null)
            {
                this.Tell(Loc.T("M.SlotNotRead"));

                return;
            }

            if (!this.ConfirmDiscardEdits())
                return;

            var profile = slot.DeviceSettings.Clone();
            profile.Id = Profile.NewId();
            var name = Profile.Sanitize(slot.DeviceName);

            if (name.Length == 0)
                name = $"Slot {slot.Slot}";

            profile.Name = this.UniqueName(name);
            profile.Source = Loc.F("M.ReadFromSlot", slot.Slot, DateTime.Now.ToString("yyyy-MM-dd HH:mm"));

            // The color is only readable for the active slot: take it from the assigned profile, else the default.
            if (profile.Lighting.Effect == Lighting.Unknown)
                CopyLightingFromAssigned(profile, this.FindProfile(slot.AssignedId));

            this.store.Save(profile);
            this.AddToLibraryTop(profile);
            slot.AssignedId = profile.Id;
            this.SaveSlotAssignments();
            this.UpdateAllSlotStates();
            this.Log($"slot {slot.Slot} saved to library as '{profile.Name}'");
        }

        private static void CopyLightingFromAssigned(Profile profile, Profile? assigned)
        {
            if (assigned == null)
            {
                profile.Lighting.Effect = "static";
                profile.Lighting.StaticMode = 0;
                profile.Lighting.StaticIndex = 0;
                profile.Lighting.Speed = 0;

                return;
            }

            profile.Lighting.Effect = assigned.Lighting.Effect;
            profile.Lighting.StaticMode = assigned.Lighting.StaticMode;
            profile.Lighting.StaticIndex = assigned.Lighting.StaticIndex;
            profile.Lighting.Speed = assigned.Lighting.Speed;
        }

        private async void TestVibration_Click(object sender, RoutedEventArgs e)
        {
            if (this.editing == null)
                return;

            var percent = Catalog.VibrationPercent[Math.Clamp(this.editing.VibrationLevel, 0, 6)];

            if (percent == 0)
            {
                this.Tell(Loc.T("Ed.VibrationOff"));

                return;
            }

            // Xbox mode only for now.
            if (this.device is not WolverineDevice xbox || !this.healthy || this.busy)
                return;

            this.VibrationTestButton.IsEnabled = false;

            try
            {
                await xbox.VibrateAsync(percent, 500);
            }
            finally
            {
                this.VibrationTestButton.IsEnabled = true;
            }
        }
    }
}