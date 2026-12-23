using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Views
{
    /// <summary>App-styled replacement for MessageBox (follows the app theme and language).</summary>
    public partial class MessageDialog : Window
    {
        private static readonly SolidColorBrush WarningBrush = FrozenMedia.Brush(0xF0, 0xB4, 0x3C);
        private static readonly SolidColorBrush ErrorBrush = FrozenMedia.Brush(0xF0, 0x5A, 0x5A);
        private static readonly SolidColorBrush InfoBrush = FrozenMedia.Brush(0x6C, 0xB6, 0xFF);
        private static readonly SolidColorBrush SuccessBrush = FrozenMedia.Brush(0x5E, 0xD0, 0x6A);

        private DialogAnswer answer = DialogAnswer.Cancel;

        private MessageDialog()
        {
            this.InitializeComponent();
        }

        /// <param name="primaryText">Custom text for the main button (e.g. "Write"), instead of OK/Yes.</param>
        /// <param name="secondaryText">Custom text for the "No" button of YesNoCancel.</param>
        public static DialogAnswer Show(Window? owner, string message, DialogButtons buttons = DialogButtons.Ok, DialogKind kind = DialogKind.Info, string? heading = null, string? primaryText = null, string? secondaryText = null)
        {
            var dialog = new MessageDialog();

            if (owner is { IsLoaded: true })
                dialog.Owner = owner;
            else
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            dialog.MessageText.Text = message;

            if (!string.IsNullOrEmpty(heading))
            {
                dialog.HeadingText.Text = heading;
                dialog.HeadingText.Visibility = Visibility.Visible;
            }

            dialog.SetIcon(kind);
            dialog.AddButtons(buttons, primaryText, secondaryText);
            dialog.ShowDialog();

            return dialog.answer;
        }

        /// <summary>Segoe Fluent Icons glyphs.</summary>
        private void SetIcon(DialogKind kind)
        {
            switch (kind)
            {
                case DialogKind.Warning:
                    this.IconGlyph.Text = "";
                    this.IconGlyph.Foreground = WarningBrush;
                    break;

                case DialogKind.Error:
                    this.IconGlyph.Text = "";
                    this.IconGlyph.Foreground = ErrorBrush;
                    break;

                case DialogKind.Question:
                    this.IconGlyph.Text = "";
                    this.IconGlyph.Foreground = InfoBrush;
                    break;

                case DialogKind.Success:
                    this.IconGlyph.Text = "";
                    this.IconGlyph.Foreground = SuccessBrush;
                    break;

                default:
                    this.IconGlyph.Text = "";
                    this.IconGlyph.Foreground = InfoBrush;
                    break;
            }
        }

        private void AddButtons(DialogButtons buttons, string? primaryText, string? secondaryText)
        {
            switch (buttons)
            {
                case DialogButtons.OkCancel:
                    this.AddButton(primaryText ?? Loc.T("Dlg.OK"), DialogAnswer.Ok, primary: true);
                    this.AddButton(Loc.T("Dlg.Cancel"), DialogAnswer.Cancel, cancel: true);
                    break;

                case DialogButtons.YesNoCancel:
                    this.AddButton(primaryText ?? Loc.T("Dlg.Yes"), DialogAnswer.Yes, primary: true);
                    this.AddButton(secondaryText ?? Loc.T("Dlg.No"), DialogAnswer.No);
                    this.AddButton(Loc.T("Dlg.Cancel"), DialogAnswer.Cancel, cancel: true);
                    break;

                default:
                    this.AddButton(primaryText ?? Loc.T("Dlg.OK"), DialogAnswer.Ok, primary: true, cancel: true);
                    break;
            }
        }

        private void AddButton(string text, DialogAnswer result, bool primary = false, bool cancel = false)
        {
            var button = new Button
            {
                Content = text,
                MinWidth = 96,
                Padding = new Thickness(16, 6, 16, 6),
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = primary,
                IsCancel = cancel,
            };

            if (primary && this.TryFindResource("AccentButtonStyle") is Style accent)
                button.Style = accent;

            button.Click += (_, _) =>
            {
                this.answer = result;
                this.DialogResult = result != DialogAnswer.Cancel;
            };

            this.ButtonsPanel.Children.Add(button);

            if (primary)
                this.Loaded += (_, _) => Keyboard.Focus(button);
        }
    }
}