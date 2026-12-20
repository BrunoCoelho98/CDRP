using CDRP.Core.Detection;
using CDRP.Core.Models;

namespace CDRP.Core.Sources;

/// <summary>A game installed through Steam.</summary>
public sealed record SteamApp(int AppId, string Name, string InstallPath);

/// <summary>
/// Index of the local Steam library built from appmanifest_*.acf files. A process belongs
/// to a Steam game when its executable lives inside that game's install folder.
/// </summary>
public sealed class SteamLibrary
{
    // Tools that live in steamapps/common but are not games.
    private static readonly HashSet<int> NonGames = new() { 228980, 1070560, 1391110, 1628350, 1493710, 431960, 250820 };

    private readonly List<(string Prefix, SteamApp App)> _apps;

    private SteamLibrary(List<(string, SteamApp)> apps)
    {
        // Longest prefix first, so nested install folders resolve to the most specific app.
        _apps = apps.OrderByDescending(a => a.Item1.Length).ToList();
    }

    public static SteamLibrary Empty { get; } = new(new());

    public int Count => _apps.Count;

    public IEnumerable<SteamApp> Apps => _apps.Select(a => a.App);

    /// <summary>Scans the given Steam install folders and any extra library folders.</summary>
    public static SteamLibrary Load(IEnumerable<string> steamRoots, IEnumerable<string>? extraLibraries = null)
    {
        var libraries = new List<string>();
        void AddLibrary(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            var norm = TextUtil.NormalizePath(path);
            if (!libraries.Any(l => TextUtil.NormalizePath(l) == norm))
                libraries.Add(path.Trim());
        }

        foreach (var root in steamRoots)
        {
            AddLibrary(root);
            foreach (var vdf in new[] { Path.Combine(root, "steamapps", "libraryfolders.vdf"), Path.Combine(root, "config", "libraryfolders.vdf") })
            {
                var text = TryRead(vdf);
                if (text is null)
                    continue;
                foreach (var pair in Vdf.Pairs(text))
                {
                    if (pair.Key.Equals("path", StringComparison.OrdinalIgnoreCase))
                        AddLibrary(pair.Value);
                }
            }
        }
        foreach (var extra in extraLibraries ?? Array.Empty<string>())
            AddLibrary(extra);

        var apps = new List<(string, SteamApp)>();
        var seen = new HashSet<int>();
        foreach (var library in libraries)
        {
            var steamapps = Path.Combine(library, "steamapps");
            IEnumerable<string> manifests;
            try
            {
                manifests = Directory.Exists(steamapps)
                    ? Directory.EnumerateFiles(steamapps, "appmanifest_*.acf").ToList()
                    : Enumerable.Empty<string>();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var manifest in manifests)
            {
                var app = ParseManifest(TryRead(manifest), Path.Combine(steamapps, "common"));
                if (app is null || NonGames.Contains(app.AppId) || !seen.Add(app.AppId))
                    continue;
                if (app.Name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase)
                    || app.Name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase)
                    || app.Name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase))
                    continue;
                apps.Add((TextUtil.NormalizePath(app.InstallPath) + "/", app));
            }
        }
        return new SteamLibrary(apps);
    }

    /// <summary>Parses an appmanifest_*.acf file. Returns null when it lacks an id, name or folder.</summary>
    public static SteamApp? ParseManifest(string? text, string commonDir)
    {
        if (string.IsNullOrEmpty(text))
            return null;
        var id = Vdf.First(text, "appid");
        var name = Vdf.First(text, "name");
        var dir = Vdf.First(text, "installdir");
        if (!int.TryParse(id, out var appId) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dir))
            return null;
        return new SteamApp(appId, name.Trim(), Path.Combine(commonDir, dir));
    }

    /// <summary>The Steam game whose install folder contains <paramref name="executablePath"/>.</summary>
    public SteamApp? FindByExecutable(string? executablePath)
    {
        if (string.IsNullOrEmpty(executablePath))
            return null;
        var exe = TextUtil.NormalizePath(executablePath);
        foreach (var (prefix, app) in _apps)
        {
            if (exe.StartsWith(prefix, StringComparison.Ordinal))
                return app;
        }
        return null;
    }

    public static string StorePage(int appId) => $"https://store.steampowered.com/app/{appId}";

    public static DetectedGame ToGame(SteamApp app, string? cover) => new()
    {
        Id = "steam:" + app.AppId,
        Name = app.Name,
        Source = GameSource.Steam,
        ImageKey = cover,
        Url = StorePage(app.AppId),
        UrlLabel = "View on Steam",
    };

    private static string? TryRead(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
