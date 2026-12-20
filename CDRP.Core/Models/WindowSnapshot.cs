namespace CDRP.Core.Models;

/// <summary>
/// A visible top-level window, as seen during one scan.
/// </summary>
/// <param name="Handle">Native window handle (HWND).</param>
/// <param name="Title">Window title.</param>
/// <param name="ProcessName">Process name without the ".exe" extension.</param>
/// <param name="ExecutablePath">Full path of the process executable, when it could be read.</param>
/// <param name="ProcessId">Owning process id.</param>
/// <param name="IsForeground">Whether this is the window the user is currently focused on.</param>
public sealed record WindowSnapshot(
    nint Handle,
    string Title,
    string ProcessName,
    string? ExecutablePath,
    int ProcessId,
    bool IsForeground);
