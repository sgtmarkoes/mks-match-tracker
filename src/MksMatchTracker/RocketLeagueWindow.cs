using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace MksMatchTracker;

/// <summary>
/// Read-only desktop queries about the Rocket League window: where it is on screen and whether it is
/// the foreground window. Uses plain Win32 window queries; it never injects into, hooks or modifies the game.
/// </summary>
internal static class RocketLeagueWindow
{
    private const int GaRoot = 2;
    private const int QunsRunningD3dFullScreen = 3;

    /// <summary>
    /// Finds the visible, non-minimized Rocket League window and returns its bounds in physical pixels.
    /// </summary>
    public static bool TryGetBounds(out Int32Rect bounds, out IntPtr handle)
    {
        bounds = Int32Rect.Empty;
        handle = IntPtr.Zero;

        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName("RocketLeague");
        }
        catch
        {
            return false;
        }

        try
        {
            foreach (Process process in processes)
            {
                IntPtr hwnd = process.MainWindowHandle;
                if (hwnd == IntPtr.Zero || IsIconic(hwnd) || !IsWindowVisible(hwnd))
                {
                    continue;
                }

                if (!GetWindowRect(hwnd, out NativeRect rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                {
                    continue;
                }

                bounds = new Int32Rect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
                handle = hwnd;
                return true;
            }
        }
        finally
        {
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }

        return false;
    }

    /// <summary>
    /// True when the foreground window is the Rocket League window or the MKS main window
    /// (so the overlay can still be previewed while changing its settings).
    /// </summary>
    public static bool IsForeground(IntPtr rocketLeagueHandle, IntPtr mksHandle)
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        IntPtr root = GetAncestor(foreground, GaRoot);
        if (root == IntPtr.Zero)
        {
            root = foreground;
        }

        return root == rocketLeagueHandle || (mksHandle != IntPtr.Zero && root == mksHandle);
    }

    public static double GetDpiScale(IntPtr handle)
    {
        uint dpi = GetDpiForWindow(handle);
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    /// <summary>
    /// True when a Direct3D application is running in exclusive fullscreen (Windows reports
    /// QUNS_RUNNING_D3D_FULL_SCREEN). In that mode the desktop compositor is bypassed, so no normal
    /// window can be drawn over the game.
    /// </summary>
    public static bool IsExclusiveFullscreen()
    {
        try
        {
            return SHQueryUserNotificationState(out int state) == 0 && state == QunsRunningD3dFullScreen;
        }
        catch
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, int flags);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
