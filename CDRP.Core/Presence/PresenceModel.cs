namespace CDRP.Core.Presence;

/// <summary>What to show on Discord, independent of the Discord library.</summary>
public sealed record PresenceModel
{
    public required string Details { get; init; }
    public string? State { get; init; }
    public required string LargeImageKey { get; init; }
    public string? LargeImageText { get; init; }
    public string? SmallImageKey { get; init; }
    public string? SmallImageText { get; init; }

    /// <summary>Start of Discord's "elapsed" timer, or null for no timer.</summary>
    public DateTimeOffset? Start { get; init; }

    public string? ButtonLabel { get; init; }
    public string? ButtonUrl { get; init; }
}
