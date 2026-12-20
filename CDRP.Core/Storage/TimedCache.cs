namespace CDRP.Core.Storage;

/// <summary>
/// A small string-keyed cache persisted as JSON. Entries expire after a time-to-live that
/// can differ for hits and misses (a miss is stored as a null value).
/// </summary>
public sealed class TimedCache<T> where T : class
{
    private readonly string? _path;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _lock = new();
    private Dictionary<string, Entry> _entries;
    private bool _dirty;

    public sealed class Entry
    {
        public T? Value { get; set; }
        public DateTimeOffset StoredAt { get; set; }
    }

    public TimedCache(string? path, Func<DateTimeOffset>? clock = null)
    {
        _path = path;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _entries = (path is null ? null : JsonFile.TryLoad<Dictionary<string, Entry>>(path))
                   ?? new Dictionary<string, Entry>();
    }

    public TimeSpan HitTtl { get; init; } = TimeSpan.FromDays(30);
    public TimeSpan MissTtl { get; init; } = TimeSpan.FromDays(1);

    /// <summary>True when a fresh entry exists; <paramref name="value"/> is null for a cached miss.</summary>
    public bool TryGet(string key, out T? value)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var e))
            {
                var ttl = e.Value is null ? MissTtl : HitTtl;
                if (_clock() - e.StoredAt < ttl)
                {
                    value = e.Value;
                    return true;
                }
            }
        }
        value = null;
        return false;
    }

    public void Set(string key, T? value)
    {
        lock (_lock)
        {
            _entries[key] = new Entry { Value = value, StoredAt = _clock() };
            _dirty = true;
        }
    }

    /// <summary>Writes the cache to disk if it changed. Errors are ignored: it is only a cache.</summary>
    public void Flush()
    {
        if (_path is null)
            return;
        Dictionary<string, Entry> copy;
        lock (_lock)
        {
            if (!_dirty)
                return;
            copy = new Dictionary<string, Entry>(_entries);
            _dirty = false;
        }
        try
        {
            JsonFile.Save(_path, copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
