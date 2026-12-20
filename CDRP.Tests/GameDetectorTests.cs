using CDRP.Core.Detection;
using CDRP.Core.Models;
using CDRP.Core.Sources;
using CDRP.Core.Storage;

namespace CDRP.Tests;

public class GameDetectorTests
{
    private static GameDetector Detector(params CustomGameEntry[] custom) =>
        new(new VisualNovelEngineDetector(_ => Array.Empty<string>()))
        {
            Custom = new CustomGameSource(custom),
            Options = new DetectorOptions { IgnoredProcesses = new HashSet<string> { "chrome" } },
        };

    [Fact]
    public async Task Prefers_the_focused_window()
    {
        var d = Detector(
            new CustomGameEntry { Name = "Background", ProcessName = "bg" },
            new CustomGameEntry { Name = "Focused", ProcessName = "fg" });

        var r = await d.DetectAsync(new[]
        {
            W.Window("Background game", "bg", pid: 1),
            W.Window("Focused game", "fg", pid: 2, foreground: true),
        });
        Assert.Equal("Focused", r?.Game.Name);
        Assert.True(r!.IsFocused);
    }

    [Fact]
    public async Task Game_in_background_is_detected_but_not_focused()
    {
        var d = Detector(new CustomGameEntry { Name = "G", ProcessName = "game" });
        var r = await d.DetectAsync(new[]
        {
            W.Window("Notepad", "notepad", pid: 1, foreground: true),
            W.Window("G", "game", pid: 2),
        });
        Assert.Equal("G", r?.Game.Name);
        Assert.False(r!.IsFocused);
    }

    [Fact]
    public async Task Ignored_processes_are_skipped()
    {
        var d = Detector(new CustomGameEntry { Name = "G", WindowTitle = "Summer Pockets" });
        Assert.Null(await d.DetectAsync(new[] { W.Window("Summer Pockets - YouTube", "chrome", foreground: true) }));
    }

    [Fact]
    public async Task Falls_through_custom_then_steam_then_discord()
    {
        using var tmp = new TempDir();
        tmp.File("steamapps/appmanifest_10.acf", "\"appid\" \"10\"\n\"name\" \"Steam Game\"\n\"installdir\" \"sg\"");
        var d = Detector();
        d.Steam = SteamLibrary.Load(Array.Empty<string>(), new[] { tmp.Path });
        d.Discord = DiscordGameDatabase.Parse("""[{ "id": "9", "name": "Discord Game", "executables": [{ "name": "dg.exe", "os": "win32" }] }]""");

        var steamExe = Path.Combine(tmp.Path, "steamapps", "common", "sg", "game.exe");
        var steam = await d.DetectAsync(new[] { W.Window("x", "game", steamExe, foreground: true) });
        Assert.Equal(("steam:10", GameSource.Steam), (steam!.Game.Id, steam.Game.Source));
        Assert.Equal("https://store.steampowered.com/app/10", steam.Game.Url);

        var discord = await d.DetectAsync(new[] { W.Window("x", "dg", @"C:\Games\dg.exe", foreground: true) });
        Assert.Equal("Discord Game", discord?.Game.Name);

        d.Options = d.Options with { UseDiscordDatabase = false };
        Assert.Null(await d.DetectAsync(new[] { W.Window("x", "dg", @"C:\Games\dg.exe", foreground: true) }));
    }

    [Fact]
    public async Task Visual_novel_engine_is_looked_up_on_vndb_once_per_process()
    {
        var http = new FakeHttp((_, _) => FakeHttp.Json(
            """{ "results": [ { "id": "v5", "title": "Little Busters!", "image": { "url": "https://t.vndb.org/cv/5.jpg", "sexual": 0 } } ] }"""));
        var d = Detector();
        d.Vndb = new VndbClient(new HttpClient(http), new TimedCache<VndbEntry>(null));

        var r = await d.DetectAsync(new[] { W.Window("Little Busters! [v1.0]", "RealLive", @"C:\LB\RealLive.exe", pid: 7, foreground: true) });
        Assert.Equal(("vndb:v5", "https://t.vndb.org/cv/5.jpg"), (r!.Game.Id, r.Game.ImageKey));

        // Title changes inside the game do not trigger new lookups.
        await d.DetectAsync(new[] { W.Window("Little Busters! - Refrain", "RealLive", @"C:\LB\RealLive.exe", pid: 7, foreground: true) });
        Assert.Single(http.Requests);

        // A non-VN process is never sent to VNDB.
        Assert.Null(await d.DetectAsync(new[] { W.Window("Untitled - Notepad", "notepad", @"C:\Windows\notepad.exe", pid: 8) }));
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Custom_entry_without_icon_gets_cover_from_vndb_id()
    {
        var http = new FakeHttp((_, _) => FakeHttp.Json(
            """{ "results": [ { "id": "v20424", "title": "Summer Pockets", "image": { "url": "https://t.vndb.org/cv/sp.jpg", "sexual": 0 } } ] }"""));
        var d = Detector(new CustomGameEntry { Name = "SP", ProcessName = "sp", VndbId = "v20424" });
        d.Vndb = new VndbClient(new HttpClient(http), new TimedCache<VndbEntry>(null));

        var game = (await d.DetectAsync(new[] { W.Window("x", "sp", foreground: true) }))!.Game;
        Assert.Equal("SP", game.Name);
        Assert.Equal("https://t.vndb.org/cv/sp.jpg", game.ImageKey);
        Assert.Equal("https://vndb.org/v20424", game.Url);
    }

    [Fact]
    public async Task Custom_entry_with_icon_is_used_as_is()
    {
        var d = Detector(new CustomGameEntry { Name = "G", ProcessName = "g", Icon = "my_asset" });
        var game = (await d.DetectAsync(new[] { W.Window("x", "g", foreground: true) }))!.Game;
        Assert.Equal(("custom:g", "my_asset", GameSource.Custom), (game.Id, game.ImageKey, game.Source));
    }
}
