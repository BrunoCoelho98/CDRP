namespace CDRP.Core.Models;

/// <summary>Where a game's identity came from.</summary>
public enum GameSource
{
    /// <summary>An entry in the user's games.json.</summary>
    Custom,
    /// <summary>The local Steam library (appmanifest files).</summary>
    Steam,
    /// <summary>Discord's public list of detectable games.</summary>
    DiscordDatabase,
    /// <summary>The Visual Novel Database (vndb.org).</summary>
    Vndb,
}

/// <summary>A game that was recognised in a window.</summary>
public sealed record DetectedGame
{
    /// <summary>Stable id, unique per game ("steam:1135690", "vndb:v21", "custom:summer pockets"...).</summary>
    public required string Id { get; init; }

    /// <summary>Display name.</summary>
    public required string Name { get; init; }

    public required GameSource Source { get; init; }

    /// <summary>Discord asset key or https URL of the cover/icon. Null when none is known.</summary>
    public string? ImageKey { get; init; }

    /// <summary>A page about the game (store page, VNDB entry...), shown as a button on Discord.</summary>
    public string? Url { get; init; }

    /// <summary>Label of the button that opens <see cref="Url"/>.</summary>
    public string? UrlLabel { get; init; }
}

/// <summary>The game chosen in a scan and the window it was found in.</summary>
public sealed record DetectionResult(DetectedGame Game, WindowSnapshot Window, bool IsFocused);
