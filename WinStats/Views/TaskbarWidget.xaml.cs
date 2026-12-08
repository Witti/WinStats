using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using WinStats.Services;

namespace WinStats.Views;

public enum Module { Cpu, Memory, Gpu, Storage, Network, Claude, Sensors, Battery }

/// <summary>One value on the taskbar. Level 0 is normal, 1 a warning (orange), 2 critical (red).</summary>
public sealed record TaskbarItem(Module Module, string Label, string Text, int Level = 0);

/// <summary>What the taskbar shows in one update.</summary>
public sealed record TaskbarContent(IReadOnlyList<TaskbarItem> Items, bool ShowNetwork, double UploadRate, double DownloadRate);

/// <summary>How it is laid out: text size ("Small", "Medium", "Large"), one line instead of two, network on the left.</summary>
public sealed record TaskbarLayout(string Size, bool Compact, bool NetworkFirst);

/// <summary>
/// The values in normal-sized text on a taskbar, in the free space left of the notification area.
/// Tray icons are fixed at 16 px at 100 % scaling, which is too small for numbers.
/// There is one widget per taskbar, so every monitor shows the values.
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

    private static readonly Brush HitArea = Frozen(Color.FromArgb(1, 0, 0, 0));

    /// <summary>Sizes per text size setting; two "Large" lines use the full 48 px of the taskbar.</summary>
    private sealed record Metrics(double Font, double LabelFont, double RowHeight, double RowWidth, double NetworkWidth);

    private static Metrics MetricsFor(string size) => size switch
    {
        "Small" => new Metrics(13, 11, 19, 76, 116),
        "Large" => new Metrics(17, 13, 24, 98, 150),
        _ => new Metrics(15, 12, 22, 86, 132),
    };

    private readonly IntPtr _taskbar;
    private readonly List<(Module Module, TextBlock Label, TextBlock Value)> _rows = [];
    private string _signature = "";
    private IntPtr _hwnd;

    public TaskbarWidget(IntPtr taskbar)
    {
        _taskbar = taskbar;
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            // Tool window: no Alt+Tab entry. No-activate: clicking it does not steal focus.
            int style = GetWindowLong(_hwnd, GWL_EXSTYLE);
            SetWindowLong(_hwnd, GWL_EXSTYLE, style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        };
        NetworkSection.MouseLeftButtonUp += (_, _) => RaiseClicked(Module.Network, NetworkSection);
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            MenuRequested?.Invoke();
        };
    }

    public IntPtr Taskbar => _taskbar;

    /// <summary>A value was clicked; the second argument is its horizontal centre on screen, in physical pixels.</summary>
    public event Action<Module, int>? Clicked;
    public event Action? MenuRequested;

    private void RaiseClicked(Module module, FrameworkElement element)
    {
        Point center = element.PointToScreen(new Point(element.ActualWidth / 2, 0));
        Clicked?.Invoke(module, (int)center.X);
    }

    /// <summary>
    /// Called once per second: new values, plus re-checking position, taskbar colour and full-screen apps.
    /// <paramref name="fullscreenMonitor"/> is the monitor covered by a full-screen app, or zero.
    /// </summary>
    public void Update(TaskbarContent content, TaskbarLayout layout, IntPtr fullscreenMonitor)
    {
        Show(content, layout, UsesLightTaskbar());

        bool hidden = (content.Items.Count == 0 && !content.ShowNetwork)
                      || !Desktop.TryGetRect(_taskbar, out PixelRect bar)
                      || bar.Height < 20 // a hidden auto-hide taskbar leaves only a sliver on screen
                      || (fullscreenMonitor != IntPtr.Zero && fullscreenMonitor == Desktop.MonitorOf(_taskbar));
        if (hidden)
        {
            if (IsVisible) Hide();
            return;
        }

        Desktop.TryGetRect(_taskbar, out bar);
        double scale = Desktop.ScaleOf(_taskbar);
        Height = bar.Height / scale;
        if (!IsVisible) Show();
        UpdateLayout();

        int width = (int)Math.Ceiling(ActualWidth * scale);
        int right = Desktop.RightEdgeOfFreeSpace(_taskbar, bar, scale);
        // Clicking the taskbar raises it above us; this also puts the widget back on top without activating it.
        SetWindowPos(_hwnd, HWND_TOPMOST, right - width - 4, bar.Top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private void Show(TaskbarContent content, TaskbarLayout layout, bool lightTaskbar)
    {
        Colors colors = lightTaskbar ? OnLightTaskbar : OnDarkTaskbar;
        Metrics m = MetricsFor(layout.Size);
        int lines = layout.Compact ? 1 : 2;

        // The rows are only rebuilt when the set of values or the layout changes; otherwise just the texts.
        string signature = string.Join(",", content.Items.Select(i => i.Module + i.Label)) + $"|{layout}";
        if (signature != _signature)
        {
            _signature = signature;
            Build(content.Items, m, lines);
            Root.Children.Clear();
            if (layout.NetworkFirst)
            {
                Root.Children.Add(NetworkSection);
                Root.Children.Add(Rows);
            }
            else
            {
                Root.Children.Add(Rows);
                Root.Children.Add(NetworkSection);
            }
            Rows.Margin = new Thickness(layout.NetworkFirst ? 4 : 0, 0, layout.NetworkFirst ? 0 : 4, 0);
        }

        for (int i = 0; i < _rows.Count && i < content.Items.Count; i++)
        {
            TaskbarItem item = content.Items[i];
            _rows[i].Label.Foreground = colors.Muted;
            _rows[i].Value.Text = item.Text;
            _rows[i].Value.Foreground = item.Level switch { 2 => colors.Critical, 1 => colors.Warning, _ => colors.Text };
        }

        Rows.Visibility = content.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NetworkSection.Visibility = content.ShowNetwork ? Visibility.Visible : Visibility.Collapsed;
        NetworkTwoLines.Visibility = layout.Compact ? Visibility.Collapsed : Visibility.Visible;
        NetworkOneLine.Visibility = layout.Compact ? Visibility.Visible : Visibility.Collapsed;
        NetworkSection.Width = layout.Compact ? double.NaN : m.NetworkWidth;

        Brush up = Theme.AccentBrush(Theme.Current.Palette.Secondary, lightTaskbar);
        Brush down = Theme.AccentBrush(Theme.Current.Palette.Primary, lightTaskbar);
        string upload = ByteFormat.Rate(content.UploadRate), download = ByteFormat.Rate(content.DownloadRate);
        foreach (var (arrow, text, brush, value) in new[]
                 {
                     (UpArrow, UploadText, up, upload), (DownArrow, DownloadText, down, download),
                     (UpArrowCompact, UploadTextCompact, up, upload), (DownArrowCompact, DownloadTextCompact, down, download),
                 })
        {
            arrow.Foreground = brush;
            arrow.FontSize = text.FontSize = m.Font;
            text.Foreground = colors.Text;
            text.Text = value;
        }
        // A fixed width keeps the compact line from jumping when a value gets a digit more or less.
        UploadTextCompact.Width = DownloadTextCompact.Width = m.Font * 5.2;
        foreach (TextBlock line in new[] { UploadText, DownloadText, UpArrow, DownArrow })
        {
            line.LineHeight = m.RowHeight - 3;
            line.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        }
    }

    private void Build(IReadOnlyList<TaskbarItem> items, Metrics m, int lines)
    {
        Rows.Children.Clear();
        _rows.Clear();
        Rows.Height = m.RowHeight * lines;

        foreach (TaskbarItem item in items)
        {
            var row = new Grid { Background = HitArea, Width = m.RowWidth, Height = m.RowHeight };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());

            var label = new TextBlock { Text = item.Label, FontSize = m.LabelFont, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var value = new TextBlock
            {
                FontSize = m.Font,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            };
            Grid.SetColumn(value, 1);
            row.Children.Add(label);
            row.Children.Add(value);

            Module module = item.Module;
            row.MouseLeftButtonUp += (_, _) => RaiseClicked(module, row);
            Rows.Children.Add(row);
            _rows.Add((module, label, value));
        }
    }

    /// <summary>Renders the widget on a taskbar-coloured background to a PNG, without showing it (for snapshots).</summary>
    public void SavePreview(string path, TaskbarContent content, TaskbarLayout layout, bool lightTaskbar, double scale = 1)
    {
        Show(content, layout, lightTaskbar);

        var element = (FrameworkElement)Content;
        var host = new Border
        {
            Background = new SolidColorBrush(lightTaskbar ? Color.FromRgb(0xEE, 0xEE, 0xF0) : Color.FromRgb(0x20, 0x20, 0x20)),
            Height = 48,
        };
        Content = null;
        host.Child = element;
        host.Measure(new Size(double.PositiveInfinity, 48));
        var size = new Size(Math.Ceiling(host.DesiredSize.Width), 48);
        host.Arrange(new Rect(size));

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = System.IO.File.Create(path)) encoder.Save(file);

        host.Child = null;
        Content = element;
        _signature = ""; // sizes may differ for the next real update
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
    private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
