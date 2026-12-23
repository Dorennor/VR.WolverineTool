using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.ViewModels;

namespace VR.WolverineTool
{
    /// <summary>Profile editor: working copy, save / revert, controller picture (M1–M6) and lighting colors.</summary>
    public partial class MainWindow
    {
        private const string MainPicture = "main";

        private static readonly Dictionary<string, BitmapImage> Pictures = [];

        /// <summary>The saved library profile being edited.</summary>
        private Profile? original;

        /// <summary>Working copy shown in the editor.</summary>
        private Profile? editing;

        private bool dirty;
        private bool suppressSelection;
        private bool syncingColor;

        /// <summary>Mapping row under the mouse.</summary>
        private string? hoverButton;

        /// <summary>Combo whose drop-down is open (wins over everything).</summary>
        private string? openButton;

        /// <summary>Combo focused from the keyboard (Tab); only shown when nothing is hovered.</summary>
        private string? focusButton;

        private static BitmapImage Picture(string name)
        {
            if (!Pictures.TryGetValue(name, out var bitmap))
            {
                bitmap = new BitmapImage(new Uri($"pack://application:,,,/Assets/controller/{name}.png"));
                bitmap.Freeze();
                Pictures[name] = bitmap;
            }

            return bitmap;
        }

        private static string? ButtonOf(object? sender)
        {
            return (sender as FrameworkElement)?.Tag as string;
        }

        /// <param name="draft">Unsaved edits to show instead of the saved profile (restored after a restart).</param>
        private void ShowInEditor(Profile? profile, Profile? draft = null)
        {
            this.original = profile;
            this.editing = draft ?? profile?.Clone();

            if (this.editing != null)
            {
                this.editing.Changed = this.MarkDirty;

                // Children forward to Changed.
                this.editing.HookChildren();
            }

            this.Editor.DataContext = this.editing;
            this.RebuildColorList();
            this.UpdateLightingPanels();

            if (this.editing != null)
            {
                this.Editor.Visibility = Visibility.Visible;
                this.EditorHint.Visibility = Visibility.Collapsed;
            }
            else
            {
                this.Editor.Visibility = Visibility.Collapsed;
                this.EditorHint.Visibility = Visibility.Visible;
            }

            this.ResetDefaultsButton.IsEnabled = this.editing != null;
            this.EditorScroll.ScrollToTop();
            this.UpdateSourceText();
            this.SetDirty(draft != null);
        }

        private void UpdateSourceText()
        {
            if (this.original is not { } profile)
            {
                this.SourceText.Text = string.Empty;

                return;
            }

            var text = Loc.F("Ed.FileInfo", profile.Modified.ToString("yyyy-MM-dd HH:mm"));

            if (profile.Source != null)
                text += Loc.F("Ed.Source", profile.Source);

            this.SourceText.Text = text;
        }

        private void MarkDirty()
        {
            this.SetDirty(true);
        }

        private void SetDirty(bool value)
        {
            this.dirty = value;
            this.SaveButton.IsEnabled = value;
            this.RevertButton.IsEnabled = value;

            if (value)
                this.DirtyMark.Visibility = Visibility.Visible;
            else
                this.DirtyMark.Visibility = Visibility.Collapsed;
        }

        private bool ConfirmDiscardEdits()
        {
            if (!this.dirty)
                return true;

            var answer = this.Ask(Loc.T("M.UnsavedSave"), DialogButtons.YesNoCancel);

            if (answer == DialogAnswer.Cancel)
                return false;

            if (answer == DialogAnswer.Yes)
                return this.SaveEditing();

            this.SetDirty(false);

            return true;
        }

