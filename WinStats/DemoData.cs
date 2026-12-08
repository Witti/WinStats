using System.IO;
using System.Windows;
using System.Windows.Media;
using WinStats.Services;
using WinStats.Views;

namespace WinStats;

/// <summary>
/// Sample data for screenshots ("--demo"): everything that would identify the user's network or show which
/// programs they run is replaced, so a picture of the panels can be published. Hardware readings stay real.
/// The addresses come from the ranges reserved for documentation.
/// </summary>
internal static class DemoData
{
    // Programs that exist on every Windows installation, so their icons can be shown.
    private static readonly (string Name, string Path)[] Programs =
    [
        ("explorer", @"%WINDIR%\explorer.exe"),
        ("wmplayer", @"%ProgramFiles%\Windows Media Player\wmplayer.exe"),
        ("powershell", @"%WINDIR%\System32\WindowsPowerShell\v1.0\powershell.exe"),
        ("Taskmgr", @"%WINDIR%\System32\Taskmgr.exe"),
        ("notepad", @"%WINDIR%\System32\notepad.exe"),
        ("mstsc", @"%WINDIR%\System32\mstsc.exe"),
        ("perfmon", @"%WINDIR%\System32\perfmon.exe"),
        ("cmd", @"%WINDIR%\System32\cmd.exe"),
    ];

    private static ImageSource? Icon(int index)
    {
        string path = Environment.ExpandEnvironmentVariables(Programs[index].Path);
        return File.Exists(path) ? ProcessIcons.ForPath(path) : null;
    }

    /// <summary>Rows for a "top processes" list; <paramref name="format"/> turns a sample value (largest first) into text.</summary>
    public static IReadOnlyList<ValueRow> Rows(double[] values, Func<double, string> format) =>
        values.Select((v, i) => new ValueRow(Programs[i % Programs.Length].Name, Icon(i % Programs.Length), format(v))).ToList();

    public static PanelState Network(PanelState real)
    {
        double[] down = [3.2e6, 410e3, 96e3, 22e3, 4.1e3], up = [180e3, 35e3, 12e3, 9e3, 1.2e3];
        var processes = down.Select((d, i) => new ProcessRow(Programs[i].Name, Icon(i), ByteFormat.Rate(d), ByteFormat.Rate(up[i]))).ToList();

        // Thirty days with a weekly rhythm, today partly used.
        double[] days = Enumerable.Range(0, 30).Select(i => 0.25 + 0.55 * Math.Abs(Math.Sin(i * 0.9)) + (i % 7 == 5 ? 0.2 : 0)).ToArray();
        days[^1] = 0.31;
        var apps = new[] { 61.2, 18.4, 7.9, 2.3, 0.8 }
            .Select((gb, i) => new ValueRow(Programs[i].Name, null, ByteFormat.Size(gb * 1024 * 1024 * 1024)))
            .ToList();
        var traffic = new TrafficState(
            ByteFormat.Size(0.42e9), ByteFormat.Size(4.7e9), ByteFormat.Size(9.8e9), ByteFormat.Size(96.3e9),
            days.Select(d => Math.Min(1, d)).ToArray(), ByteFormat.Size(15.2e9), apps, Visibility.Visible);

        return real with
        {
            NetworkName = "Home",
            LocalIPv4 = "192.0.2.42",
            LocalIPv6 = "2001:db8::42",
            MacAddress = "00:00:5e:00:53:2a",
            PublicIp = "203.0.113.42",
            PublicIpVisibility = Visibility.Visible,
            Processes = processes,
            ProcessListVisibility = Visibility.Visible,
            ProcessIdleVisibility = Visibility.Collapsed,
            ElevationHintVisibility = Visibility.Collapsed,
            Traffic = traffic,
        };
    }

    public static CpuPanelState Cpu(CpuPanelState real) =>
        real with { TopProcesses = Rows([0.084, 0.031, 0.012, 0.007, 0.004, 0.003, 0.002, 0.001], Fmt.PercentPrecise) };

    public static MemoryPanelState Memory(MemoryPanelState real) =>
        real with { TopProcesses = Rows([2.9e9, 1.4e9, 820e6, 510e6, 340e6, 270e6, 190e6, 120e6], ByteFormat.Size) };

    public static StoragePanelState Storage(StoragePanelState real) =>
        real with { TopProcesses = Rows([6.1e6, 1.2e6, 340e3, 96e3, 41e3, 12e3, 3.5e3, 900], ByteFormat.Rate) };

    public static GpuPanelState Gpu(GpuPanelState real) =>
        real with { TopProcesses = Rows([0.61, 0.07, 0.02], Fmt.Percent) };

    public static BatteryPanelState Battery(BatteryPanelState real)
    {
        var devices = new[] { ("Wireless Mouse", 0.45), ("Keyboard", 0.80), ("Headset", 0.15), ("Game Controller", 0.84) }
            .Select(d => new DeviceBatteryRow(d.Item1, d.Item2, Fmt.Percent(d.Item2), BatteryPanelState.Fill(d.Item2)))
            .ToList();
        return real with { Devices = devices, DevicesVisibility = Visibility.Visible, EmptyVisibility = Visibility.Collapsed };
    }
}
