using System.Net.Http.Json;
using System.Text.Json;
using CDRP.Core.Storage;

namespace CDRP.Core.Sources;

/// <summary>
/// Finds a cover image URL for a Steam app: the portrait library art when it exists,
/// otherwise the store header image. Results are cached on disk.
/// </summary>
public sealed class SteamCoverResolver
{
    private readonly HttpClient _http;
    private readonly TimedCache<string> _cache;

    public SteamCoverResolver(HttpClient http, TimedCache<string> cache)
    {
        _http = http;
        _cache = cache;
    }

    public static string PortraitUrl(int appId) => $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg";
    public static string HeaderUrl(int appId) => $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg";

    public async Task<string?> GetCoverAsync(int appId, CancellationToken ct = default)
    {
        var key = "steam:" + appId;
        if (_cache.TryGet(key, out var cached))
            return cached;

        try
        {
            string? cover = null;
            if (await ExistsAsync(PortraitUrl(appId), ct).ConfigureAwait(false))
                cover = PortraitUrl(appId);
            else
                cover = await StoreHeaderAsync(appId, ct).ConfigureAwait(false);

            _cache.Set(key, cover);
            return cover;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Offline or Steam unavailable: do not cache, try again next time.
            return null;
        }
    }

    private async Task<bool> ExistsAsync(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Head, url);
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        return res.IsSuccessStatusCode;
    }

    private async Task<string?> StoreHeaderAsync(int appId, CancellationToken ct)
    {
        var url = $"https://store.steampowered.com/api/appdetails?appids={appId}&filters=basic";
        using var doc = await _http.GetFromJsonAsync<JsonDocument>(url, ct).ConfigureAwait(false);
        if (doc is not null
            && doc.RootElement.TryGetProperty(appId.ToString(), out var app)
            && app.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True
            && app.TryGetProperty("data", out var data)
            && data.TryGetProperty("header_image", out var header)
            && header.ValueKind == JsonValueKind.String)
        {
            return header.GetString();
        }
        return null;
    }
}
