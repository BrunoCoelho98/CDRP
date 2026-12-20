using System.Collections.Concurrent;

namespace CDRP.Core.Detection;

/// <summary>
/// Tells whether a process runs a visual novel engine (KiriKiri, Siglus, Ren'Py, ONScripter...),
/// from its process name or from the engine's data files next to the executable. Only such
/// processes are looked up on VNDB, so ordinary programs are never sent there.
/// </summary>
public sealed class VisualNovelEngineDetector
{
    private static readonly string[] ProcessPrefixes =
    {
        "siglusengine", "reallive", "onscripter", "nscripter", "krkr", "tvpwin", "kirikiri", "advhd",
        "malie", "cmvs", "majiro", "rugp", "ethornell", "yu-ris", "yuris", "livemaker", "artemis", "bgi",
        "renpy", "nekosdk", "softpal", "qlie", "entis", "fvp", "yukascript",
    };

    private static readonly string[] MarkerFiles =
    {
        "scene.pck", "gameexe.dat", "gameexe.ini", "seen.txt", "bgi.gdb", "nscript.dat", "0.txt", "00.txt",
        "sysgrp.arc", "malie.ini", "data.xp3", "script.dat", "ypf.ini",
    };

    private static readonly string[] MarkerExtensions = { ".xp3", ".pfs", ".nsa", ".sar", ".ypf", ".pak.xp3", ".rpa", ".rpyc", ".hcb" };

    private readonly Func<string, IEnumerable<string>> _listDirectory;
    private readonly ConcurrentDictionary<string, bool> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="listDirectory">Lists the entries (files and folders) of a directory; replaceable in tests.</param>
    public VisualNovelEngineDetector(Func<string, IEnumerable<string>>? listDirectory = null)
    {
        _listDirectory = listDirectory ?? Directory.EnumerateFileSystemEntries;
    }

    public bool IsVisualNovel(string processName, string? executablePath)
    {
        var name = TextUtil.NormalizeProcessName(processName);
        if (ProcessPrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)))
            return true;
        if (string.IsNullOrEmpty(executablePath))
            return false;

        var dir = Path.GetDirectoryName(executablePath.Replace('\\', Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(dir))
            return false;
        return _cache.GetOrAdd(dir, HasEngineFiles);
    }

    private bool HasEngineFiles(string dir)
    {
        try
        {
            var hasRenpyFolder = false;
            var hasGameFolder = false;
            var checkedEntries = 0;
            foreach (var entry in _listDirectory(dir))
            {
                if (++checkedEntries > 2000)
                    break; // huge folder (e.g. the Desktop): not a game folder
                var name = Path.GetFileName(entry.TrimEnd('/', '\\')).ToLowerInvariant();
                if (MarkerFiles.Contains(name) || MarkerExtensions.Any(e => name.EndsWith(e, StringComparison.Ordinal)))
                    return true;
                hasRenpyFolder |= name == "renpy";
                hasGameFolder |= name == "game";
            }
            return hasRenpyFolder && hasGameFolder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}
