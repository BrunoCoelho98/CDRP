using System.Text.RegularExpressions;

namespace CDRP.Core.Sources;

/// <summary>Minimal reader for Valve's KeyValues text format (appmanifest_*.acf, libraryfolders.vdf).</summary>
public static partial class Vdf
{
    /// <summary>Every "key" "value" pair in document order, nesting ignored.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Pairs(string text)
    {
        foreach (Match m in PairRegex().Matches(text))
            yield return new(Unescape(m.Groups[1].Value), Unescape(m.Groups[2].Value));
    }

    /// <summary>The first value of <paramref name="key"/> (case-insensitive), or null.</summary>
    public static string? First(string text, string key) =>
        Pairs(text).Where(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Value).FirstOrDefault();

    private static string Unescape(string s) => s.Replace("\\\\", "\\").Replace("\\\"", "\"");

    [GeneratedRegex("\"((?:[^\"\\\\]|\\\\.)*)\"[ \\t]+\"((?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex PairRegex();
}
