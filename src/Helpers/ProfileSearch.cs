using System.Globalization;
using System.Text;

namespace VR.WolverineTool.Helpers
{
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
        // The same physical keys in the Cyrillic and the Latin layout, position by position.
        private const string CyrillicKeys = "йцукенгшщзхїфівапролджєячсмитьбюыэъё";

        private const string LatinKeys = "qwertyuiop[]asdfghjkl;'zxcvbnm,.s']`";

        /// <summary>Lower case, no accents, apostrophes dropped, other non-alphanumerics → spaces.</summary>
        public static string Normalize(string text)
        {
            var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);

            foreach (var ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                    continue;

                if (ch is '\'' or '’' or '‘' or '`' or '´')
                    continue;

                if (char.IsLetterOrDigit(ch))
                    builder.Append(ch);
                else
                    builder.Append(' ');
            }

            return builder.ToString();
        }

        public static bool Matches(string name, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return true;

            if (MatchesNormalized(name, query))
                return true;

            var latin = FromCyrillicLayout(query);

            return latin != query.ToLowerInvariant() && MatchesNormalized(name, latin);
        }

        /// <summary>True when the profile name starts with the typed prefix (type-ahead in the slot pickers).</summary>
        public static bool StartsWith(string name, string prefix)
        {
            return Normalize(name).TrimStart().StartsWith(prefix, StringComparison.Ordinal);
        }

        private static string FromCyrillicLayout(string query)
        {
            var builder = new StringBuilder(query.Length);

            foreach (var ch in query.ToLowerInvariant())
            {
                var index = CyrillicKeys.IndexOf(ch);

                if (index >= 0)
                    builder.Append(LatinKeys[index]);
                else
                    builder.Append(ch);
            }

            return builder.ToString();
        }

        private static string[] Words(string text)
        {
            return text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool MatchesNormalized(string name, string query)
        {
            var words = Words(Normalize(name));
            var compact = string.Concat(words);
            var initials = string.Concat(words.Select(w => w[0]));
            var tokens = Words(Normalize(query));

            if (tokens.Length == 0)
                return true;

            // The whole query as initials ("rdr", "gow") or squeezed together ("darksouls").
            var joined = string.Concat(tokens);

            if (joined.Length >= 2 && initials.StartsWith(joined, StringComparison.Ordinal))
                return true;

            if (joined.Length >= 3 && compact.Contains(joined, StringComparison.Ordinal))
                return true;

            // 1–2 letters: only the start of a word (otherwise "ac" would also find "Legacy").
            return tokens.All(t => (t.Length >= 3 && compact.Contains(t, StringComparison.Ordinal))
                || words.Any(w => w.StartsWith(t, StringComparison.Ordinal))
                || (t.Length >= 4 && words.Any(w => CloseEnough(t, w))));
        }

        /// <summary>One edit (typo, missing / extra letter) between the token and the word (or its start).</summary>
        private static bool CloseEnough(string token, string word)
        {
            if (Math.Abs(token.Length - word.Length) <= 1 && Distance(token, word) <= 1)
                return true;

            if (word.Length <= token.Length)
                return false;

            if (Distance(token, word[..token.Length]) <= 1)
                return true;

            if (word.Length > token.Length + 1 && Distance(token, word[..(token.Length + 1)]) <= 1)
                return true;

            return token.Length > 1 && Distance(token, word[..(token.Length - 1)]) <= 1;
        }

        /// <summary>Levenshtein distance.</summary>
        private static int Distance(string a, string b)
        {
            var previous = new int[b.Length + 1];
            var current = new int[b.Length + 1];

            for (var j = 0; j <= b.Length; j++)
                previous[j] = j;

            for (var i = 1; i <= a.Length; i++)
            {
                current[0] = i;

                for (var j = 1; j <= b.Length; j++)
                {
                    var substitution = 1;

                    if (a[i - 1] == b[j - 1])
                        substitution = 0;

                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + substitution);
                }

                (previous, current) = (current, previous);
            }

            return previous[b.Length];
        }
    }
}