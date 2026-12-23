using System.Globalization;
using System.Windows;

namespace VR.WolverineTool.Localization
{
    /// <summary>
    /// UI strings live in Localization\Strings.&lt;lang&gt;.xaml (one ResourceDictionary per language).
    /// XAML uses {DynamicResource Key}; code uses Loc.T("Key") / Loc.F("Key", args).
    /// Static on purpose: models and option lists need texts without a reference to any service.
    /// </summary>
    public static class Loc
    {
        public static readonly string[] Supported = ["en", "uk"];

        private const string DictionaryMarker = "Localization/Strings.";

        /// <summary>Raised (on the UI thread) after the language was switched at runtime.</summary>
        public static event Action? Changed;

        public static string Current { get; private set; } = "en";

        /// <summary>Resolve "system" to a supported language.</summary>
        public static string Resolve(string setting)
        {
            if (setting == "system")
            {
                if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk")
                    return "uk";

                return "en";
            }

            if (Supported.Contains(setting))
                return setting;

            return "en";
        }

        public static void Apply(string setting)
        {
            Current = Resolve(setting);
            var merged = Application.Current.Resources.MergedDictionaries;
            var old = merged.FirstOrDefault(d => d.Source?.OriginalString.Contains(DictionaryMarker, StringComparison.Ordinal) == true);
            var dictionary = new ResourceDictionary { Source = new Uri($"pack://application:,,,/{DictionaryMarker}{Current}.xaml") };

            if (old != null)
                merged[merged.IndexOf(old)] = dictionary;
            else
                merged.Add(dictionary);

            // XAML {DynamicResource} texts update by themselves; code-built texts listen to this.
            Changed?.Invoke();
        }

        /// <summary>The text for the key; the key itself when there is none (or no application, e.g. in tests).</summary>
        public static string T(string key)
        {
            return Application.Current?.TryFindResource(key) as string ?? key;
        }

        public static string F(string key, params object?[] args)
        {
            var format = T(key);

            try
            {
                return string.Format(format, args);
            }
            catch (FormatException)
            {
                return format;
            }
        }
    }
}