        private bool SaveEditing()
        {
            if (this.editing == null || this.original == null)
                return true;

            var name = Profile.Sanitize(this.editing.Name);

            if (name.Length == 0)
            {
                this.Tell(Loc.T("M.NameEmpty"), DialogKind.Warning);

                return false;
            }

            var originalId = this.original.Id;

            if (this.Library.Any(p => p.Id != originalId && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                this.Tell(Loc.T("M.NameExists"), DialogKind.Warning);

                return false;
            }

            this.editing.Name = name;
            this.store.Save(this.editing);
            var index = this.Library.IndexOf(this.original);
            var saved = this.editing;
            this.suppressSelection = true;
            this.PreserveAssignments(() => this.Library[index] = saved);
            this.LibraryList.SelectedItem = saved;
            this.suppressSelection = false;
            this.SortLibrary();
            this.Log($"profile saved: '{saved.Name}'");
            this.ShowInEditor(saved);
            this.LibraryList.ScrollIntoView(saved);
            this.UpdateAllSlotStates();

            return true;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            this.SaveEditing();
        }

        private void Revert_Click(object sender, RoutedEventArgs e)
        {
            this.ShowInEditor(this.original);
        }

        /// <summary>Reset the edited profile to Razer's defaults for the Wolverine V3 Pro (name is kept; nothing is written until saved).</summary>
        private void ResetDefaults_Click(object sender, RoutedEventArgs e)
        {
            if (this.editing == null)
                return;

            if (this.Ask(Loc.F("M.ResetDefaultsConfirm", this.editing.Name), kind: DialogKind.Warning, primary: Loc.T("Ed.ResetDefaults")) != DialogAnswer.Ok)
                return;

            this.editing.ResetToDefaults();
            this.RebuildColorList();
            this.UpdateLightingPanels();
            this.Log($"editor: '{this.editing.Name}' reset to defaults (unsaved)");
        }

        private void UpdateControllerImage()
        {
            var button = this.openButton ?? this.hoverButton ?? this.focusButton;

            if (button is { Length: 2 } && button[0] == 'M' && button[1] is >= '1' and <= '6')
            {
                this.ControllerImage.Source = Picture("m" + button[1]);
                this.ControllerImageCaption.Text = Loc.F("Ed.ImageEditing", button);
            }
            else
            {
                this.ControllerImage.Source = Picture(MainPicture);
                this.ControllerImageCaption.SetResourceReference(TextBlock.TextProperty, "Ed.ImageHint");
            }
        }

        private void MappingRow_MouseEnter(object sender, MouseEventArgs e)
        {
            this.hoverButton = ButtonOf(sender);
            this.UpdateControllerImage();
        }

        private void MappingRow_MouseLeave(object sender, MouseEventArgs e)
        {
            this.hoverButton = null;
            this.UpdateControllerImage();
        }

        private void MappingCombo_DropDownOpened(object? sender, EventArgs e)
        {
            this.openButton = ButtonOf(sender);
            this.UpdateControllerImage();
        }

        /// <summary>Clicked: wait for the key to bind (clicking again cancels).</summary>
        private void KeyCapture_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { DataContext: MappingEntry entry } button)
                return;

            entry.Capturing = !entry.Capturing;

            if (entry.Capturing)
                button.Focus();
        }

