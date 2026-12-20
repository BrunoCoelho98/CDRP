using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDRP.Core.Detection;

/// <summary>String helpers for matching processes, paths and titles.</summary>
public static partial class TextUtil
{
    /// <summary>"Game.EXE " → "game"</summary>
    public static string NormalizeProcessName(string? name)
    {
        var n = (name ?? "").Trim().ToLowerInvariant();
        return n.EndsWith(".exe", StringComparison.Ordinal) ? n[..^4] : n;
    }

    /// <summary>"C:\Games\Foo\" → "c:/games/foo"</summary>
    public static string NormalizePath(string? path) =>
        (path ?? "").Trim().Replace('\\', '/').TrimEnd('/').ToLowerInvariant();

    /// <summary>
    /// Turns a window title into the bare game name: drops bracketed parts,
    /// version numbers and decorations. "Umineko ~Foo~ (8.2b r3978)" → "Umineko ~Foo~".
    /// </summary>
    public static string CleanTitle(string? title)
    {
        var t = title ?? "";
        t = BracketsRegex().Replace(t, " ");
        t = VersionRegex().Replace(t, " ");
        t = SpacesRegex().Replace(t, " ").Trim();
        return t.Trim(' ', '-', '|', ':', '–', '—', '~', '～', '/');
    }

    /// <summary>
    /// The cleaned title and its leading segments, most specific first:
    /// "Summer Pockets - Chapter 1" → ["Summer Pockets - Chapter 1", "Summer Pockets"].
    /// </summary>
    public static IReadOnlyList<string> TitleCandidates(string? title)
    {
        var result = new List<string>();
        void Add(string s)
        {
            s = s.Trim().Trim('-', '|', ':', '–', '—', '~', '～', ' ');
            if (s.Length >= 2 && !result.Contains(s, StringComparer.OrdinalIgnoreCase))
                result.Add(s);
        }

        var cleaned = CleanTitle(title);
        Add(cleaned);
        foreach (var sep in Separators)
        {
            var idx = cleaned.IndexOf(sep, StringComparison.Ordinal);
            if (idx > 0)
                Add(cleaned[..idx]);
        }
        return result;
    }

    private static readonly string[] Separators = { " - ", " | ", " – ", " — ", "：", ": ", " ~", "～", "〜", "｜" };

    /// <summary>Lowercase letters and digits only (any script), for loose comparisons.</summary>
    public static string Fold(string? s)
    {
        if (string.IsNullOrEmpty(s))
            return "";
        var decomposed = s.Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
            // Combining marks (accents) and punctuation are dropped.
            else if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
        }
        return sb.ToString();
    }

    /// <summary>
    /// Similarity of two titles in [0, 1]: 1 when equal after folding; when one contains
    /// the other, 0.6 to 1 depending on how much of the longer one it covers ("Umineko" in
    /// "Umineko no Naku Koro ni" ≈ 0.75); otherwise the Dice coefficient of character
    /// bigrams (works for both Latin and Japanese titles).
    /// </summary>
    public static double Similarity(string? a, string? b)
    {
        var x = Fold(a);
        var y = Fold(b);
        if (x.Length == 0 || y.Length == 0)
            return 0;
        if (x == y)
            return 1;
        var shorter = Math.Min(x.Length, y.Length);
        var longer = Math.Max(x.Length, y.Length);
        if (shorter >= 4 && (x.Contains(y, StringComparison.Ordinal) || y.Contains(x, StringComparison.Ordinal)))
            return 0.6 + 0.4 * shorter / longer;
        if (x.Length < 2 || y.Length < 2)
            return 0;

        var bigrams = new Dictionary<(char, char), int>();
        for (var i = 0; i < x.Length - 1; i++)
        {
            var k = (x[i], x[i + 1]);
            bigrams[k] = bigrams.GetValueOrDefault(k) + 1;
        }
        var common = 0;
        for (var i = 0; i < y.Length - 1; i++)
        {
            var k = (y[i], y[i + 1]);
            if (bigrams.TryGetValue(k, out var n) && n > 0)
            {
                bigrams[k] = n - 1;
                common++;
            }
        }
        return 2.0 * common / (x.Length - 1 + y.Length - 1);
    }

    /// <summary>Truncates to at most <paramref name="maxBytes"/> UTF-8 bytes without splitting a character.</summary>
    public static string TruncateUtf8(string s, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(s) <= maxBytes)
            return s;
        var sb = new StringBuilder();
        var bytes = 0;
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext())
        {
            var element = (string)e.Current;
            var n = Encoding.UTF8.GetByteCount(element);
            if (bytes + n > maxBytes - 3)
                break;
            sb.Append(element);
            bytes += n;
        }
        return sb.ToString().TrimEnd() + "…";
    }

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|【[^】]*】|（[^）]*）|<[^>]*>|「[^」]*」$")]
    private static partial Regex BracketsRegex();

    [GeneratedRegex(@"(?i)\b(?:ver(?:sion)?\.?\s*|v|r)\d+(?:[.\-_]\d+)*[a-z]?\b")]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();
}
