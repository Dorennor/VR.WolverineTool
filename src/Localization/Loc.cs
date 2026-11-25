using System.Globalization;
using System.Windows;

namespace WolverineTool.Localization;

/// <summary>
/// UI strings live in Localization\Strings.&lt;lang&gt;.xaml (one ResourceDictionary per language).
/// XAML uses {DynamicResource Key}; code uses Loc.T("Key") / Loc.F("Key", args).
/// </summary>
public static class Loc
{
    public static readonly string[] Supported = ["en", "uk"];
    public static string Current { get; private set; } = "en";

    /// <summary>Resolve "system" to a supported language.</summary>
    public static string Resolve(string setting) =>
        setting == "system"
            ? (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? "uk" : "en")
            : Supported.Contains(setting) ? setting : "en";

    /// <summary>Raised (on the UI thread) after the language was switched at runtime.</summary>
    public static event Action? Changed;

    public static void Apply(string setting)
    {
        Current = Resolve(setting);
        var merged = Application.Current.Resources.MergedDictionaries;
        var old = merged.FirstOrDefault(d => d.Source?.OriginalString.Contains("Localization/Strings.") == true);
        var dict = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Localization/Strings.{Current}.xaml") };
        if (old != null) merged[merged.IndexOf(old)] = dict;
        else merged.Add(dict);
        // XAML {DynamicResource} texts update by themselves; code-built texts listen to this.
        Changed?.Invoke();
    }

    public static string T(string key) => Application.Current?.TryFindResource(key) as string ?? key;

    public static string F(string key, params object?[] args)
    {
        try { return string.Format(T(key), args); }
        catch (FormatException) { return T(key); }
    }
}
