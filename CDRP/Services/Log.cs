using System.IO;

namespace CDRP.Services;

/// <summary>Tiny append-only log in %AppData%\CDRP\cdrp.log, trimmed when it grows past 1 MB.</summary>
internal static class Log
{
    private static readonly object Lock = new();
    private static string? _path;

    public static void Init(string path)
    {
        _path = path;
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.Length > 1_000_000)
                File.Move(path, path + ".old", overwrite: true);
        }
        catch (IOException)
        {
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        System.Diagnostics.Trace.WriteLine($"[{level}] {message}");
        if (_path is null)
            return;
        lock (Lock)
        {
            try
            {
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
            catch (IOException)
            {
            }
        }
    }
}
