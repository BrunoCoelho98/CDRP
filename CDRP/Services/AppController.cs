using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows.Threading;
using CDRP.Core.Detection;
using CDRP.Core.Models;
using CDRP.Core.Presence;
using CDRP.Core.Sources;
using CDRP.Core.Storage;
using CDRP.Core.Tracking;

namespace CDRP.Services;

/// <summary>
/// Runs CDRP: scans windows on a timer, identifies the game, tracks play time and keeps the
/// Discord activity up to date. Lives on the UI thread; <see cref="StateChanged"/> is raised there.
/// </summary>
internal sealed class AppController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly HttpClient _http;
    private readonly GameDetector _detector = new();
    private readonly PlaySessionTracker _tracker = new();
    private readonly DiscordPresenceService _discord = new();
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _reloadDebounce;
    private readonly TimedCache<string> _coverCache;
    private readonly TimedCache<VndbEntry> _vndbCache;
    private FileSystemWatcher? _gamesWatcher;
    private bool _scanning;
    private DateTimeOffset _lastFlush = DateTimeOffset.UtcNow;

    public AppController(AppPaths paths, Dispatcher dispatcher)
    {
        Paths = paths;
        _dispatcher = dispatcher;
        paths.EnsureCreated();

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"CDRP/{Version} (+https://github.com/BrunoCoelho98/CDRP)");

        Settings = LoadSettings();
        Stats = new PlayStats(paths.Stats);
        _coverCache = new TimedCache<string>(paths.CoverCache) { HitTtl = TimeSpan.FromDays(30), MissTtl = TimeSpan.FromDays(3) };
        _vndbCache = new TimedCache<VndbEntry>(paths.VndbCache) { HitTtl = TimeSpan.FromDays(30), MissTtl = TimeSpan.FromDays(1) };
        _detector.SteamCovers = new SteamCoverResolver(_http, _coverCache);
        _detector.Vndb = new VndbClient(_http, _vndbCache);
        Assets = DiscordAssetCatalog.Empty(Settings.DiscordClientId);

        _tracker.PlayTimeAdded += (game, amount) => Stats.AddPlayTime(game, amount, DateTimeOffset.Now);
        _tracker.SessionStarted += s =>
        {
            Stats.AddSession(s.Game);
            Log.Info($"Session started: {s.Game.Name} ({s.Game.Source})");
        };
        _tracker.SessionEnded += s =>
            Log.Info($"Session ended: {s.Game.Name}, played {TimeFormat.Short(s.PlayTime)}, paused {TimeFormat.Short(s.PausedTime)}");
        _discord.StatusChanged += _ => _dispatcher.BeginInvoke(RaiseStateChanged);

        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _timer.Tick += async (_, _) => await ScanAsync();
        _reloadDebounce = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(700) };
        _reloadDebounce.Tick += (_, _) =>
        {
            _reloadDebounce.Stop();
            ReloadGames();
        };
    }

    public static string Version =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2.0.0";

    public AppPaths Paths { get; }
    public AppSettings Settings { get; }
    public PlayStats Stats { get; }
    public DiscordAssetCatalog Assets { get; private set; }

    /// <summary>Last scan's result (null when no game is open).</summary>
    public DetectionResult? Detection { get; private set; }
    public PlaySession? Session => _tracker.Current;
    public string DiscordStatus => _discord.Status;
    public int CustomGameCount => _detector.Custom.Count;
    public int SteamGameCount => _detector.Steam.Count;
    public int DiscordGameCount => _detector.Discord.Count;
    public string? GamesFileError { get; private set; }

    /// <summary>When set, the activity is cleared on Discord but play time is still tracked.</summary>
    public bool PresenceHidden { get; private set; }

    public event Action? StateChanged;

    public void Start()
    {
        EnsureGamesFile();
        ReloadGames();
        ApplySettings();
        WatchGamesFile();
        _ = ScanAsync();
        _ = LoadDiscordDatabaseAsync(forceRefresh: false);
    }

    /// <summary>Re-applies settings after they were changed in the UI, and saves them.</summary>
    public void ApplySettings()
    {
        Settings.PollIntervalSeconds = Math.Clamp(Settings.PollIntervalSeconds, 2, 60);
        _timer.Interval = TimeSpan.FromSeconds(Settings.PollIntervalSeconds);
        _timer.Start();
        _tracker.GracePeriod = TimeSpan.FromSeconds(Math.Clamp(Settings.SessionGraceSeconds, 0, 600));
        _detector.Options = DetectorOptions.From(Settings);
        _detector.ClearCaches();

        var clientId = Environment.GetEnvironmentVariable("DISCORD_CLIENT_ID");
        if (string.IsNullOrWhiteSpace(clientId))
            clientId = string.IsNullOrWhiteSpace(Settings.DiscordClientId) ? AppSettings.DefaultDiscordClientId : Settings.DiscordClientId.Trim();
        if (clientId != _discord.ClientId)
        {
            _discord.Start(clientId);
            _ = LoadAssetsAsync();
        }

        ReloadSteam();
        SaveSettings();
        PushPresence();
        RaiseStateChanged();
    }

    public void SaveSettings()
    {
        try
        {
            JsonFile.Save(Paths.Settings, Settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Could not save settings", ex);
        }
    }

    public void SetPresenceHidden(bool hidden)
    {
        PresenceHidden = hidden;
        PushPresence();
        RaiseStateChanged();
    }

    /// <summary>Reads games.json again. On a syntax error the previous list stays in use.</summary>
    public void ReloadGames()
    {
        try
        {
            var entries = JsonFile.Load<List<CustomGameEntry>>(Paths.Games) ?? new List<CustomGameEntry>();
            _detector.Custom = new CustomGameSource(entries);
            _detector.ClearCaches();
            GamesFileError = null;
            Log.Info($"Loaded {_detector.Custom.Count} games from games.json");
        }
        catch (JsonException ex)
        {
            GamesFileError = $"games.json has an error (line {ex.LineNumber + 1}): {ex.Message}";
            Log.Error(GamesFileError);
        }
        catch (IOException ex)
        {
            GamesFileError = "games.json could not be read: " + ex.Message;
        }
        RaiseStateChanged();
        _ = ScanAsync();
    }

    /// <summary>Appends a game to games.json.</summary>
    public void AddCustomGame(CustomGameEntry entry)
    {
        var entries = JsonFile.TryLoad<List<CustomGameEntry>>(Paths.Games) ?? new List<CustomGameEntry>();
        entries.RemoveAll(e => e.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase));
        entries.Add(entry);
        JsonFile.Save(Paths.Games, entries);
        ReloadGames();
    }

    public Task RefreshDiscordDatabaseAsync() => LoadDiscordDatabaseAsync(forceRefresh: true);

    public IReadOnlyList<WindowSnapshot> ListWindows() => WindowScanner.Scan();

    private async Task LoadDiscordDatabaseAsync(bool forceRefresh)
    {
        var loader = new DiscordGameDatabaseLoader(_http, Paths.DiscordDatabaseCache);
        var db = await loader.LoadAsync(forceRefresh);
        _detector.Discord = db;
        Log.Info($"Discord game database: {db.Count} games");
        RaiseStateChanged();
    }

    private async Task LoadAssetsAsync()
    {
        var id = _discord.ClientId ?? Settings.DiscordClientId;
        Assets = await DiscordAssetCatalog.LoadAsync(_http, id);
        RaiseStateChanged();
    }

    private void ReloadSteam()
    {
        try
        {
            _detector.Steam = Settings.UseSteamLibrary
                ? SteamLibrary.Load(SteamLocator.FindSteamRoots(), Settings.ExtraSteamLibraries)
                : SteamLibrary.Empty;
        }
        catch (Exception ex)
        {
            Log.Error("Could not read the Steam library", ex);
            _detector.Steam = SteamLibrary.Empty;
        }
    }

    private async Task ScanAsync()
    {
        if (_scanning)
            return;
        _scanning = true;
        try
        {
            var result = await Task.Run(async () => await _detector.DetectAsync(WindowScanner.Scan()));
            var now = DateTimeOffset.UtcNow;
            Detection = result;
            _tracker.Update(result?.Game, result?.IsFocused ?? false, now);
            PushPresence();

            if (now - _lastFlush > TimeSpan.FromMinutes(1))
                Flush();
        }
        catch (Exception ex)
        {
            Log.Error("Scan failed", ex);
        }
        finally
        {
            _scanning = false;
        }
        RaiseStateChanged();
    }

    private void PushPresence()
    {
        var session = _tracker.Current;
        if (session is null || PresenceHidden)
        {
            _discord.Set(null);
            return;
        }
        _discord.Set(PresenceBuilder.Build(session, Stats.TotalFor(session.Game.Id), Settings.ShowPausedState, Settings.ShowButtons));
    }

    private void Flush()
    {
        _lastFlush = DateTimeOffset.UtcNow;
        Stats.Flush();
        _coverCache.Flush();
        _vndbCache.Flush();
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return JsonFile.Load<AppSettings>(Paths.Settings) ?? new AppSettings();
        }
        catch (JsonException ex)
        {
            Log.Error("settings.json is invalid, using defaults", ex);
            return new AppSettings();
        }
    }

    /// <summary>Creates games.json from the built-in list on first run.</summary>
    private void EnsureGamesFile()
    {
        if (File.Exists(Paths.Games))
            return;
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CDRP.games.json");
        if (stream is null)
            return;
        using var file = File.Create(Paths.Games);
        stream.CopyTo(file);
    }

    private void WatchGamesFile()
    {
        _gamesWatcher = new FileSystemWatcher(Paths.Root, Path.GetFileName(Paths.Games))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        FileSystemEventHandler restart = (_, _) => _dispatcher.BeginInvoke(() =>
        {
            _reloadDebounce.Stop();
            _reloadDebounce.Start();
        });
        _gamesWatcher.Changed += restart;
        _gamesWatcher.Created += restart;
        _gamesWatcher.Renamed += (s, e) => restart(s, e);
    }

    private void RaiseStateChanged() => StateChanged?.Invoke();

    public void Dispose()
    {
        _timer.Stop();
        _gamesWatcher?.Dispose();
        _tracker.Stop(DateTimeOffset.UtcNow);
        Flush();
        _discord.Dispose();
        _http.Dispose();
    }
}
