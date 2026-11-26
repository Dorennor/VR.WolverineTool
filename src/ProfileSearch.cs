using System.Globalization;
using System.Text;

namespace WolverineTool;

/// <summary>
/// Forgiving search for the profile library:
///  - case, accents and punctuation don't matter ("assassins" finds "Assassin's Creed");
///  - several words in any order, each may be the start of a word or any part of the name;
///  - initials ("ac" → Assassin's Creed, "gow" → God of War);
///  - one typo per word of 4+ letters ("blodborne");
///  - a query typed in the Ukrainian / Russian keyboard layout by mistake is also tried as Latin
///    (profile names are Latin-only on the controller).
/// </summary>
public static class ProfileSearch
{
    private const string Cyr = "йцукенгшщзхїфівапролджєячсмитьбюыэъё";
    private const string Lat = "qwertyuiop[]asdfghjkl;'zxcvbnm,.s']`";

    /// <summary>Lower case, no accents, apostrophes dropped, other non-alphanumerics → spaces.</summary>
    public static string Normalize(string s)
    {
        var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (var ch in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (ch is '\'' or '’' or '‘' or '`' or '´') continue;
            b.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }
        return b.ToString();
    }

    private static string FromCyrillicLayout(string q)
    {
        var b = new StringBuilder(q.Length);
        foreach (var ch in q.ToLowerInvariant())
        {
            var i = Cyr.IndexOf(ch);
            b.Append(i >= 0 ? Lat[i] : ch);
        }
        return b.ToString();
    }

    private static string[] Words(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public static bool Matches(string name, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        if (MatchesNormalized(name, query)) return true;
        var latin = FromCyrillicLayout(query);
        return latin != query.ToLowerInvariant() && MatchesNormalized(name, latin);
    }

    private static bool MatchesNormalized(string name, string query)
    {
        var n = Normalize(name);
        var words = Words(n);
        var compact = string.Concat(words);
        var initials = string.Concat(words.Select(w => w[0]));
        var tokens = Words(Normalize(query));
        if (tokens.Length == 0) return true;

        // the whole query as initials ("rdr", "gow") or squeezed together ("darksouls")
        var q = string.Concat(tokens);
        if (q.Length >= 2 && initials.StartsWith(q)) return true;
        if (q.Length >= 3 && compact.Contains(q)) return true;

        // 1–2 letters: only the start of a word (otherwise "ac" would also find "Legacy")
        return tokens.All(t =>
            (t.Length >= 3 && compact.Contains(t))
            || words.Any(w => w.StartsWith(t))
            || (t.Length >= 4 && words.Any(w => CloseEnough(t, w))));
    }

    /// <summary>One edit (typo, missing / extra letter) between the token and the word (or its start).</summary>
    private static bool CloseEnough(string t, string w)
    {
        if (Math.Abs(t.Length - w.Length) <= 1 && Distance(t, w) <= 1) return true;
        if (w.Length > t.Length)
        {
            if (Distance(t, w[..t.Length]) <= 1) return true;
            if (w.Length > t.Length + 1 && Distance(t, w[..(t.Length + 1)]) <= 1) return true;
            if (t.Length > 1 && Distance(t, w[..(t.Length - 1)]) <= 1) return true;
        }
        return false;
    }

    private static int Distance(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
