namespace Fm27Editor.App;

/// <summary>
/// One place for the picker windows' matching, so typing "man utd" finds Manchester United the same way the universal
/// search does: folded text, word prefixes, token-loose order, the leading article and the entity's short name or id.
/// </summary>
internal static class PickerSearch
{
    static readonly string[] Articles = ["le", "la", "les", "el", "los", "las", "il", "lo", "the", "de", "do", "da", "os", "as", "al", "das", "der", "die", "den"];

    public static bool Hit(string? query, string? name, string? shortName = null, int? id = null) =>
        Score(query, name, shortName, id) >= 0;

    public static int Score(string? query, string? name, string? shortName = null, int? id = null)
    {
        string q = MainWindow.Fold((query ?? "").Trim());
        if (q.Length == 0) return 0;
        if (id is { } want && int.TryParse(q, out int typed) && typed == want) return 1000;
        string[]? qTokens = q.Contains(' ') ? q.Split(' ', StringSplitOptions.RemoveEmptyEntries) : null;
        int score = Math.Max(ScoreText(q, qTokens, name), ScoreText(q, qTokens, shortName));
        if (score >= 0) return score;
        if (qTokens is { Length: > 1 } && Articles.Contains(qTokens[0]))
        {
            string rest = string.Join(' ', qTokens.Skip(1));
            var restTokens = qTokens.Length > 2 ? qTokens[1..] : null;
            return Math.Max(ScoreText(rest, restTokens, name), ScoreText(rest, restTokens, shortName));
        }
        return -1;
    }

    static int ScoreText(string q, string[]? qTokens, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return -1;
        string folded = MainWindow.Fold(text);
        if (qTokens is { Length: > 1 })
        {
            for (int i = 0; i < qTokens.Length; i++)
                if (!folded.Contains(qTokens[i], StringComparison.Ordinal)) return -1;
            if (folded == q) return 100;
            if (folded.StartsWith(q, StringComparison.Ordinal)) return 85;
            if (HasWordPrefix(folded, q)) return 65;
            var words = folded.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (qTokens.All(t => words.Any(w => w.StartsWith(t, StringComparison.Ordinal)))) return 45;
            return folded.Contains(q, StringComparison.Ordinal) ? 20 : -1;
        }
        if (!folded.Contains(q, StringComparison.Ordinal)) return -1;
        if (folded == q) return 100;
        if (folded.StartsWith(q, StringComparison.Ordinal)) return 85;
        return HasWordPrefix(folded, q) ? 65 : 20;
    }

    static bool HasWordPrefix(string folded, string q)
    {
        int pos = 0;
        while ((pos = folded.IndexOf(q, pos, StringComparison.Ordinal)) >= 0)
        {
            if (pos == 0 || folded[pos - 1] == ' ') return true;
            pos++;
        }
        return false;
    }
}
