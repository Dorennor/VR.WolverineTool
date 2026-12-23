using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

using Microsoft.Win32;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Models.Storage;

namespace VR.WolverineTool
{
    /// <summary>Profile library: loading, import, new / duplicate / delete, search and type-ahead in the slot pickers.</summary>
    public partial class MainWindow
    {
        /// <summary>Typing pause after which type-ahead starts a new prefix.</summary>
        private static readonly TimeSpan TypeAheadReset = TimeSpan.FromSeconds(1);

        private string librarySearch = string.Empty;
        private string typeAhead = string.Empty;
        private DateTime typeAheadAt;

        /// <summary>The profile open in the editor stays visible whatever the search.</summary>
        private bool LibraryFilter(object item)
        {
            return item is Profile profile && (profile == this.original || ProfileSearch.Matches(profile.Name, this.librarySearch));
        }

        /// <summary>
        /// Replacing/moving/clearing items in Library makes the slot ComboBoxes push null
        /// into AssignedId. Run such changes through here so assignments survive.
        /// </summary>
        private void PreserveAssignments(Action change)
        {
            var saved = this.Slots.ToDictionary(s => s.Slot, s => s.AssignedId);
            this.suppressSlotSave = true;

            try
            {
                change();
            }
            finally
            {
                foreach (var slot in this.Slots)
                    slot.AssignedId = this.ExistingId(saved[slot.Slot]);

                this.suppressSlotSave = false;
                this.RefreshAssignedSlots();
            }
        }

        /// <summary>The id when such a profile is in the library, otherwise null.</summary>
        private string? ExistingId(string? id)
        {
            if (id != null && this.Library.Any(p => p.Id == id))
                return id;

            return null;
        }

        private void LoadLibrary()
        {
            // Nothing is saved until every slot is filled in: a save in between would store the rest as empty.
            this.suppressSlotSave = true;

            try
            {
                this.Library.Clear();

                foreach (var profile in this.store.LoadAll())
                    this.Library.Add(profile);

                var assignments = this.store.LoadSlots();

                foreach (var slot in this.Slots)
                    slot.AssignedId = this.ExistingId(assignments[slot.Slot]);
            }
            finally
            {
                this.suppressSlotSave = false;
            }

            this.RefreshAssignedSlots();
            this.Log($"library: {this.Library.Count} profile(s) in {this.store.LibraryDir}");
        }

        private void SortLibrary()
        {
            var sorted = this.Library.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            this.suppressSelection = true;
            var selected = this.LibraryList.SelectedItem;

            this.PreserveAssignments(() =>
            {
                for (var i = 0; i < sorted.Count; i++)
                {
                    var index = this.Library.IndexOf(sorted[i]);

                    if (index != i)
                        this.Library.Move(index, i);
                }
            });

            this.LibraryList.SelectedItem = selected;
            this.suppressSelection = false;
        }

        /// <summary>New/duplicated profiles go to the top so they are easy to find; they get sorted once saved.</summary>
        private void AddToLibraryTop(Profile profile)
        {
            this.PreserveAssignments(() => this.Library.Insert(0, profile));
            this.LibraryList.SelectedItem = profile;
            this.LibraryList.ScrollIntoView(profile);
        }

        private string UniqueName(string baseName)
        {
            return ProfileName.MakeUnique(baseName, this.Library.Select(p => p.Name));
        }

        private void AutoImportIfEmpty()
        {
            if (this.Library.Count > 0)
                return;

            if (this.store.FindLatestRazerBackup() is { } dir)
                this.ImportFrom(dir, silent: true);
        }

