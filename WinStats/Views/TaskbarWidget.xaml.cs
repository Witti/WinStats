using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using WinStats.Services;

namespace WinStats.Views;

public enum Module { Cpu, Memory, Gpu, Storage, Network, Claude }

/// <summary>What the taskbar shows in one update; a null load hides that line, NaN shows it without a value yet.</summary>
public readonly record struct TaskbarValues(
    double? Cpu, double? Memory, double? Gpu, double? Disk, bool ShowNetwork, double UploadRate, double DownloadRate,
    double? ClaudeSession = null, double? ClaudeWeek = null);

/// <summary>
/// CPU, RAM and network rates in normal-sized text, sitting on the taskbar just left of the notification area.
/// Tray icons are fixed at 16 px at 100 % scaling, which is too small for numbers.
/// </summary>
public partial class TaskbarWidget : Window
{
    // The widget sits on the taskbar, so its text follows the Windows taskbar colour, not the app theme.
    // Only the arrows take the palette colours.
    private sealed record Colors(Brush Text, Brush Muted, Brush Warning, Brush Critical);

    private static readonly Colors OnDarkTaskbar = new(
        Frozen(Color.FromRgb(0xF2, 0xF2, 0xF7)), Frozen(Color.FromRgb(0x9A, 0x9A, 0xA0)),
        Frozen(Color.FromRgb(0xFF, 0x9F, 0x0A)), Frozen(Color.FromRgb(0xFF, 0x45, 0x3A)));

    private static readonly Colors OnLightTaskbar = new(
        Frozen(Color.FromRgb(0x1C, 0x1C, 0x1E)), Frozen(Color.FromRgb(0x6E, 0x6E, 0x73)),
        Frozen(Color.FromRgb(0xC7, 0x6E, 0x00)), Frozen(Color.FromRgb(0xD7, 0x00, 0x15)));

    private Colors _colors = OnDarkTaskbar;

    private IntPtr _hwnd;

