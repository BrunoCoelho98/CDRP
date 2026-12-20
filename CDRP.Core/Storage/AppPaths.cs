namespace CDRP.Core.Storage;

/// <summary>Where CDRP keeps its files.</summary>
public sealed class AppPaths
{
    public AppPaths(string root)
    {
        Root = root;
    }

    /// <summary>%AppData%\CDRP</summary>
    public static AppPaths Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CDRP"));

    public string Root { get; }
    public string Settings => Path.Combine(Root, "settings.json");
    public string Games => Path.Combine(Root, "games.json");
    public string Stats => Path.Combine(Root, "stats.json");
    public string CacheDir => Path.Combine(Root, "cache");
    public string DiscordDatabaseCache => Path.Combine(CacheDir, "discord_detectable.json");
    public string VndbCache => Path.Combine(CacheDir, "vndb.json");
    public string CoverCache => Path.Combine(CacheDir, "covers.json");
    public string Log => Path.Combine(Root, "cdrp.log");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(CacheDir);
    }
}
