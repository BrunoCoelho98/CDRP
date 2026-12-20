using CDRP.Core.Models;
using CDRP.Core.Sources;
using CDRP.Core.Storage;

namespace CDRP.Tests;

public class CustomGameSourceTests
{
    [Fact]
    public void Bundled_games_json_loads_and_matches_the_original_games()
    {
        var entries = JsonFile.Load<List<CustomGameEntry>>("games.json")!;
        var source = new CustomGameSource(entries);
        Assert.Equal(entries.Count, source.Count);

        // The Umineko window title carries a translation patch version; it must still match.
        var umineko = source.Match(W.Window("Umineko no Naku Koro ni ~Rondó da Bruxa e Investigação~ (8.2b r3978)", "onscripter-ru"));
        Assert.Equal("Umineko no Naku Koro ni", umineko?.Name);
        Assert.Equal("Summer Pockets", source.Match(W.Window("Summer Pockets", "SiglusEngine_SteamEN"))?.Name);
    }

    [Fact]
    public void Legacy_file_with_trailing_commas_and_pascal_case_still_loads()
    {
        var json = """
        [
          { "Name": "Example", "ProcessName": "example.exe", "WindowTitle": "Example Game - Playing", "Icon": "example_icon", },
        ]
        """;
        var entry = Assert.Single(JsonFile.Deserialize<List<CustomGameEntry>>(json)!);
        Assert.Equal("Example", entry.Name);
        Assert.Equal(TitleMatchMode.Contains, entry.TitleMatch);
        Assert.NotNull(new CustomGameSource(new[] { entry }).Match(W.Window("Example Game - Playing", "Example")));
    }

    [Theory]
    [InlineData(TitleMatchMode.Contains, "Pockets", "Summer Pockets [v1.2]", true)]
    [InlineData(TitleMatchMode.Exact, "Summer Pockets", "summer pockets", true)]
    [InlineData(TitleMatchMode.Exact, "Summer Pockets", "Summer Pockets [v1.2]", false)]
    [InlineData(TitleMatchMode.StartsWith, "Summer", "Summer Pockets", true)]
    [InlineData(TitleMatchMode.StartsWith, "Pockets", "Summer Pockets", false)]
    [InlineData(TitleMatchMode.Regex, @"^Summer .+ \d+$", "Summer Pockets 2", true)]
    [InlineData(TitleMatchMode.Regex, @"^Summer .+ \d+$", "Summer Pockets", false)]
    public void Title_match_modes(TitleMatchMode mode, string pattern, string title, bool expected)
    {
        var source = new CustomGameSource(new[] { new CustomGameEntry { Name = "G", WindowTitle = pattern, TitleMatch = mode } });
        Assert.Equal(expected, source.Match(W.Window(title, "anything")) is not null);
    }

    [Fact]
    public void Process_only_entry_matches_any_title_and_ignores_exe_and_case()
    {
        var source = new CustomGameSource(new[] { new CustomGameEntry { Name = "G", ProcessName = "Game.EXE" } });
        Assert.NotNull(source.Match(W.Window("Loading...", "game")));
        Assert.Null(source.Match(W.Window("Loading...", "othergame")));
    }

    [Fact]
    public void Both_process_and_title_must_match_when_given()
    {
        var source = new CustomGameSource(new[] { new CustomGameEntry { Name = "G", ProcessName = "game", WindowTitle = "Foo" } });
        Assert.Null(source.Match(W.Window("Foo", "notepad")));
        Assert.Null(source.Match(W.Window("Bar", "game")));
        Assert.NotNull(source.Match(W.Window("Foo", "game")));
    }

    [Fact]
    public void Invalid_or_empty_entries_are_skipped()
    {
        var source = new CustomGameSource(new[]
        {
            new CustomGameEntry { Name = "no matcher" },
            new CustomGameEntry { Name = "", ProcessName = "x" },
            new CustomGameEntry { Name = "bad regex", WindowTitle = "(", TitleMatch = TitleMatchMode.Regex },
            new CustomGameEntry { Name = "ok", ProcessName = "x" },
        });
        Assert.Equal(1, source.Count);
    }
}
