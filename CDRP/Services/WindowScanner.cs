using System.Diagnostics;
using System.IO;
using System.Text;
using CDRP.Core.Models;
using CDRP.Native;

namespace CDRP.Services;

/// <summary>Lists the visible top-level windows of other processes.</summary>
internal static class WindowScanner
{
    public static IReadOnlyList<WindowSnapshot> Scan()
    {
        var ownPid = (uint)Environment.ProcessId;
        Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out var foregroundPid);
        var processes = new Dictionary<uint, (string? Name, string? Path)>();
        var windows = new List<WindowSnapshot>();

        Win32.EnumWindows((hWnd, _) =>
        {
            if (!Win32.IsWindowVisible(hWnd) || Win32.GetWindow(hWnd, Win32.GW_OWNER) != 0 || IsCloaked(hWnd))
                return true;
            var length = Win32.GetWindowTextLength(hWnd);
            if (length == 0)
                return true;
            var title = new StringBuilder(length + 1);
            Win32.GetWindowText(hWnd, title, title.Capacity);

            Win32.GetWindowThreadProcessId(hWnd, out var pid);
            if (pid == ownPid || pid == 0)
                return true;
            if (!processes.TryGetValue(pid, out var info))
                processes[pid] = info = DescribeProcess(pid);
            if (info.Name is null)
                return true;

            windows.Add(new WindowSnapshot(hWnd, title.ToString(), info.Name, info.Path, (int)pid, pid == foregroundPid));
            return true;
        }, 0);

        return windows;
    }

    // Windows hidden by the shell (suspended UWP apps, other virtual desktops) report as visible.
    private static bool IsCloaked(nint hWnd) =>
        Win32.DwmGetWindowAttribute(hWnd, Win32.DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0;

    private static (string? Name, string? Path) DescribeProcess(uint pid)
    {
        var path = ExecutablePath(pid);
        if (path is not null)
            return (Path.GetFileNameWithoutExtension(path), path);
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return (p.ProcessName, null);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return (null, null); // exited meanwhile
        }
    }

    // Works for elevated and 32/64-bit processes, unlike Process.MainModule.
    private static string? ExecutablePath(uint pid)
    {
        var handle = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == 0)
            return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = (uint)buffer.Capacity;
            return Win32.QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, (int)size) : null;
        }
        finally
        {
            Win32.CloseHandle(handle);
        }
    }
}