    public TaskbarWidget()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            // Tool window: no Alt+Tab entry. No-activate: clicking it does not steal focus.
            int style = GetWindowLong(_hwnd, GWL_EXSTYLE);
            SetWindowLong(_hwnd, GWL_EXSTYLE, style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        };
        Hook(CpuRow, Module.Cpu);
        Hook(RamRow, Module.Memory);
        Hook(GpuRow, Module.Gpu);
        Hook(DiskRow, Module.Storage);
        Hook(NetworkSection, Module.Network);
        Hook(ClaudeSection, Module.Claude);
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            MenuRequested?.Invoke();
        };
    }

    /// <summary>A section was clicked; the second value is its horizontal centre on screen, in DIPs.</summary>
    public event Action<Module, double>? Clicked;
    public event Action? MenuRequested;

    private void Hook(FrameworkElement section, Module module) =>
        section.MouseLeftButtonUp += (_, _) =>
        {
            Point center = section.TranslatePoint(new Point(section.ActualWidth / 2, 0), this);
            Clicked?.Invoke(module, Left + center.X);
        };

    /// <summary>Called once per second: new numbers, plus re-checking position, theme and fullscreen apps.</summary>
    public void Update(TaskbarValues v)
    {
        Show(v, UsesLightTaskbar());

        bool any = v.Cpu is not null || v.Memory is not null || v.Gpu is not null || v.Disk is not null || v.ShowNetwork || v.ClaudeSession is not null;
        if (!any || !TryGetPlacement(out Rect placement) || ForegroundIsFullscreen())
        {
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible) Show();
        Left = placement.Left;
        Top = placement.Top;
        Height = placement.Height;

        // Clicking the taskbar raises it above us; put the widget back on top without activating it.
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private void Show(TaskbarValues v, bool lightTaskbar)
    {
        _colors = lightTaskbar ? OnLightTaskbar : OnDarkTaskbar;
        Brush text = _colors.Text;
        Resources["TaskbarMuted"] = _colors.Muted;
        UpArrow.Foreground = Theme.AccentBrush(Theme.Current.Palette.Secondary, lightTaskbar);
        DownArrow.Foreground = Theme.AccentBrush(Theme.Current.Palette.Primary, lightTaskbar);

        SetLoad(CpuRow, CpuText, v.Cpu, text);
        SetLoad(RamRow, RamText, v.Memory, text);
        SetLoad(GpuRow, GpuText, v.Gpu, text);
        SetLoad(DiskRow, DiskText, v.Disk, text);
        SetLoad(ClaudeSessionRow, ClaudeSessionText, v.ClaudeSession, text);
        SetLoad(ClaudeWeekRow, ClaudeWeekText, v.ClaudeWeek, text);
        ClaudeSection.Visibility = v.ClaudeSession is not null || v.ClaudeWeek is not null ? Visibility.Visible : Visibility.Collapsed;
        LoadSection.Visibility = v.Cpu is not null || v.Memory is not null ? Visibility.Visible : Visibility.Collapsed;
        LoadSection2.Visibility = v.Gpu is not null || v.Disk is not null ? Visibility.Visible : Visibility.Collapsed;

        NetworkSection.Visibility = v.ShowNetwork ? Visibility.Visible : Visibility.Collapsed;
        UploadText.Text = ByteFormat.Rate(v.UploadRate);
        DownloadText.Text = ByteFormat.Rate(v.DownloadRate);
        UploadText.Foreground = text;
        DownloadText.Foreground = text;
    }

    private void SetLoad(FrameworkElement row, System.Windows.Controls.TextBlock value, double? load, Brush normal)
    {
        row.Visibility = load is null ? Visibility.Collapsed : Visibility.Visible;
        if (load is not { } l) return;
        value.Text = double.IsNaN(l) ? "–" : Fmt.Percent(l);
        value.Foreground = LoadBrush(l, normal);
    }

    /// <summary>Orange from 75 %, red from 90 %.</summary>
    private Brush LoadBrush(double load, Brush normal) => Readings.LoadLevel(load) switch
    {
        2 => _colors.Critical,
        1 => _colors.Warning,
        _ => normal,
    };

    /// <summary>Renders the widget on a taskbar-coloured background to a PNG, without showing it (for snapshots).</summary>
    public void SavePreview(string path, TaskbarValues values, bool lightTaskbar)
    {
        Show(values, lightTaskbar);

        var content = (FrameworkElement)Content;
        var host = new System.Windows.Controls.Border
        {
            Background = new SolidColorBrush(lightTaskbar ? Color.FromRgb(0xEE, 0xEE, 0xF0) : Color.FromRgb(0x20, 0x20, 0x20)),
            Height = Height,
        };
        Content = null;
        host.Child = content;
        host.Measure(new Size(double.PositiveInfinity, Height));
        var size = new Size(Math.Ceiling(host.DesiredSize.Width), Height);
        host.Arrange(new Rect(size));

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = System.IO.File.Create(path)) encoder.Save(file);

        host.Child = null;
        Content = content;
    }

    /// <summary>Directly left of the notification area, full taskbar height, in device-independent units.</summary>
    private bool TryGetPlacement(out Rect placement)
    {
        placement = Rect.Empty;
        IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out RECT bar)) return false;

        IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        int right = tray != IntPtr.Zero && GetWindowRect(tray, out RECT notify) && notify.Left > bar.Left
            ? notify.Left
            : bar.Right - 400;

        // A hidden auto-hide taskbar leaves only a sliver on screen.
        if (bar.Bottom - bar.Top < 20) return false;

        double scale = GetDpiForWindow(taskbar) / 96.0;
        double height = (bar.Bottom - bar.Top) / scale;
        double width = ActualWidth > 0 ? ActualWidth : DesiredSize.Width;
        placement = new Rect(right / scale - width - 4, bar.Top / scale, width, height);
        return true;
    }

    private static bool ForegroundIsFullscreen()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || !GetWindowRect(window, out RECT rect)) return false;

        var name = new System.Text.StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        string cls = name.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;

        IntPtr monitor = MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        RECT m = info.rcMonitor;
        return rect.Left <= m.Left && rect.Top <= m.Top && rect.Right >= m.Right && rect.Bottom >= m.Bottom;
    }

    private static bool UsesLightTaskbar()
    {
        object? value = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
        return value is int i && i == 1;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