        private void ImportFrom(string dir, bool silent)
        {
            RazerImportResult result;

            try
            {
                result = this.store.ImportRazerBackup(dir, [.. this.Library]);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
            {
                this.Log($"import from {dir} failed: {ex.Message}");

                if (!silent)
                    this.Tell(Loc.F("M.ImportFailed", ex.Message), DialogKind.Warning);

                return;
            }

            this.LoadLibrary();

            // Assign slots by name if not assigned yet.
            foreach (var slot in this.Slots)
            {
                if (slot.AssignedId == null && result.SlotNames.TryGetValue(slot.Slot, out var name))
                    slot.AssignedId = this.Library.FirstOrDefault(p => p.Name == name)?.Id;
            }

            this.SaveSlotAssignments();
            this.UpdateAllSlotStates();
            this.Log($"import from {dir}: {result.Imported} imported, {result.Skipped} skipped");

            if (!silent)
                this.Tell(Loc.F("M.Imported", result.Imported, result.Skipped), DialogKind.Success);
        }

        private void ImportRazer_Click(object sender, RoutedEventArgs e)
        {
            if (!this.ConfirmDiscardEdits())
                return;

            var dialog = new OpenFolderDialog
            {
                Title = Loc.T("Lib.ImportFolderTitle"),
                InitialDirectory = this.store.FindLatestRazerBackup() ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };

            if (dialog.ShowDialog(this) == true)
                this.ImportFrom(dialog.FolderName, silent: false);
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            this.shell.OpenFolder(this.store.Root);
        }

        private void NewProfile_Click(object sender, RoutedEventArgs e)
        {
            if (!this.ConfirmDiscardEdits())
                return;

            var profile = new Profile { Name = this.UniqueName("New profile") };
            profile.HookChildren();
            this.store.Save(profile);
            this.AddToLibraryTop(profile);
        }

        private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
        {
            if (this.original == null || !this.ConfirmDiscardEdits())
                return;

            var copy = this.original.Clone();
            copy.Id = Profile.NewId();
            copy.Name = this.UniqueName(ProfileName.WithSuffix(this.original.Name, " copy"));
            this.store.Save(copy);
            this.AddToLibraryTop(copy);
        }

        private void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            if (this.original is not { } removed)
                return;

            var usedIn = this.Slots.Where(s => s.AssignedId == removed.Id).ToList();
            var message = Loc.F("M.ConfirmDelete", removed.Name);

            if (usedIn.Count > 0)
                message += Loc.F("M.DeleteAssigned", string.Join(", ", usedIn.Select(s => s.Slot)));

            message += Loc.T("M.DeleteNote");

            if (this.Ask(message, kind: DialogKind.Warning, primary: Loc.T("M.DeleteBtn")) != DialogAnswer.Ok)
                return;

            this.store.Delete(removed);

            foreach (var slot in usedIn)
                slot.AssignedId = null;

            this.SaveSlotAssignments();
            this.PreserveAssignments(() => this.Library.Remove(removed));
            this.dirty = false;
            this.ShowInEditor(null);
            this.UpdateAllSlotStates();
        }

        private void LibrarySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            this.librarySearch = this.LibrarySearchBox.Text;

            if (string.IsNullOrEmpty(this.librarySearch))
            {
                this.LibrarySearchHint.Visibility = Visibility.Visible;
                this.LibrarySearchClear.Visibility = Visibility.Collapsed;
            }
            else
            {
                this.LibrarySearchHint.Visibility = Visibility.Collapsed;
                this.LibrarySearchClear.Visibility = Visibility.Visible;
            }

            // Refreshing the view must not count as a selection change.
            this.suppressSelection = true;

            try
            {
                this.libraryView.Refresh();
            }
            finally
            {
                this.suppressSelection = false;
            }

            if (this.original != null)
                this.LibraryList.SelectedItem = this.original;

            this.UpdateLibraryCount();
        }

        private void UpdateLibraryCount()
        {
            if (string.IsNullOrWhiteSpace(this.librarySearch))
            {
                this.LibraryCountText.Text = string.Empty;
                this.LibraryNoResults.Visibility = Visibility.Collapsed;

                return;
            }

            var matches = this.Library.Count(p => ProfileSearch.Matches(p.Name, this.librarySearch));
            this.LibraryCountText.Text = Loc.F("Lib.SearchCount", matches, this.Library.Count);

            if (matches == 0)
                this.LibraryNoResults.Visibility = Visibility.Visible;
            else
                this.LibraryNoResults.Visibility = Visibility.Collapsed;
        }

