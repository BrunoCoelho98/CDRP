using CDRP.Core.Sources;

namespace CDRP.Tests;

public class DiscordGameDatabaseTests
{
    private const string Json = """
    [
      { "id": "1", "name": "Alpha", "icon_hash": "abc",
        "executables": [ { "is_launcher": false, "name": "alpha.exe", "os": "win32" },
                         { "is_launcher": false, "name": "alpha", "os": "linux" } ] },
      { "id": "2", "name": "Beta", "executables": [ { "is_launcher": false, "name": "beta/game.exe", "os": "win32" } ] },
      { "id": "3", "name": "Gamma", "executables": [ { "is_launcher": false, "name": "gamma/game.exe", "os": "win32" } ] },
      { "id": "4", "name": "Generic A", "executables": [ { "is_launcher": false, "name": "start.exe", "os": "win32" } ] },
      { "id": "5", "name": "Generic B", "executables": [ { "is_launcher": false, "name": "start.exe", "os": "win32" } ] },
      { "id": "6", "name": "Launcher", "executables": [ { "is_launcher": true, "name": "launcher.exe", "os": "win32" } ] },
      { "id": "7", "name": "Exact", "executables": [ { "is_launcher": false, "name": ">exact.exe", "os": "win32" } ] },
      { "id": "8", "name": "No executables" },
      { "name": "No id", "executables": [ { "name": "x.exe", "os": "win32" } ] }
    ]
    """;

    private readonly DiscordGameDatabase _db = DiscordGameDatabase.Parse(Json);

    [Fact]
    public void Counts_only_usable_entries() => Assert.Equal(6, _db.Count);

    [Theory]
    [InlineData(@"C:\Games\Alpha\Alpha.exe", "Alpha")]
    [InlineData(@"D:\stuff\Beta\Game.exe", "Beta")]
    [InlineData(@"D:\stuff\Gamma\game.exe", "Gamma")]
    [InlineData(@"D:\stuff\Delta\game.exe", null)]       // folder does not match any pattern
    [InlineData(@"C:\x\start.exe", null)]                 // two games share it: ambiguous
    [InlineData(@"C:\x\launcher.exe", null)]              // launchers are not games
    [InlineData(@"C:\any\where\exact.exe", "Exact")]
    [InlineData(null, null)]
    public void Finds_game_by_executable(string? path, string? expected) =>
        Assert.Equal(expected, _db.FindByExecutable(path)?.Name);

    [Fact]
    public void Icon_url_uses_discord_cdn()
    {
        var alpha = _db.FindByExecutable(@"C:\Alpha.exe")!;
        Assert.Equal("https://cdn.discordapp.com/app-icons/1/abc.png?size=512", DiscordGameDatabase.IconUrl(alpha));
        Assert.Null(DiscordGameDatabase.IconUrl(_db.FindByExecutable(@"C:\beta\game.exe")!));
    }

    [Fact]
    public async Task Loader_uses_fresh_cache_without_network_and_falls_back_to_stale_cache()
    {
        using var tmp = new TempDir();
        var cache = tmp.File("cache/discord.json", Json);
        var http = new FakeHttp((_, _) => FakeHttp.Status(System.Net.HttpStatusCode.ServiceUnavailable));
        var loader = new DiscordGameDatabaseLoader(new HttpClient(http), cache);

        Assert.Equal(6, (await loader.LoadAsync()).Count);
        Assert.Empty(http.Requests);

        // Forced refresh fails → stale cache is still used.
        Assert.Equal(6, (await loader.LoadAsync(forceRefresh: true)).Count);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Loader_downloads_and_caches_when_no_cache()
    {
        using var tmp = new TempDir();
        var cache = Path.Combine(tmp.Path, "cache", "discord.json");
        var http = new FakeHttp((_, _) => FakeHttp.Json(Json));
        var db = await new DiscordGameDatabaseLoader(new HttpClient(http), cache).LoadAsync();
        Assert.Equal(6, db.Count);
        Assert.True(File.Exists(cache));
        Assert.Equal(DiscordGameDatabase.Url, http.Requests.Single().Url);
    }
}

public class DiscordAssetCatalogTests
{
    [Fact]
    public void Preview_url_for_assets_and_urls()
    {
        var c = DiscordAssetCatalog.Parse("123", """[{ "id": "555", "type": 1, "name": "umineko_logo" }, { "bad": true }]""");
        Assert.Equal("https://cdn.discordapp.com/app-assets/123/555.png", c.PreviewUrl("Umineko_Logo"));
        Assert.Equal("https://x/y.png", c.PreviewUrl("https://x/y.png"));
        Assert.Null(c.PreviewUrl("unknown"));
        Assert.Equal(new[] { "umineko_logo" }, c.Names);
    }
}
