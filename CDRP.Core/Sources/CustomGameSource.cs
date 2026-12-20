using System.Text.RegularExpressions;
using CDRP.Core.Detection;
using CDRP.Core.Models;

namespace CDRP.Core.Sources;

/// <summary>Matches windows against the user's games.json.</summary>
public sealed class CustomGameSource
{
    private readonly List<(CustomGameEntry Entry, string? Process, Regex? Regex)> _entries = new();

    public CustomGameSource(IEnumerable<CustomGameEntry> entries)
    {
        foreach (var e in entries)
        {
            if (string.IsNullOrWhiteSpace(e.Name))
                continue;
            var process = string.IsNullOrWhiteSpace(e.ProcessName) ? null : TextUtil.NormalizeProcessName(e.ProcessName);
            var hasTitle = !string.IsNullOrWhiteSpace(e.WindowTitle);
            if (process is null && !hasTitle)
                continue; // would match every window

            Regex? regex = null;
            if (hasTitle && e.TitleMatch == TitleMatchMode.Regex)
            {
                try
                {
                    regex = new Regex(e.WindowTitle!, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                        TimeSpan.FromMilliseconds(100));
                }
                catch (ArgumentException)
                {
                    continue; // invalid pattern: skip the entry rather than crash
                }
            }
            _entries.Add((e, process, regex));
        }
    }

    public int Count => _entries.Count;

    public IEnumerable<CustomGameEntry> Entries => _entries.Select(e => e.Entry);

    /// <summary>The first entry that matches the window, or null.</summary>
    public CustomGameEntry? Match(WindowSnapshot window)
    {
        var process = TextUtil.NormalizeProcessName(window.ProcessName);
        foreach (var (entry, entryProcess, regex) in _entries)
        {
            if (entryProcess is not null && entryProcess != process)
                continue;
            if (!string.IsNullOrWhiteSpace(entry.WindowTitle) && !TitleMatches(entry, regex, window.Title))
                continue;
            return entry;
        }
        return null;
    }

    private static bool TitleMatches(CustomGameEntry entry, Regex? regex, string title)
    {
        var expected = entry.WindowTitle!.Trim();
        var actual = title.Trim();
        try
        {
            return entry.TitleMatch switch
            {
                TitleMatchMode.Exact => actual.Equals(expected, StringComparison.OrdinalIgnoreCase),
                TitleMatchMode.StartsWith => actual.StartsWith(expected, StringComparison.OrdinalIgnoreCase),
                TitleMatchMode.Regex => regex!.IsMatch(actual),
                _ => actual.Contains(expected, StringComparison.OrdinalIgnoreCase),
            };
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    public static DetectedGame ToGame(CustomGameEntry entry) => new()
    {
        Id = "custom:" + entry.Name.Trim().ToLowerInvariant(),
        Name = entry.Name.Trim(),
        Source = GameSource.Custom,
        ImageKey = string.IsNullOrWhiteSpace(entry.Icon) ? null : entry.Icon.Trim(),
        Url = string.IsNullOrWhiteSpace(entry.Url) ? null : entry.Url.Trim(),
        UrlLabel = string.IsNullOrWhiteSpace(entry.Url) ? null : "Game page",
    };
}
