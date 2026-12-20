using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CDRP.Core.Detection;
using CDRP.Core.Models;
using CDRP.Core.Storage;

namespace CDRP.Core.Sources;

/// <summary>A visual novel on vndb.org.</summary>
public sealed record VndbEntry(string Id, string Title, string? ImageUrl, double ImageSexual);

/// <summary>
/// Client for the public VNDB API (https://api.vndb.org/kana). Used to name visual novels from
/// their window title and to get their cover. Answers, including "not found", are cached on disk.
/// </summary>
public sealed class VndbClient
{
    public const string Endpoint = "https://api.vndb.org/kana/vn";

    /// <summary>Minimum <see cref="TextUtil.Similarity"/> between window title and VNDB title.</summary>
    public const double MinSimilarity = 0.75;

    private readonly HttpClient _http;
    private readonly TimedCache<VndbEntry> _cache;

    public VndbClient(HttpClient http, TimedCache<VndbEntry> cache)
    {
        _http = http;
        _cache = cache;
    }

    /// <summary>The visual novel whose title best matches a window title, or null.</summary>
    public async Task<VndbEntry?> SearchByTitleAsync(string windowTitle, CancellationToken ct = default)
    {
        var candidates = TextUtil.TitleCandidates(windowTitle);
        if (candidates.Count == 0)
            return null;
        var key = "title:" + TextUtil.Fold(candidates[0]);
        if (_cache.TryGet(key, out var cached))
            return cached;

        VndbEntry? found = null;
        try
        {
            foreach (var query in candidates.Take(3))
            {
                var results = await QueryAsync(new object[] { "search", "=", query }, ct).ConfigureAwait(false);
                found = PickBest(query, results);
                if (found is not null)
                    break;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null; // transient: not cached
        }

        _cache.Set(key, found);
        return found;
    }

    /// <summary>Looks a visual novel up by id ("v17" or "17").</summary>
    public async Task<VndbEntry?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        id = id.Trim().ToLowerInvariant();
        if (!id.StartsWith('v'))
            id = "v" + id;
        var key = "id:" + id;
        if (_cache.TryGet(key, out var cached))
            return cached;
        try
        {
            var results = await QueryAsync(new object[] { "id", "=", id }, ct).ConfigureAwait(false);
            var entry = results.FirstOrDefault()?.ToEntry();
            _cache.Set(key, entry);
            return entry;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    public static string Page(string id) => "https://vndb.org/" + id;

    /// <summary>
    /// Converts an entry to a game. The cover is left out when it is flagged as suggestive
    /// or explicit (VNDB sexual rating &gt; 0.5) and <paramref name="hideSuggestive"/> is set.
    /// </summary>
    public static DetectedGame ToGame(VndbEntry entry, bool hideSuggestive) => new()
    {
        Id = "vndb:" + entry.Id,
        Name = entry.Title,
        Source = GameSource.Vndb,
        ImageKey = CoverFor(entry, hideSuggestive),
        Url = Page(entry.Id),
        UrlLabel = "View on VNDB",
    };

    public static string? CoverFor(VndbEntry entry, bool hideSuggestive) =>
        hideSuggestive && entry.ImageSexual > 0.5 ? null : entry.ImageUrl;

    internal static VndbEntry? PickBest(string query, IReadOnlyList<VnResult> results)
    {
        VnResult? best = null;
        var bestScore = 0.0;
        foreach (var r in results)
        {
            var score = r.AllTitles().Max(t => TextUtil.Similarity(query, t));
            if (score > bestScore)
            {
                best = r;
                bestScore = score;
            }
        }
        return bestScore >= MinSimilarity ? best?.ToEntry() : null;
    }

    private async Task<IReadOnlyList<VnResult>> QueryAsync(object[] filters, CancellationToken ct)
    {
        var body = new
        {
            filters,
            fields = "title,alttitle,titles.title,titles.latin,image.url,image.sexual",
            results = 5,
        };
        using var res = await _http.PostAsJsonAsync(Endpoint, body, ct).ConfigureAwait(false);
        if (res.StatusCode == HttpStatusCode.TooManyRequests)
            throw new HttpRequestException("VNDB rate limit reached");
        res.EnsureSuccessStatusCode();
        var page = await res.Content.ReadFromJsonAsync<VnPage>(cancellationToken: ct).ConfigureAwait(false);
        return page?.Results ?? new List<VnResult>();
    }

    internal sealed class VnPage
    {
        [JsonPropertyName("results")] public List<VnResult>? Results { get; set; }
    }

    internal sealed class VnResult
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("alttitle")] public string? AltTitle { get; set; }
        [JsonPropertyName("titles")] public List<VnTitle>? Titles { get; set; }
        [JsonPropertyName("image")] public VnImage? Image { get; set; }

        public IEnumerable<string> AllTitles()
        {
            yield return Title;
            if (!string.IsNullOrEmpty(AltTitle))
                yield return AltTitle;
            foreach (var t in Titles ?? Enumerable.Empty<VnTitle>())
            {
                if (!string.IsNullOrEmpty(t.Title))
                    yield return t.Title;
                if (!string.IsNullOrEmpty(t.Latin))
                    yield return t.Latin;
            }
        }

        public VndbEntry ToEntry() => new(Id, Title, Image?.Url, Image?.Sexual ?? 0);
    }

    internal sealed class VnTitle
    {
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("latin")] public string? Latin { get; set; }
    }

    internal sealed class VnImage
    {
        [JsonPropertyName("url")] public string? Url { get; set; }
        [JsonPropertyName("sexual")] public double Sexual { get; set; }
    }
}
