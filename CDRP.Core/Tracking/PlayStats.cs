using CDRP.Core.Models;
using CDRP.Core.Storage;

namespace CDRP.Core.Tracking;

/// <summary>Total play time of one game across all sessions.</summary>
public sealed class GameStats
{
    public string Name { get; set; } = "";
    public double TotalSeconds { get; set; }
    public int Sessions { get; set; }
    public DateTimeOffset LastPlayed { get; set; }

    public TimeSpan Total => TimeSpan.FromSeconds(TotalSeconds);
}

/// <summary>Lifetime play time per game, stored in stats.json.</summary>
public sealed class PlayStats
{
    private readonly string? _path;
    private readonly object _lock = new();
    private readonly Dictionary<string, GameStats> _games;
    private bool _dirty;

    public PlayStats(string? path)
    {
        _path = path;
        _games = (path is null ? null : JsonFile.TryLoad<Dictionary<string, GameStats>>(path))
                 ?? new Dictionary<string, GameStats>();
    }

    public void AddPlayTime(DetectedGame game, TimeSpan amount, DateTimeOffset now)
    {
        lock (_lock)
        {
            var s = GetOrCreate(game);
            s.TotalSeconds += amount.TotalSeconds;
            s.LastPlayed = now;
            _dirty = true;
        }
    }

    public void AddSession(DetectedGame game)
    {
        lock (_lock)
        {
            GetOrCreate(game).Sessions++;
            _dirty = true;
        }
    }

    public TimeSpan TotalFor(string gameId)
    {
        lock (_lock)
            return _games.TryGetValue(gameId, out var s) ? s.Total : TimeSpan.Zero;
    }

    /// <summary>All games, most played first.</summary>
    public IReadOnlyList<KeyValuePair<string, GameStats>> All()
    {
        lock (_lock)
            return _games.OrderByDescending(g => g.Value.TotalSeconds).ToList();
    }

    public void Flush()
    {
        if (_path is null)
            return;
        Dictionary<string, GameStats> copy;
        lock (_lock)
        {
            if (!_dirty)
                return;
            copy = _games.ToDictionary(g => g.Key, g => g.Value);
            _dirty = false;
        }
        try
        {
            JsonFile.Save(_path, copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (_lock)
                _dirty = true;
        }
    }

    private GameStats GetOrCreate(DetectedGame game)
    {
        if (!_games.TryGetValue(game.Id, out var s))
            _games[game.Id] = s = new GameStats();
        s.Name = game.Name;
        return s;
    }
}
