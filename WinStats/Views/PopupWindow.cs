using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinStats.Services;

namespace WinStats.Views;

/// <summary>
/// Base of all module panels: a borderless window that opens above the taskbar of the monitor it was opened
/// from and closes again when it loses focus or Escape is pressed. A panel can be pinned: it then stays open,
/// stays on top and can be dragged anywhere, e.g. onto a second monitor.
/// </summary>
public class PopupWindow : Window
{
    private long _hiddenAt;
    private int? _anchorX;
    private PixelRect _workArea;
    private Button? _pinButton;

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

        Loaded += (_, _) => AddPinButton();
        SizeChanged += (_, _) => Reposition();
        Deactivated += (_, _) =>
        {
            if (StayOpen || IsPinned) return;
            _hiddenAt = Environment.TickCount64;
            Hide();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            SetPinned(false);
            Hide();
        };
        MouseLeftButtonDown += (_, e) =>
        {
            // A pinned panel is moved by dragging it anywhere outside its buttons.
            if (!IsPinned || e.ButtonState != MouseButtonState.Pressed) return;
            DragMove();
            PinChanged?.Invoke(this);
        };
    }

    /// <summary>Keeps the panel visible when it loses focus (used for snapshots and while a system prompt is open).</summary>
    public bool StayOpen { get; set; }

    /// <summary>Whether this panel offers the pin button; the menu does not.</summary>
    protected virtual bool CanPin => true;

    public bool IsPinned { get; private set; }

    /// <summary>Raised when the panel was pinned, unpinned or moved while pinned, so its place can be remembered.</summary>
    public event Action<PopupWindow>? PinChanged;

    /// <summary>
    /// Opens the panel, or closes it when it is (or just was) open.
    /// <paramref name="anchorX"/> is the screen x in physical pixels to centre the panel on; null means the
    /// right edge of the monitor the mouse is on.
    /// </summary>
    public void Toggle(int? anchorX = null)
    {
        // Clicking the opener while the panel is open first deactivates (hides) it;
        // without this check the same click would immediately reopen it.
        if (IsVisible || Environment.TickCount64 - _hiddenAt < 300)
        {
            SetPinned(false);
            Hide();
            return;
        }
        var (cursorX, cursorY) = Desktop.Cursor();
        _anchorX = anchorX;
        _workArea = Desktop.WorkAreaAt(anchorX ?? cursorX, cursorY);
        Show();
        Reposition();
        Activate();
    }

    /// <summary>Shows the panel pinned at a remembered place; a place that is no longer on any screen is ignored.</summary>
    public void RestorePinned(double left, double top)
    {
        bool onScreen = left + 40 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
                        && left + Width - 40 > SystemParameters.VirtualScreenLeft
                        && top + 40 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight
                        && top > SystemParameters.VirtualScreenTop - 10;
        if (!onScreen) return;

        IsPinned = true;
        Left = left;
        Top = top;
        Show();
        UpdatePinButton();
    }

    private void SetPinned(bool pinned)
    {
        if (IsPinned == pinned) return;
        IsPinned = pinned;
        UpdatePinButton();
        PinChanged?.Invoke(this);
    }

    private void Reposition()
    {
        if (IsPinned || _workArea.Width == 0) return;
        // Window positions are in device-independent units of the system scale.
        double scale = Desktop.SystemScale;
        double areaLeft = _workArea.Left / scale, areaRight = _workArea.Right / scale;
        double left = _anchorX is { } x ? x / scale - ActualWidth / 2 : areaRight - ActualWidth;
        Left = Math.Clamp(left, areaLeft, Math.Max(areaLeft, areaRight - ActualWidth));
        Top = _workArea.Bottom / scale - ActualHeight;
    }

    /// <summary>Puts a small pin button over the panel's top right corner, without each panel having to declare it.</summary>
    private void AddPinButton()
    {
        if (!CanPin || _pinButton is not null || Content is not UIElement content) return;

        _pinButton = new Button
        {
            Style = (Style)FindResource("PinButton"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 19, 22, 0),
        };
        _pinButton.Click += (_, _) => SetPinned(!IsPinned);

        Content = null;
        var layers = new Grid();
        layers.Children.Add(content);
        layers.Children.Add(_pinButton);
        Content = layers;
        UpdatePinButton();
    }

    private void UpdatePinButton()
    {
        if (_pinButton is null) return;
        _pinButton.Content = IsPinned ? "" : ""; // unpin / pin
        _pinButton.ToolTip = Loc.T(IsPinned ? "Panel_Unpin" : "Panel_Pin");
        _pinButton.Opacity = IsPinned ? 1 : 0.55;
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