        private void LibrarySearch_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && this.LibrarySearchBox.Text.Length > 0)
            {
                this.LibrarySearchBox.Clear();
                e.Handled = true;
            }
            else if (e.Key is Key.Down or Key.Enter)
            {
                // Jump into the results: first match (not the pinned open profile, unless it is the only one).
                var first = this.libraryView.Cast<Profile>().FirstOrDefault(p => ProfileSearch.Matches(p.Name, this.librarySearch));

                if (first != null)
                {
                    this.LibraryList.SelectedItem = first;
                    this.LibraryList.ScrollIntoView(first);
                    (this.LibraryList.ItemContainerGenerator.ContainerFromItem(first) as ListBoxItem)?.Focus();
                }

                e.Handled = true;
            }
        }

        /// <summary>
        /// Typing letters in a slot's profile picker opens the list and HIGHLIGHTS the first profile starting
        /// with them (the same letter again → the next one). Nothing is selected until Enter / click — a
        /// closed combo must never change a slot assignment by itself.
        /// </summary>
        private void ProfileCombo_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (sender is not ComboBox combo || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]))
                return;

            e.Handled = true;
            var cycle = this.UpdateTypeAhead(e.Text.ToLowerInvariant());
            var items = combo.Items.Cast<Profile>().ToList();
            var prefix = ProfileSearch.Normalize(this.typeAhead).Trim();

            if (items.Count == 0 || prefix.Length == 0)
                return;

            var match = FindTypeAheadMatch(items, CurrentPickerItem(combo), prefix, cycle);

            if (match == null)
                return;

            if (combo.IsDropDownOpen)
            {
                HighlightItem(combo, match);

                return;
            }

            // Containers exist once the popup is laid out.
            combo.IsDropDownOpen = true;
            this.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => HighlightItem(combo, match));
        }

        /// <summary>Adds the typed letter; returns true when the same single letter was typed again ("s", "s" → next S…).</summary>
        private bool UpdateTypeAhead(string letter)
        {
            var now = DateTime.Now;
            var cycle = false;

            if (now - this.typeAheadAt > TypeAheadReset)
                this.typeAhead = letter;
            else if (this.typeAhead.Length == 1 && this.typeAhead == letter)
                cycle = true;
            else
                this.typeAhead += letter;

            this.typeAheadAt = now;

            return cycle;
        }

        /// <summary>The highlighted item of an open picker, otherwise its selection.</summary>
        private static Profile? CurrentPickerItem(ComboBox combo)
        {
            if (combo.IsDropDownOpen && (Keyboard.FocusedElement as ComboBoxItem)?.DataContext is Profile focused)
                return focused;

            return combo.SelectedItem as Profile;
        }

        private static Profile? FindTypeAheadMatch(List<Profile> items, Profile? current, string prefix, bool cycle)
        {
            if (cycle)
            {
                var start = -1;

                if (current != null)
                    start = items.IndexOf(current);

                return items.Skip(start + 1).Concat(items.Take(start + 1)).FirstOrDefault(p => ProfileSearch.StartsWith(p.Name, prefix));
            }

            if (current != null && ProfileSearch.StartsWith(current.Name, prefix))
                return current;

            return items.FirstOrDefault(p => ProfileSearch.StartsWith(p.Name, prefix));
        }

        private static void HighlightItem(ComboBox combo, Profile profile)
        {
            if (combo.ItemContainerGenerator.ContainerFromItem(profile) is ComboBoxItem item)
            {
                item.BringIntoView();
                item.Focus();
            }
        }

        private void LibrarySearchClear_Click(object sender, RoutedEventArgs e)
        {
            this.LibrarySearchBox.Clear();
            this.LibrarySearchBox.Focus();
        }

        private void LibraryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (this.suppressSelection)
                return;

            var selected = this.LibraryList.SelectedItem as Profile;

            if (selected == this.original)
                return;

            if (this.ConfirmDiscardEdits())
            {
                this.ShowInEditor(selected);

                return;
            }

            this.suppressSelection = true;
            this.LibraryList.SelectedItem = this.original;
            this.suppressSelection = false;
        }
    }
}