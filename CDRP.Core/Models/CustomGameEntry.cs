using System.Text.Json.Serialization;

namespace CDRP.Core.Models;

/// <summary>How <see cref="CustomGameEntry.WindowTitle"/> is compared with a window title.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TitleMatchMode
{
    /// <summary>The window title contains the text (case-insensitive). Default.</summary>
    Contains,
    /// <summary>The window title is exactly the text (case-insensitive).</summary>
    Exact,
    /// <summary>The window title starts with the text (case-insensitive).</summary>
    StartsWith,
    /// <summary>The text is a .NET regular expression (case-insensitive).</summary>
    Regex,
}

/// <summary>
/// One game in games.json. At least one of <see cref="ProcessName"/> and
/// <see cref="WindowTitle"/> must be set; when both are set, both must match.
/// </summary>
public sealed class CustomGameEntry
{
    /// <summary>Name shown on Discord.</summary>
    public string Name { get; set; } = "";

    /// <summary>Process name, with or without ".exe" (case-insensitive).</summary>
    public string? ProcessName { get; set; }

    /// <summary>Text matched against the window title, see <see cref="TitleMatch"/>.</summary>
    public string? WindowTitle { get; set; }

    public TitleMatchMode TitleMatch { get; set; } = TitleMatchMode.Contains;

    /// <summary>
    /// Discord asset key (uploaded to your Discord application) or a direct https image URL.
    /// When empty, CDRP tries to find a cover on Steam or VNDB.
    /// </summary>
    public string? Icon { get; set; }

    /// <summary>Optional VNDB id ("v12345"), used to fetch the cover and link the VNDB page.</summary>
    public string? VndbId { get; set; }

    /// <summary>Optional Steam app id, used to fetch the cover and link the store page.</summary>
    public int? SteamAppId { get; set; }

    /// <summary>Optional link shown as a button on Discord.</summary>
    public string? Url { get; set; }
}
