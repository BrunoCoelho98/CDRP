using CDRP.Core.Sources;

namespace CDRP.Tests;

public class SteamLibraryTests
{
    private const string LibraryFolders = """
    "libraryfolders"
    {
        "0"
        {
            "path"		"STEAMROOT"
            "apps" { "228980" "1" }
        }
        "1"
        {
            "path"		"OTHERLIB"
        }
    }
    """;

    private static string Manifest(int id, string name, string dir) => $$"""
    "AppState"
    {
        "appid"		"{{id}}"
        "name"		"{{name}}"
        "installdir"		"{{dir}}"
        "UserConfig" { "language" "english" }
    }
    """;

    [Fact]
    public void Finds_games_in_every_library_and_skips_tools()
    {
        using var tmp = new TempDir();
        var root = Path.Combine(tmp.Path, "Steam");
        var other = Path.Combine(tmp.Path, "Other Lib");
        // Windows paths in libraryfolders.vdf use escaped backslashes.
        tmp.File("Steam/steamapps/libraryfolders.vdf",
            LibraryFolders.Replace("STEAMROOT", root.Replace("\\", "\\\\")).Replace("OTHERLIB", other.Replace("\\", "\\\\")));
        tmp.File("Steam/steamapps/appmanifest_897220.acf", Manifest(897220, "Summer Pockets", "Summer Pockets"));
        tmp.File("Steam/steamapps/appmanifest_228980.acf", Manifest(228980, "Steamworks Common Redistributables", "Steamworks Shared"));
        tmp.File("Other Lib/steamapps/appmanifest_1158850.acf", Manifest(1158850, "The Great Ace Attorney Chronicles", "TGAAC"));

        var lib = SteamLibrary.Load(new[] { root });

        Assert.Equal(2, lib.Count);
        var exe = Path.Combine(root, "steamapps", "common", "Summer Pockets", "SiglusEngine_SteamEN.exe");
        Assert.Equal(897220, lib.FindByExecutable(exe)?.AppId);
        Assert.Equal("The Great Ace Attorney Chronicles",
            lib.FindByExecutable(Path.Combine(other, "steamapps", "common", "TGAAC", "bin", "TGAAC.exe"))?.Name);
        Assert.Null(lib.FindByExecutable(Path.Combine(root, "steamapps", "common", "Summer Pockets Extra", "x.exe")));
        Assert.Null(lib.FindByExecutable(Path.Combine(root, "steam.exe")));
    }

    [Fact]
    public void Matching_ignores_case_and_slash_direction()
    {
        using var tmp = new TempDir();
        tmp.File("steamapps/appmanifest_10.acf", Manifest(10, "Game", "My Game"));
        var lib = SteamLibrary.Load(Array.Empty<string>(), new[] { tmp.Path });
        var exe = (tmp.Path + "/STEAMAPPS/common/my game/game.exe").Replace('/', '\\');
        Assert.Equal(10, lib.FindByExecutable(exe)?.AppId);
    }

    [Fact]
    public void Vdf_unescapes_windows_paths()
    {
        var pairs = Vdf.Pairs("\"path\"\t\t\"D:\\\\SteamLibrary\"").ToList();
        Assert.Equal(@"D:\SteamLibrary", Assert.Single(pairs).Value);
    }

    [Fact]
    public void Missing_steam_folder_gives_empty_library() =>
        Assert.Equal(0, SteamLibrary.Load(new[] { "/does/not/exist" }).Count);
}
