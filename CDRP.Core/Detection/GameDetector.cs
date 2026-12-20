using System.Collections.Concurrent;
using CDRP.Core.Models;
using CDRP.Core.Sources;

namespace CDRP.Core.Detection;

/// <summary>Which sources the detector may use.</summary>
public sealed record DetectorOptions
{
    public bool UseSteam { get; init; } = true;
    public bool UseDiscordDatabase { get; init; } = true;
    public bool UseVndb { get; init; } = true;
    public bool HideSuggestiveCovers { get; init; } = true;
    public IReadOnlySet<string> IgnoredProcesses { get; init; } = new HashSet<string>();

    public static DetectorOptions From(AppSettings s) => new()
    {
        UseSteam = s.UseSteamLibrary,
        UseDiscordDatabase = s.UseDiscordDatabase,
        UseVndb = s.UseVndb,
        HideSuggestiveCovers = s.HideSuggestiveCovers,
        IgnoredProcesses = s.IgnoredProcesses.Select(TextUtil.NormalizeProcessName).ToHashSet(),
    };
}

/// <summary>
/// Finds the game being played among the open windows. Windows are tried focused-first and,
/// for each window, the sources in order: games.json, Steam library, Discord's database, VNDB.
/// </summary>
public sealed class GameDetector
{
    private readonly VisualNovelEngineDetector _vnEngines;
    private readonly ConcurrentDictionary<(int Pid, string Path), DetectedGame> _vnByProcess = new();
    private readonly ConcurrentDictionary<string, DetectedGame> _enrichedCustom = new();

    public GameDetector(VisualNovelEngineDetector? vnEngines = null)
    {
        _vnEngines = vnEngines ?? new VisualNovelEngineDetector();
    }

    public DetectorOptions Options { get; set; } = new();
    public CustomGameSource Custom { get; set; } = new(Array.Empty<CustomGameEntry>());
    public SteamLibrary Steam { get; set; } = SteamLibrary.Empty;
    public SteamCoverResolver? SteamCovers { get; set; }
    public DiscordGameDatabase Discord { get; set; } = DiscordGameDatabase.Empty;
    public VndbClient? Vndb { get; set; }

    /// <summary>Forgets enriched custom entries, e.g. after games.json was edited.</summary>
    public void ClearCaches()
    {
        _enrichedCustom.Clear();
        _vnByProcess.Clear();
    }

    public async Task<DetectionResult?> DetectAsync(IReadOnlyList<WindowSnapshot> windows, CancellationToken ct = default)
    {
        var options = Options;
        var candidates = windows
            .Where(w => !string.IsNullOrWhiteSpace(w.Title))
            .Where(w => !options.IgnoredProcesses.Contains(TextUtil.NormalizeProcessName(w.ProcessName)))
            .OrderByDescending(w => w.IsForeground)
            .DistinctBy(w => (w.ProcessId, w.Title));

        foreach (var window in candidates)
        {
            ct.ThrowIfCancellationRequested();
            var game = await IdentifyAsync(window, options, ct).ConfigureAwait(false);
            if (game is null)
                continue;
            var focused = windows.Any(w => w.IsForeground && w.ProcessId == window.ProcessId);
            return new DetectionResult(game, window, focused);
        }
        return null;
    }

    /// <summary>Identifies the game shown in one window, or null.</summary>
    public async Task<DetectedGame?> IdentifyAsync(WindowSnapshot window, DetectorOptions options, CancellationToken ct = default)
    {
        var custom = Custom.Match(window);
        if (custom is not null)
            return await EnrichCustomAsync(custom, window, options, ct).ConfigureAwait(false);

        if (options.UseSteam)
        {
            var app = Steam.FindByExecutable(window.ExecutablePath);
            if (app is not null)
                return SteamLibrary.ToGame(app, await SteamCoverAsync(app.AppId, ct).ConfigureAwait(false));
        }

        if (options.UseDiscordDatabase)
        {
            var discordGame = Discord.FindByExecutable(window.ExecutablePath);
            if (discordGame is not null)
                return DiscordGameDatabase.ToGame(discordGame);
        }

        if (options.UseVndb && Vndb is not null && _vnEngines.IsVisualNovel(window.ProcessName, window.ExecutablePath))
        {
            var key = (window.ProcessId, window.ExecutablePath ?? window.ProcessName);
            if (_vnByProcess.TryGetValue(key, out var known))
                return known;
            var entry = await Vndb.SearchByTitleAsync(window.Title, ct).ConfigureAwait(false);
            if (entry is not null)
                return _vnByProcess[key] = VndbClient.ToGame(entry, options.HideSuggestiveCovers);
        }
        return null;
    }

    /// <summary>
    /// A games.json entry with no icon gets a cover from Steam or VNDB when one can be found:
    /// from its steamAppId / vndbId, or from the Steam library folder or VNDB title search.
    /// </summary>
    private async Task<DetectedGame> EnrichCustomAsync(CustomGameEntry entry, WindowSnapshot window, DetectorOptions options, CancellationToken ct)
    {
        var game = CustomGameSource.ToGame(entry);
        if (game.ImageKey is not null && (game.Url is not null || (entry.SteamAppId is null && entry.VndbId is null)))
            return game;
        if (_enrichedCustom.TryGetValue(game.Id, out var enriched))
            return enriched;

        string? image = null, url = null, label = null;
        var final = true; // false when a lookup failed transiently and should be retried

        var steamId = entry.SteamAppId ?? (options.UseSteam ? Steam.FindByExecutable(window.ExecutablePath)?.AppId : null);
        if (steamId is int appId)
        {
            image = await SteamCoverAsync(appId, ct).ConfigureAwait(false);
            final &= image is not null || SteamCovers is null;
            url = SteamLibrary.StorePage(appId);
            label = "View on Steam";
        }
        else if (Vndb is not null && (entry.VndbId is not null
                     || (options.UseVndb && _vnEngines.IsVisualNovel(window.ProcessName, window.ExecutablePath))))
        {
            var vn = entry.VndbId is not null
                ? await Vndb.GetByIdAsync(entry.VndbId, ct).ConfigureAwait(false)
                : await Vndb.SearchByTitleAsync(entry.Name, ct).ConfigureAwait(false);
            final &= vn is not null;
            if (vn is not null)
            {
                image = VndbClient.CoverFor(vn, options.HideSuggestiveCovers);
                url = VndbClient.Page(vn.Id);
                label = "View on VNDB";
            }
        }

        enriched = game with
        {
            ImageKey = game.ImageKey ?? image,
            Url = game.Url ?? url,
            UrlLabel = game.Url is not null ? game.UrlLabel : label,
        };
        if (final)
            _enrichedCustom[game.Id] = enriched;
        return enriched;
    }

    private async Task<string?> SteamCoverAsync(int appId, CancellationToken ct) =>
        SteamCovers is null ? null : await SteamCovers.GetCoverAsync(appId, ct).ConfigureAwait(false);
}
