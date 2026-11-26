using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WolverineTool.Localization;

namespace WolverineTool.Dialogs;

public enum DialogKind { Info, Warning, Question, Error, Success }
public enum DialogButtons { Ok, OkCancel, YesNoCancel }
public enum DialogAnswer { Ok, Cancel, Yes, No }

/// <summary>App-styled replacement for MessageBox (follows the app theme and language).</summary>
public partial class MessageDialog : Window
{
    private DialogAnswer _answer = DialogAnswer.Cancel;

    private MessageDialog() => InitializeComponent();

    /// <param name="primaryText">Custom text for the main button (e.g. "Write"), instead of OK/Yes.</param>
    /// <param name="secondaryText">Custom text for the "No" button of YesNoCancel.</param>
    public static DialogAnswer Show(Window? owner, string message, DialogButtons buttons = DialogButtons.Ok,
                                    DialogKind kind = DialogKind.Info, string? heading = null, string? primaryText = null,
                                    string? secondaryText = null)
    {
        var d = new MessageDialog();
        if (owner is { IsLoaded: true }) d.Owner = owner;
        else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        d.MessageText.Text = message;
        if (!string.IsNullOrEmpty(heading)) { d.HeadingText.Text = heading; d.HeadingText.Visibility = Visibility.Visible; }

        (d.IconGlyph.Text, var color) = kind switch
        {
            DialogKind.Warning => ("", Color.FromRgb(0xF0, 0xB4, 0x3C)),
            DialogKind.Error => ("", Color.FromRgb(0xF0, 0x5A, 0x5A)),
            DialogKind.Question => ("", Color.FromRgb(0x6C, 0xB6, 0xFF)),
            DialogKind.Success => ("", Color.FromRgb(0x5E, 0xD0, 0x6A)),
            _ => ("", Color.FromRgb(0x6C, 0xB6, 0xFF)),
        };
        d.IconGlyph.Foreground = new SolidColorBrush(color);

        switch (buttons)
        {
            case DialogButtons.Ok:
                d.AddButton(primaryText ?? Loc.T("Dlg.OK"), DialogAnswer.Ok, primary: true, cancel: true);
                break;
            case DialogButtons.OkCancel:
                d.AddButton(primaryText ?? Loc.T("Dlg.OK"), DialogAnswer.Ok, primary: true);
                d.AddButton(Loc.T("Dlg.Cancel"), DialogAnswer.Cancel, cancel: true);
                break;
            case DialogButtons.YesNoCancel:
                d.AddButton(primaryText ?? Loc.T("Dlg.Yes"), DialogAnswer.Yes, primary: true);
                d.AddButton(secondaryText ?? Loc.T("Dlg.No"), DialogAnswer.No);
                d.AddButton(Loc.T("Dlg.Cancel"), DialogAnswer.Cancel, cancel: true);
                break;
        }

        d.ShowDialog();
        return d._answer;
    }

    private void AddButton(string text, DialogAnswer answer, bool primary = false, bool cancel = false)
    {
        var b = new Button
        {
            Content = text,
            MinWidth = 96,
            Padding = new Thickness(16, 6, 16, 6),
            Margin = new Thickness(8, 0, 0, 0),
            IsDefault = primary,
            IsCancel = cancel,
        };
        if (primary && TryFindResource("AccentButtonStyle") is Style accent) b.Style = accent;
        b.Click += (_, _) => { _answer = answer; DialogResult = answer != DialogAnswer.Cancel; };
        ButtonsPanel.Children.Add(b);
        if (primary) Loaded += (_, _) => Keyboard.Focus(b);
    }
}
