using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinStats.Views;

/// <summary>
/// Base of all module panels: a borderless window that opens above the taskbar
/// and closes again when it loses focus or Escape is pressed.
/// </summary>
public class PopupWindow : Window
{
    private long _hiddenAt;
    private double? _anchorX;

    public PopupWindow()
    {
        Width = 332;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 12;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        SetResourceReference(ForegroundProperty, "Text");

        SizeChanged += (_, _) => Reposition();
        Deactivated += (_, _) =>
        {
            if (StayOpen) return;
            _hiddenAt = Environment.TickCount64;
            Hide();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Hide();
        };
    }

    /// <summary>Keeps the panel visible when it loses focus (used for snapshots).</summary>
    public bool StayOpen { get; set; }

    /// <summary>
    /// Opens the panel, or closes it when it is (or just was) open.
    /// <paramref name="anchorX"/> is the screen x (in DIPs) to centre the panel on; null means the right edge.
    /// </summary>
    public void Toggle(double? anchorX = null)
    {
        // Clicking the opener while the panel is open first deactivates (hides) it;
        // without this check the same click would immediately reopen it.
        if (IsVisible || Environment.TickCount64 - _hiddenAt < 300)
        {
            Hide();
            return;
        }
        _anchorX = anchorX;
        Show();
        Reposition();
        Activate();
    }

    private void Reposition()
    {
        Rect area = SystemParameters.WorkArea;
        double left = _anchorX is { } x ? x - ActualWidth / 2 : area.Right - ActualWidth;
        Left = Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - ActualWidth));
        Top = area.Bottom - ActualHeight;
    }

    public void SavePng(string path)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render((Visual)Content);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(path);
        encoder.Save(file);
    }
}
