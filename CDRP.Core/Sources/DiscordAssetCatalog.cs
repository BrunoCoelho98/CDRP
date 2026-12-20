using System.Text.Json;

namespace CDRP.Core.Sources;

/// <summary>An image uploaded to a Discord application's Rich Presence assets.</summary>
public sealed record DiscordAsset(string Id, string Name);

/// <summary>
/// The Rich Presence images uploaded to a Discord application. Used to preview a games.json
/// "icon" key and to offer the uploaded names when adding a game.
/// </summary>
public sealed class DiscordAssetCatalog
{
    private readonly Dictionary<string, DiscordAsset> _byName;

    private DiscordAssetCatalog(string applicationId, IEnumerable<DiscordAsset> assets)
    {
        ApplicationId = applicationId;
        _byName = assets.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    public string ApplicationId { get; }

    public IEnumerable<string> Names => _byName.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

    public static DiscordAssetCatalog Empty(string applicationId) => new(applicationId, Array.Empty<DiscordAsset>());

    public static string ListUrl(string applicationId) => $"https://discord.com/api/v9/oauth2/applications/{applicationId}/assets";

    public static DiscordAssetCatalog Parse(string applicationId, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var assets = new List<DiscordAsset>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in doc.RootElement.EnumerateArray())
            {
                if (a.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                    && a.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                    assets.Add(new DiscordAsset(id.GetString()!, name.GetString()!));
            }
        }
        return new DiscordAssetCatalog(applicationId, assets);
    }

    public static async Task<DiscordAssetCatalog> LoadAsync(HttpClient http, string applicationId, CancellationToken ct = default)
    {
        try
        {
            return Parse(applicationId, await http.GetStringAsync(ListUrl(applicationId), ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return Empty(applicationId);
        }
    }

    /// <summary>
    /// A URL that displays <paramref name="imageKey"/>: the key itself when it is a URL,
    /// the CDN address of the uploaded asset when it is an asset name, otherwise null.
    /// </summary>
    public string? PreviewUrl(string? imageKey)
    {
        if (string.IsNullOrWhiteSpace(imageKey))
            return null;
        if (imageKey.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || imageKey.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            return imageKey;
        return _byName.TryGetValue(imageKey, out var asset)
            ? $"https://cdn.discordapp.com/app-assets/{ApplicationId}/{asset.Id}.png"
            : null;
    }
}
