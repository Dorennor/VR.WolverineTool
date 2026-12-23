using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models.Storage;

namespace VR.WolverineTool
{
    /// <summary>Session that survives the restart on reconnect.</summary>
    public partial class MainWindow
    {
        /// <summary>An older session file belongs to a crash or a manual start, not to our own restart.</summary>
        private static readonly TimeSpan SessionMaxAge = TimeSpan.FromMinutes(5);

        private SessionState? session;
        private bool restarting;

        /// <summary>
        /// Called right before the app restarts itself (another data folder, a restored backup, an update): remember where the user was —
        /// window placement, selected profile, editor scroll, log panel and any UNSAVED edits (as a draft).
        /// </summary>
        private void SaveSession()
        {
            try
            {
                var bounds = this.RestoreBounds;

                if (this.WindowState == WindowState.Normal)
                    bounds = new Rect(this.Left, this.Top, this.Width, this.Height);

                var draft = this.editing;

                if (!this.dirty)
                    draft = null;

                var state = new SessionState(
                    DateTime.Now,
                    bounds.Left,
                    bounds.Top,
                    bounds.Width,
                    bounds.Height,
                    this.WindowState == WindowState.Maximized,
                    this.original?.Id,
                    this.EditorScroll.VerticalOffset,
                    this.LogExpander.IsExpanded,
                    draft);

                SafeFile.WriteAllText(this.paths.SessionFile, JsonSerializer.Serialize(state, JsonDefaults.Options));

                // No "save changes?" prompt on the way out: the draft is kept.
                this.restarting = true;
                this.Log($"session saved for restart (draft: {draft != null})");
            }
            catch (Exception ex)
            {
                this.Log("session save failed: " + ex.Message);
            }
        }

        /// <summary>One-shot: the file is deleted as soon as it is read.</summary>
        private SessionState? LoadSession()
        {
            var file = this.paths.SessionFile;

            try
            {
                if (!File.Exists(file))
                    return null;

                var state = JsonSerializer.Deserialize<SessionState>(File.ReadAllText(file), JsonDefaults.Options);
                File.Delete(file);

                if (state != null && DateTime.Now - state.SavedAt < SessionMaxAge)
                    return state;
            }
            catch (Exception)
            {
                // A broken session only means the window opens in its default place.
            }

            return null;
        }

        private void ApplySessionBounds()
        {
            if (this.session is not { } state)
                return;

            if (state.Width > 200 && state.Height > 200)
            {
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.Left = state.Left;
                this.Top = state.Top;
                this.Width = state.Width;
                this.Height = state.Height;
            }

            if (state.Maximized)
                this.WindowState = WindowState.Maximized;

            if (state.LogOpen)
                this.LogExpander.IsExpanded = true;
        }

        /// <summary>After the library is loaded: reopen the profile, its unsaved draft and the scroll position.</summary>
        private void ApplySessionEditor()
        {
            if (this.session is not { } state)
                return;

            this.session = null;

            if (this.FindProfile(state.Selected) is not { } profile)
                return;

            this.LibraryList.SelectedItem = profile;
            this.LibraryList.ScrollIntoView(profile);

            if (state.Draft is { } draft)
            {
                draft.Id = profile.Id;
                this.ShowInEditor(profile, draft);
                this.Log($"unsaved edits of '{profile.Name}' restored after restart");
            }

            this.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => this.EditorScroll.ScrollToVerticalOffset(state.Scroll));
        }
    }
}