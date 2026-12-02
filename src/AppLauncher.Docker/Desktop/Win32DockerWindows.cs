using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AppLauncher.Docker.Desktop;

/// <summary>
/// Hides or minimizes the Docker Desktop dashboard. Only top-level, visible windows titled exactly
/// "Docker Desktop" that belong to Docker Desktop's own processes are touched, never anything else.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class Win32DockerWindows : IDockerWindows
{
    private const string ProcessName = "Docker Desktop";
    private const string WindowTitle = "Docker Desktop";
    private const int SwHide = 0;
    private const int SwMinimize = 6;

    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

    public int Apply(DockerWindowMode mode)
    {
        if (mode == DockerWindowMode.Leave)
        {
            return 0;
        }

        var pids = Process.GetProcessesByName(ProcessName).Select(p => (uint)p.Id).ToHashSet();
        if (pids.Count == 0)
        {
            return 0;
        }

        var changed = 0;
        var command = mode == DockerWindowMode.Hide ? SwHide : SwMinimize;

        EnumWindows(
            (hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd) || IsIconic(hWnd) && mode == DockerWindowMode.Minimize)
                {
                    return true;
                }

                GetWindowThreadProcessId(hWnd, out var pid);
                if (pids.Contains(pid) && TitleOf(hWnd) == WindowTitle)
                {
                    ShowWindow(hWnd, command);
                    changed++;
                }

                return true;
            },
            0);

        return changed;
    }

    private static unsafe string TitleOf(nint hWnd)
    {
        var length = GetWindowTextLengthW(hWnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new char[length + 1];
        fixed (char* text = buffer)
        {
            var copied = GetWindowTextW(hWnd, text, buffer.Length);
            return new string(buffer, 0, Math.Max(0, copied));
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(EnumWindowsProc callback, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int command);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowTextLengthW(nint hWnd);

    [LibraryImport("user32.dll")]
    private static unsafe partial int GetWindowTextW(nint hWnd, char* text, int maxCount);
}
