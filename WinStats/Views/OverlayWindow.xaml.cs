using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WinStats.Services;

namespace WinStats.Views;

/// <summary>
/// One line of values in a corner of the monitor that a full-screen app covers, where the taskbar values are
/// hidden. It works over borderless full-screen windows (the default of most games); an app in exclusive
/// full-screen mode draws over everything, including this.
/// </summary>
public partial class OverlayWindow : Window
{
    private IntPtr _hwnd;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            // Transparent for the mouse, never activated, not in Alt+Tab.
            int style = GetWindowLong(_hwnd, GWL_EXSTYLE);
            SetWindowLong(_hwnd, GWL_EXSTYLE, style | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED);
        };
    }

    /// <summary>Shows <paramref name="text"/> in the given corner ("TopLeft", "TopRight", "BottomLeft", "BottomRight") of the monitor.</summary>
    public void ShowOn(IntPtr monitor, string corner, string text)
    {
        Line.Text = text;
        if (!IsVisible) Show();
        UpdateLayout();

        PixelRect bounds = Desktop.BoundsOf(monitor);
        double scale = Desktop.SystemScale;
        int width = (int)Math.Ceiling(ActualWidth * scale), height = (int)Math.Ceiling(ActualHeight * scale);
        const int margin = 12;
        int x = corner.EndsWith("Right", StringComparison.Ordinal) ? bounds.Right - width - margin : bounds.Left + margin;
        int y = corner.StartsWith("Bottom", StringComparison.Ordinal) ? bounds.Bottom - height - margin : bounds.Top + margin;
        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
