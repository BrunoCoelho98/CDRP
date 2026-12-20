namespace CDRP.Core.Sources;

/// <summary>Downloads Discord's game database, keeping a copy on disk for offline use.</summary>
public sealed class DiscordGameDatabaseLoader
{
    private readonly HttpClient _http;
    private readonly string _cacheFile;

    public DiscordGameDatabaseLoader(HttpClient http, string cacheFile)
    {
        _http = http;
        _cacheFile = cacheFile;
    }

    /// <summary>How old the cached copy may get before it is downloaded again.</summary>
    public TimeSpan MaxAge { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// Returns the database from the cache when it is fresh, otherwise downloads it.
    /// Falls back to a stale cache, then to an empty database, when the download fails.
    /// </summary>
    public async Task<DiscordGameDatabase> LoadAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        var cached = File.Exists(_cacheFile) ? new FileInfo(_cacheFile) : null;
        if (!forceRefresh && cached is not null && DateTime.UtcNow - cached.LastWriteTimeUtc < MaxAge)
        {
            var db = TryParse(await File.ReadAllTextAsync(_cacheFile, ct).ConfigureAwait(false));
            if (db is not null && db.Count > 0)
                return db;
        }

        try
        {
            var json = await _http.GetStringAsync(DiscordGameDatabase.Url, ct).ConfigureAwait(false);
            var db = TryParse(json);
            if (db is not null && db.Count > 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_cacheFile)!);
                await File.WriteAllTextAsync(_cacheFile + ".tmp", json, ct).ConfigureAwait(false);
                File.Move(_cacheFile + ".tmp", _cacheFile, overwrite: true);
                return db;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
        }

        if (cached is not null)
            return TryParse(await File.ReadAllTextAsync(_cacheFile, ct).ConfigureAwait(false)) ?? DiscordGameDatabase.Empty;
        return DiscordGameDatabase.Empty;
    }

    private static DiscordGameDatabase? TryParse(string json)
    {
        try
        {
            return DiscordGameDatabase.Parse(json);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
