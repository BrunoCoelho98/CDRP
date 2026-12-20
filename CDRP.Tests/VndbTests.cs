using System.Net;
using CDRP.Core.Detection;
using CDRP.Core.Sources;
using CDRP.Core.Storage;

namespace CDRP.Tests;

public class VndbTests
{
    private const string SummerPockets = """
    { "results": [
        { "id": "v20424", "title": "Summer Pockets", "alttitle": "サマーポケッツ",
          "titles": [ { "title": "Summer Pockets", "latin": null } ],
          "image": { "url": "https://t.vndb.org/cv/00/000.jpg", "sexual": 0 } },
        { "id": "v99999", "title": "Summer Pockets Reflection Blue", "alttitle": null, "titles": [],
          "image": { "url": "https://t.vndb.org/cv/11/111.jpg", "sexual": 0 } }
      ], "more": false }
    """;

    private static (VndbClient Client, FakeHttp Http) Create(Func<string?, HttpResponseMessage> respond)
    {
        var http = new FakeHttp((_, body) => respond(body));
        return (new VndbClient(new HttpClient(http), new TimedCache<VndbEntry>(null)), http);
    }

    [Fact]
    public async Task Search_picks_the_closest_title_and_caches_it()
    {
        var (client, http) = Create(_ => FakeHttp.Json(SummerPockets));

        var entry = await client.SearchByTitleAsync("Summer Pockets [v1.0]");
        Assert.Equal("v20424", entry?.Id);
        Assert.Contains("\"search\"", http.Requests[0].Body);
        Assert.Contains("Summer Pockets", http.Requests[0].Body);

        await client.SearchByTitleAsync("Summer Pockets [v1.0]");
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Search_rejects_unrelated_results_and_tries_the_shorter_title()
    {
        var (client, http) = Create(_ => FakeHttp.Json(
            """{ "results": [ { "id": "v1", "title": "Something Else", "image": null } ] }"""));

        Assert.Null(await client.SearchByTitleAsync("Summer Pockets - Chapter 3"));
        Assert.Equal(2, http.Requests.Count); // full title, then "Summer Pockets"
    }

    [Fact]
    public async Task Japanese_window_title_matches_the_original_title()
    {
        var (client, _) = Create(_ => FakeHttp.Json(SummerPockets));
        Assert.Equal("v20424", (await client.SearchByTitleAsync("サマーポケッツ"))?.Id);
    }

    [Fact]
    public async Task Network_errors_are_not_cached()
    {
        var fail = true;
        var (client, http) = Create(_ => fail ? FakeHttp.Status(HttpStatusCode.TooManyRequests) : FakeHttp.Json(SummerPockets));
        Assert.Null(await client.SearchByTitleAsync("Summer Pockets"));
        fail = false;
        Assert.NotNull(await client.SearchByTitleAsync("Summer Pockets"));
    }

    [Fact]
    public async Task GetById_normalises_id()
    {
        var (client, http) = Create(_ => FakeHttp.Json(SummerPockets));
        Assert.Equal("v20424", (await client.GetByIdAsync("20424"))?.Id);
        Assert.Contains("\"v20424\"", http.Requests[0].Body);
    }

    [Fact]
    public void Suggestive_covers_are_hidden_when_requested()
    {
        var entry = new VndbEntry("v1", "X", "https://t.vndb.org/cv/1.jpg", 1.5);
        Assert.Null(VndbClient.ToGame(entry, hideSuggestive: true).ImageKey);
        Assert.Equal(entry.ImageUrl, VndbClient.ToGame(entry, hideSuggestive: false).ImageKey);
        Assert.Equal("https://vndb.org/v1", VndbClient.ToGame(entry, true).Url);
    }

    [Theory]
    [InlineData("SiglusEngine_SteamEN", true)]
    [InlineData("onscripter-ru", true)]
    [InlineData("krkrz", true)]
    [InlineData("notepad", false)]
    public void Engine_detection_by_process_name(string process, bool expected) =>
        Assert.Equal(expected, new VisualNovelEngineDetector(_ => Array.Empty<string>()).IsVisualNovel(process, @"C:\x\a.exe"));

    [Theory]
    [InlineData(new[] { "game.exe", "data.xp3" }, true)]
    [InlineData(new[] { "game.exe", "Scene.pck", "Gameexe.dat" }, true)]
    [InlineData(new[] { "game.exe", "renpy", "game", "lib" }, true)]
    [InlineData(new[] { "game.exe", "game", "UnityPlayer.dll" }, false)]
    public void Engine_detection_by_files(string[] files, bool expected)
    {
        var detector = new VisualNovelEngineDetector(dir => files.Select(f => Path.Combine(dir, f)));
        Assert.Equal(expected, detector.IsVisualNovel("MyVisualNovel", Path.Combine("games", "vn", "game.exe")));
    }
}
