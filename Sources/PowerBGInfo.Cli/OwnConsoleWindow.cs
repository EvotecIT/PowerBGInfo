using System;
using System.Runtime.InteropServices;

namespace PowerBGInfo.Cli;

/// <summary>
/// The console window Windows opens when a scheduled task starts the program. Nobody reads it, and it would
/// cover the desktop at every refresh. Windows 11 24H2 and later do not open it, because of the app manifest.
/// </summary>
internal static class OwnConsoleWindow {
    /// <summary>Hides the window unless a shell or another program shares it.</summary>
    public static void Hide() {
        if (!OperatingSystem.IsWindows()) return;
        var window = GetConsoleWindow();
        if (window != IntPtr.Zero && GetConsoleProcessList(new uint[1], 1) == 1) ShowWindow(window, 0);
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleProcessList([Out] uint[] processes, uint count);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);
}
