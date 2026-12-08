using System.Windows;
using System.Windows.Media;
using WinStats.Services;

namespace WinStats.Views;

/// <summary>Data usage per day and month for the network panel.</summary>
public sealed record TrafficState(
    string TodayUp, string TodayDown, string MonthUp, string MonthDown,
    double[] Days, string ScaleLabel, IReadOnlyList<ValueRow> Apps, Visibility AppsVisibility)
{
    public static TrafficState From(TrafficLedger ledger, DateOnly today)
    {
        TrafficTotal day = ledger.Day(today), month = ledger.Month(today);
        IReadOnlyList<TrafficTotal> last = ledger.LastDays(today, 30);
        long max = Math.Max(1, last.Max(d => d.Sum));
        var apps = ledger.TopApps(today, 5)
            .Select(a => new ValueRow(a.App, null, ByteFormat.Size(a.Total.Sum)))
            .ToList();
        return new TrafficState(
            ByteFormat.Size(day.Up), ByteFormat.Size(day.Down), ByteFormat.Size(month.Up), ByteFormat.Size(month.Down),
            last.Select(d => (double)d.Sum / max).ToArray(), ByteFormat.Size(max),
            apps, apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed);
    }
}

public sealed record ProcessRow(string Name, ImageSource? Icon, string Download, string Upload);

/// <summary>Everything the network panel shows, already formatted. Replaced as a whole once per second.</summary>
public sealed record PanelState(
    string UploadValue,
    string UploadUnit,
    string DownloadValue,
    string DownloadUnit,
    string StatusText,
    Brush StatusBrush,
    string Latency,
    string Jitter,
    string TotalUpload,
    string TotalDownload,
    string NetworkName,
    string InterfaceName,
    string Status,
    string LinkSpeed,
    string MacAddress,
    string LocalIPv4,
    string LocalIPv6,
    string PublicIp,
    Visibility PublicIpVisibility,
    IReadOnlyList<ProcessRow> Processes,
    Visibility ProcessListVisibility,
    Visibility ProcessIdleVisibility,
    Visibility ElevationHintVisibility)
{
    /// <summary>Data usage history; set by the controller, which owns the ledger.</summary>
    public TrafficState? Traffic { get; init; }

    public static PanelState From(
        NetworkSnapshot net,
        (double? LatencyMs, double? JitterMs) latency,
        bool latencyEnabled,
        bool showPublicIp,
        string? publicIp,
        bool processesAvailable,
        IReadOnlyList<ProcessTraffic> processes)
    {
        var (upValue, upUnit) = ByteFormat.Split(net.UploadRate);
        var (downValue, downUnit) = ByteFormat.Split(net.DownloadRate);

        var rows = processes
            .Select(p => new ProcessRow(p.Name, p.Icon, ByteFormat.Rate(p.DownloadRate), ByteFormat.Rate(p.UploadRate)))
            .ToList();

        return new PanelState(
            UploadValue: upValue,
            UploadUnit: upUnit + "/s",
            DownloadValue: downValue,
            DownloadUnit: downUnit + "/s",
            StatusText: Loc.T(net.IsOnline ? "Network_Online" : "Network_Offline"),
            StatusBrush: net.IsOnline ? Theme.Current.Online : Theme.Current.Critical,
            Latency: !latencyEnabled ? Loc.T("Network_Off") : latency.LatencyMs is { } l ? $"{l:0} ms" : "–",
            Jitter: !latencyEnabled ? Loc.T("Network_Off") : latency.JitterMs is { } j ? $"{j:0.0} ms" : "–",
            TotalUpload: ByteFormat.Size(net.TotalSent),
            TotalDownload: ByteFormat.Size(net.TotalReceived),
            NetworkName: net.NetworkName,
            InterfaceName: net.InterfaceName,
            Status: net.Status,
            LinkSpeed: net.LinkSpeed,
            MacAddress: net.MacAddress,
            LocalIPv4: net.LocalIPv4,
            LocalIPv6: net.LocalIPv6,
            PublicIp: publicIp ?? Loc.T("Network_Detecting"),
            PublicIpVisibility: showPublicIp ? Visibility.Visible : Visibility.Collapsed,
            Processes: rows,
            ProcessListVisibility: processesAvailable && rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed,
            ProcessIdleVisibility: processesAvailable && rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed,
            ElevationHintVisibility: processesAvailable ? Visibility.Collapsed : Visibility.Visible);
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