        /// <summary>
        /// Records the pressed key with the held modifiers. Modifiers alone keep waiting; keys the controller can't send
        /// are ignored. Every key is swallowed while waiting, so Space / Enter / Tab can be bound too.
        /// </summary>
        private void KeyCapture_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not Button { DataContext: MappingEntry { Capturing: true } entry })
                return;

            e.Handled = true;
            var key = e.Key;

            if (key == Key.System)
                key = e.SystemKey;

            if (HidKeys.FromKey(key) is not { } usage)
                return;

            entry.Key = new KeyStroke(HidKeys.FromModifiers(Keyboard.Modifiers), usage);
            entry.Capturing = false;
            this.Log($"editor: {entry.Button} = key {entry.Key}");
        }

        private void KeyCapture_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is Button { DataContext: MappingEntry entry })
                entry.Capturing = false;
        }

        private void MappingCombo_DropDownClosed(object? sender, EventArgs e)
        {
            // Just picked "Keyboard key": start waiting for the key right away.
            if (sender is ComboBox { DataContext: MappingEntry { Key.IsSet: false } entry, Parent: Panel row })
            {
                entry.Capturing = true;
                this.Dispatcher.BeginInvoke(() => row.Children.OfType<Button>().FirstOrDefault()?.Focus(), DispatcherPriority.Input);
            }

            // Picked with the mouse: the combo keeps keyboard focus, but that must not pin the picture —
            // from now on the picture follows the mouse again. (Keyboard users get it back on the next Tab.)
            this.openButton = null;
            this.focusButton = null;
            this.hoverButton = RowUnderMouse();
            this.UpdateControllerImage();
        }

        private void MappingCombo_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            // Clicked, not tabbed.
            if (Mouse.LeftButton == MouseButtonState.Pressed)
                return;

            this.focusButton = ButtonOf(sender);
            this.UpdateControllerImage();
        }

        private void MappingCombo_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is ComboBox { IsKeyboardFocusWithin: true } or ComboBox { IsDropDownOpen: true })
                return;

            if (this.focusButton == ButtonOf(sender))
            {
                this.focusButton = null;
                this.UpdateControllerImage();
            }
        }

        /// <summary>
        /// The mapping row under the mouse right now. MouseEnter/MouseLeave don't fire while a drop-down
        /// holds mouse capture, so after it closes the hover state has to be re-read.
        /// The only DockPanel with a string Tag in this window is a mapping row.
        /// </summary>
        private static string? RowUnderMouse()
        {
            var element = Mouse.DirectlyOver as DependencyObject;

            while (element != null)
            {
                if (element is DockPanel { Tag: string button })
                    return button;

                if (element is Visual)
                    element = VisualTreeHelper.GetParent(element);
                else
                    element = LogicalTreeHelper.GetParent(element);
            }

            return null;
        }

        private void RebuildColorList()
        {
            this.syncingColor = true;
            var items = EditorOptions.PresetColors().Concat(EditorOptions.CustomColors(this.customColors)).ToList();
            this.ColorList.ItemsSource = items;
            ColorItem? selected = null;

            if (this.editing?.Lighting is { } lighting)
                selected = items.FirstOrDefault(i => i.Mode == lighting.StaticMode && i.Index == lighting.StaticIndex);

            this.ColorList.SelectedItem = selected;
            this.RemoveCustomColorButton.IsEnabled = selected?.IsCustom == true;
            this.syncingColor = false;
        }

        private void UpdateLightingPanels()
        {
            var effect = this.editing?.Lighting.Effect;
            this.StaticPanel.Visibility = VisibleIf(effect == "static");
            this.SpectrumPanel.Visibility = VisibleIf(effect == "spectrum");
            this.BrightnessPanel.Visibility = VisibleIf(effect is "static" or "spectrum");
        }

        private static Visibility VisibleIf(bool visible)
        {
            if (visible)
                return Visibility.Visible;

            return Visibility.Collapsed;
        }

        private void Effect_Changed(object sender, SelectionChangedEventArgs e)
        {
            this.UpdateLightingPanels();
        }

        private void ColorList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = this.ColorList.SelectedItem as ColorItem;
            this.RemoveCustomColorButton.IsEnabled = item?.IsCustom == true;

            if (this.syncingColor || this.editing == null || item == null)
                return;

            this.editing.Lighting.StaticMode = item.Mode;
            this.editing.Lighting.StaticIndex = item.Index;
        }

        private void UpdateCustomColorPreview()
        {
            if (Catalog.IsHexColor(this.CustomColorBox.Text))
                this.CustomColorPreview.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Catalog.NormalizeHexColor(this.CustomColorBox.Text)));
        }

        private void AddCustomColor_Click(object sender, RoutedEventArgs e)
        {
            if (!Catalog.IsHexColor(this.CustomColorBox.Text))
            {
                this.Tell(Loc.T("M.BadHex"), DialogKind.Warning);

                return;
            }

            if (this.customColors.Count >= Catalog.MaxCustomColors)
            {
                this.Tell(Loc.F("M.MaxCustom", Catalog.MaxCustomColors), DialogKind.Warning);

                return;
            }

            var hex = Catalog.NormalizeHexColor(this.CustomColorBox.Text);
            this.customColors.Add(hex);
            this.store.SaveCustomColors(this.customColors);
            this.Log($"custom color added: {hex}");

            if (this.editing != null)
            {
                this.editing.Lighting.StaticMode = 1;
                this.editing.Lighting.StaticIndex = this.customColors.Count - 1;
            }

            this.RebuildColorList();
        }

        private void RemoveCustomColor_Click(object sender, RoutedEventArgs e)
        {
            if (this.ColorList.SelectedItem is not ColorItem { IsCustom: true } item)
                return;

            var users = this.Library.Where(p => p.Lighting.StaticMode == 1 && p.Lighting.StaticIndex == item.Index).Select(p => p.Name).ToList();
            var message = Loc.F("M.RemoveCustom", item.Hex);

            if (users.Count > 0)
                message += Loc.F("M.RemoveCustomUsers", string.Join(", ", users));

            message += Loc.T("M.RemoveCustomShift");

            if (this.Ask(message, kind: DialogKind.Warning, primary: Loc.T("M.DeleteBtn")) != DialogAnswer.Ok)
                return;

            this.customColors.RemoveAt(item.Index);
            this.store.SaveCustomColors(this.customColors);

            var wasDirty = this.dirty;

            // Keep every library profile pointing at the same actual color.
            foreach (var profile in this.Library.Where(p => p.Lighting.StaticMode == 1 && p.Lighting.StaticIndex >= item.Index).ToList())
            {
                ShiftCustomColor(profile.Lighting, item.Index);
                this.store.Save(profile);
            }

            if (this.editing != null && this.editing.Lighting.StaticMode == 1)
                ShiftCustomColor(this.editing.Lighting, item.Index);

            // The saved profile was shifted the same way: that alone is no unsaved edit.
            this.SetDirty(wasDirty);

            this.Log($"custom color removed: {item.Hex}");
            this.RebuildColorList();
            this.UpdateAllSlotStates();
        }

        /// <summary>The removed color falls back to preset 0; later custom colors move one place up.</summary>
        private static void ShiftCustomColor(Lighting lighting, int removedIndex)
        {
            if (lighting.StaticIndex == removedIndex)
            {
                lighting.StaticMode = 0;
                lighting.StaticIndex = 0;
            }
            else if (lighting.StaticIndex > removedIndex)
            {
                lighting.StaticIndex--;
            }
        }
    }
}