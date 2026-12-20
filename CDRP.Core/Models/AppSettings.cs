namespace CDRP.Core.Models;

/// <summary>User settings, stored in %AppData%\CDRP\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>The CDRP Discord application. Can be replaced by your own application id.</summary>
    public const string DefaultDiscordClientId = "1267241699982315530";

    public string DiscordClientId { get; set; } = DefaultDiscordClientId;

    /// <summary>Seconds between window scans.</summary>
    public int PollIntervalSeconds { get; set; } = 5;

    /// <summary>How long a game may disappear (loading screens, restarts) before its session ends.</summary>
    public int SessionGraceSeconds { get; set; } = 20;

    /// <summary>Recognise games installed through Steam.</summary>
    public bool UseSteamLibrary { get; set; } = true;

    /// <summary>Recognise games listed in Discord's database of detectable games.</summary>
    public bool UseDiscordDatabase { get; set; } = true;

    /// <summary>Look visual novels up on vndb.org (only for processes that run a visual novel engine).</summary>
    public bool UseVndb { get; set; } = true;

    /// <summary>Do not use VNDB covers flagged as suggestive or explicit.</summary>
    public bool HideSuggestiveCovers { get; set; } = true;

    /// <summary>Show a button on Discord linking to the game's store/VNDB page.</summary>
    public bool ShowButtons { get; set; } = true;

    /// <summary>Show "Paused" on Discord while the game window is not focused.</summary>
    public bool ShowPausedState { get; set; } = true;

    public bool MinimizeToTray { get; set; } = true;

    public bool StartMinimized { get; set; }

    /// <summary>Additional Steam library folders, for libraries Steam itself does not list.</summary>
    public List<string> ExtraSteamLibraries { get; set; } = new();

    /// <summary>Processes that are never treated as games (names without ".exe").</summary>
    public List<string> IgnoredProcesses { get; set; } = DefaultIgnoredProcesses.ToList();

    public static readonly IReadOnlyList<string> DefaultIgnoredProcesses = new[]
    {
        "explorer", "cdrp", "discord", "discordptb", "discordcanary", "steam", "steamwebhelper",
        "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "code", "devenv",
        "java", "javaw", "python", "pythonw", "electron", "nw", "wallpaper32", "wallpaper64",
        "obs64", "obs32", "textractor", "applicationframehost", "systemsettings", "taskmgr",
    };
}
