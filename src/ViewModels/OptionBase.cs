using System.ComponentModel;
using System.Windows.Media;

using VR.WolverineTool.Localization;

namespace VR.WolverineTool.ViewModels
{
    /// <summary>
    /// A choice in a ComboBox. The label is a function so it follows runtime language changes
    /// (the item objects stay the same, so selections bound by Key are never disturbed).
    /// </summary>
    public class OptionBase<TKey> : INotifyPropertyChanged
    {
        private readonly Func<string> label;

        public OptionBase(TKey key, Func<string> label)
        {
            this.Key = key;
            this.label = label;

            // The options live as long as the app, so the subscription is never removed.
            Loc.Changed += this.OnLanguageChanged;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public TKey Key { get; }

        public string Label => this.label();

        /// <summary>Optional 16×16 vector icon before the label: outline (stroked) part.</summary>
        public Geometry? IconStroke { get; init; }

        /// <summary>Filled part of the icon.</summary>
        public Geometry? IconFill { get; init; }

        /// <summary>Colored part of the icon (face buttons A/B/X/Y).</summary>
        public Geometry? IconColorFill { get; init; }

        public Brush? IconBrush { get; init; }

        /// <summary>Small letter inside the icon.</summary>
        public string? IconText { get; init; }

        /// <summary>Dark letter for the colored face buttons.</summary>
        public string? IconTextDark { get; init; }

        /// <summary>Shown but not selectable (e.g. 1000 Hz on the dongle).</summary>
        public bool IsEnabled { get; init; } = true;

        /// <summary>Optional explanation shown as a tooltip.</summary>
        public Func<string>? TipText { get; init; }

        public string? Tip => this.TipText?.Invoke();

        private void OnLanguageChanged()
        {
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.Label)));
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.Tip)));
        }
    }
}