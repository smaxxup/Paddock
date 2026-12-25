namespace Paddock.Core.Search;

/// <summary>Small subsequence matcher with bonuses for prefixes, word starts and consecutive hits.</summary>
public static class FuzzyMatcher
{
    /// <returns>Higher is better; null when <paramref name="query"/> is not a subsequence of <paramref name="text"/>.</returns>
    public static int? Score(string query, string text)
    {
        if (string.IsNullOrWhiteSpace(query)) return 0;
        query = query.Trim();
        if (text.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1000 - text.Length;
        var contains = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (contains >= 0) return 800 - contains - text.Length;

        var score = 0;
        var ti = 0;
        var lastMatch = -2;
        foreach (var qc in query)
        {
            if (char.IsWhiteSpace(qc)) continue;
            // Prefer continuing a run, then the next word start, then any later occurrence.
            var pick = -1;
            if (ti < text.Length && ti == lastMatch + 1 && SameChar(text[ti], qc)) pick = ti;
            if (pick < 0)
                for (var i = ti; i < text.Length; i++)
                    if (SameChar(text[i], qc) && IsWordStart(text, i)) { pick = i; break; }
            if (pick < 0)
                for (var i = ti; i < text.Length; i++)
                    if (SameChar(text[i], qc)) { pick = i; break; }
            if (pick < 0) return null;

            score += 10;
            if (pick == lastMatch + 1) score += 15;
            if (IsWordStart(text, pick)) score += 20;
            lastMatch = pick;
            ti = pick + 1;
        }
        return score - text.Length;
    }

    private static bool SameChar(char a, char b) => char.ToLowerInvariant(a) == char.ToLowerInvariant(b);

    private static bool IsWordStart(string text, int i) =>
        i == 0 || !char.IsLetterOrDigit(text[i - 1]) || (char.IsUpper(text[i]) && char.IsLower(text[i - 1]));

    public static IEnumerable<(T Item, int Score)> Rank<T>(IEnumerable<T> items, string query, Func<T, string> text, int limit = 50) =>
        items
            .Select(i => (Item: i, Score: Score(query, text(i))))
            .Where(t => t.Score is not null)
            .Select(t => (t.Item, Score: t.Score!.Value))
            .OrderByDescending(t => t.Score)
            .Take(limit);
}
