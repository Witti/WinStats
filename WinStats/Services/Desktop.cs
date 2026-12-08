using System.Runtime.InteropServices;
using System.Text;

namespace WinStats.Services;

/// <summary>A rectangle in physical screen pixels.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PixelRect
{
    public int Left, Top, Right, Bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
}

/// <summary>Taskbars, monitors and full-screen detection. All coordinates are physical pixels.</summary>
public static class Desktop
{
    /// <summary>The taskbar windows: the primary one first, then one per additional monitor.</summary>
    public static List<IntPtr> Taskbars()
    {
        var result = new List<IntPtr>();
        IntPtr primary = FindWindow("Shell_TrayWnd", null);
        if (primary != IntPtr.Zero) result.Add(primary);

        EnumWindows((window, _) =>
        {
            if (ClassOf(window) == "Shell_SecondaryTrayWnd") result.Add(window);
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static bool IsPrimaryTaskbar(IntPtr taskbar) => ClassOf(taskbar) == "Shell_TrayWnd";

    public static bool IsWindow(IntPtr window) => IsWindowNative(window);

    public static bool TryGetRect(IntPtr window, out PixelRect rect) => GetWindowRect(window, out rect);

    /// <summary>
    /// Where free space on the taskbar ends on the right: the notification area on the primary taskbar.
    /// Additional taskbars have no such window, only an optional clock, so a fixed width is kept free there.
    /// </summary>
    public static int RightEdgeOfFreeSpace(IntPtr taskbar, PixelRect bar, double scale)
    {
        IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray != IntPtr.Zero && GetWindowRect(tray, out PixelRect notify) && notify.Left > bar.Left) return notify.Left;
        return bar.Right - (int)(SecondaryClockWidth * scale);
    }

    private const int SecondaryClockWidth = 150;

    public static double ScaleOf(IntPtr window)
    {
        uint dpi = GetDpiForWindow(window);
        return dpi == 0 ? 1 : dpi / 96.0;
    }

    public static double SystemScale => GetDpiForSystem() / 96.0;

    public static IntPtr MonitorOf(IntPtr window) => MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);

    /// <summary>The usable area (without taskbar) of the monitor at a point.</summary>
    public static PixelRect WorkAreaAt(int x, int y)
    {
        IntPtr monitor = MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONEAREST);
        return Info(monitor).rcWork;
    }

    public static PixelRect BoundsOf(IntPtr monitor) => Info(monitor).rcMonitor;

    public static (int X, int Y) Cursor()
    {
        GetCursorPos(out POINT point);
        return (point.X, point.Y);
    }

    /// <summary>
    /// The monitor that the foreground window fills completely (a game or video in full screen);
    /// zero when the foreground window is a normal window or the desktop.
    /// </summary>
    public static IntPtr FullscreenMonitor()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || !GetWindowRect(window, out PixelRect rect)) return IntPtr.Zero;
        if (ClassOf(window) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return IntPtr.Zero;

        IntPtr monitor = MonitorOf(window);
        PixelRect m = Info(monitor).rcMonitor;
        bool covers = rect.Left <= m.Left && rect.Top <= m.Top && rect.Right >= m.Right && rect.Bottom >= m.Bottom;
        return covers ? monitor : IntPtr.Zero;
    }

    private static MONITORINFO Info(IntPtr monitor)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(monitor, ref info);
        return info;
    }

    private static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public PixelRect rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);
    [DllImport("user32.dll", EntryPoint = "IsWindow")] private static extern bool IsWindowNative(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out PixelRect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
}
