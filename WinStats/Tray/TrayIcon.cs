using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WinStats.Services;

namespace WinStats.Tray;

/// <summary>The notification-area icon with its live numbers and tooltip. Its menu is the WPF MenuPanel.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Settings _settings;
    private readonly NotifyIcon _icon;
    private IntPtr _iconHandle;

    public TrayIcon(Settings settings)
    {
        _settings = settings;
        _icon = new NotifyIcon { Text = "WinStats" };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) Clicked?.Invoke();
            else if (e.Button == MouseButtons.Right) MenuRequested?.Invoke();
        };
    }

    public event Action? Clicked;
    public event Action? MenuRequested;

    public void Update(double uploadRate, double downloadRate, double[] upHistory, double[] downHistory)
    {
        int size = SystemInformation.SmallIconSize.Width;
        using Bitmap bitmap = _settings.TrayStyle == "Chart"
            ? TrayIconRenderer.RenderChart(size, upHistory, downHistory)
            : TrayIconRenderer.RenderText(size, uploadRate, downloadRate);

        IntPtr handle = bitmap.GetHicon();
        Icon? previous = _icon.Icon;
        _icon.Icon = Icon.FromHandle(handle);
        _icon.Text = $"{Loc.T("Common_Upload")} {ByteFormat.Rate(uploadRate)}\n{Loc.T("Common_Download")} {ByteFormat.Rate(downloadRate)}";
        _icon.Visible = true;

        previous?.Dispose();
        if (_iconHandle != IntPtr.Zero) DestroyIcon(_iconHandle);
        _iconHandle = handle;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_iconHandle != IntPtr.Zero) DestroyIcon(_iconHandle);
        _iconHandle = IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}
