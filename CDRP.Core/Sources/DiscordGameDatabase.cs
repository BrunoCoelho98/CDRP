using System.Text.Json;
using CDRP.Core.Detection;
using CDRP.Core.Models;

namespace CDRP.Core.Sources;

/// <summary>A game in Discord's database of detectable applications.</summary>
public sealed record DiscordGame(string Id, string Name, string? IconHash);

/// <summary>
/// Discord's public list of games it can detect (https://discord.com/api/v9/applications/detectable),
/// indexed by executable. Each game lists one or more executables such as "game.exe" or
/// "some folder/game.exe"; a process matches when its path ends with one of them.
/// </summary>
public sealed class DiscordGameDatabase
{
    public const string Url = "https://discord.com/api/v9/applications/detectable";

    // Executable name (basename) → candidates (full pattern, exact-basename-only flag, game).
    private readonly Dictionary<string, List<(string Pattern, bool BasenameOnly, DiscordGame Game)>> _byExe;

    private DiscordGameDatabase(Dictionary<string, List<(string, bool, DiscordGame)>> byExe, int count)
    {
        _byExe = byExe;
        Count = count;
    }

    public static DiscordGameDatabase Empty { get; } = new(new(), 0);

    /// <summary>Number of games in the database.</summary>
    public int Count { get; }

    /// <summary>Parses the JSON array returned by Discord. Unknown or malformed entries are skipped.</summary>
    public static DiscordGameDatabase Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var byExe = new Dictionary<string, List<(string, bool, DiscordGame)>>(StringComparer.Ordinal);
        var count = 0;
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return Empty;

        foreach (var app in doc.RootElement.EnumerateArray())
        {
            var id = GetString(app, "id");
            var name = GetString(app, "name");
            if (id is null || string.IsNullOrWhiteSpace(name)
                || !app.TryGetProperty("executables", out var exes) || exes.ValueKind != JsonValueKind.Array)
                continue;

            var game = new DiscordGame(id, name.Trim(), GetString(app, "icon_hash") ?? GetString(app, "icon"));
            var added = false;
            foreach (var exe in exes.EnumerateArray())
            {
                var os = GetString(exe, "os");
                if (os is not null && os != "win32")
                    continue;
                if (exe.TryGetProperty("is_launcher", out var launcher) && launcher.ValueKind == JsonValueKind.True)
                    continue;
                var raw = GetString(exe, "name");
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                var basenameOnly = raw.StartsWith('>');
                var pattern = TextUtil.NormalizePath(basenameOnly ? raw[1..] : raw);
                var basename = pattern[(pattern.LastIndexOf('/') + 1)..];
                if (basename.Length == 0)
                    continue;
                if (!byExe.TryGetValue(basename, out var list))
                    byExe[basename] = list = new();
                list.Add((pattern, basenameOnly, game));
                added = true;
            }
            if (added)
                count++;
        }
        return new DiscordGameDatabase(byExe, count);
    }

    /// <summary>
    /// The game whose executable matches <paramref name="executablePath"/>. The longest
    /// (most specific) pattern wins; when two different games tie, nothing is returned,
    /// since a generic name such as "game.exe" cannot tell them apart.
    /// </summary>
    public DiscordGame? FindByExecutable(string? executablePath)
    {
        if (string.IsNullOrEmpty(executablePath))
            return null;
        var path = TextUtil.NormalizePath(executablePath);
        var basename = path[(path.LastIndexOf('/') + 1)..];
        if (!_byExe.TryGetValue(basename, out var candidates))
            return null;

        DiscordGame? best = null;
        var bestLength = -1;
        var tie = false;
        foreach (var (pattern, basenameOnly, game) in candidates)
        {
            bool matches = basenameOnly
                ? pattern == basename
                : path == pattern || path.EndsWith("/" + pattern, StringComparison.Ordinal);
            if (!matches)
                continue;
            if (pattern.Length > bestLength)
            {
                best = game;
                bestLength = pattern.Length;
                tie = false;
            }
            else if (pattern.Length == bestLength && best is not null && best.Id != game.Id)
            {
                tie = true;
            }
        }
        return tie ? null : best;
    }

    public static string? IconUrl(DiscordGame game) =>
        string.IsNullOrEmpty(game.IconHash) ? null : $"https://cdn.discordapp.com/app-icons/{game.Id}/{game.IconHash}.png?size=512";

    public static DetectedGame ToGame(DiscordGame game) => new()
    {
        Id = "discord:" + game.Id,
        Name = game.Name,
        Source = GameSource.DiscordDatabase,
        ImageKey = IconUrl(game),
    };

    private static string? GetString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
