using System.Windows;
using System.Windows.Media;
using WinStats.Services;

namespace WinStats.Views;

public sealed record SensorRow(string Name, string Value, Brush Brush);

public sealed record SensorGroupRows(string Name, IReadOnlyList<SensorRow> Rows);

/// <summary>Everything the sensors panel shows, already formatted.</summary>
public sealed record SensorsPanelState(
    IReadOnlyList<SensorGroupRows> Groups, string Status, Visibility StatusVisibility, string Hint, Visibility HintVisibility)
{
    public static SensorsPanelState From(SensorSnapshot s)
    {
        Theme t = Theme.Current;
        var groups = s.Groups.Select(g => new SensorGroupRows(g.Name, g.Readings.Select(r => Row(r, t)).ToList())).ToList();

        string status = s.Loading ? Loc.T("Sensors_Loading") : groups.Count == 0 ? Loc.T("Sensors_None") : "";

        // Say what is missing and what would bring it, instead of leaving gaps unexplained.
        var hints = new List<string>();
        if (!s.Loading && s.CpuTemperatureMissing) hints.Add(Loc.T("Sensors_HintCpu"));
        if (!s.Loading && s.StorageMissing && !s.IsElevated) hints.Add(Loc.T("Sensors_HintStorage"));
        string hint = string.Join(" ", hints);

        return new SensorsPanelState(groups,
            status, status.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
            hint, hint.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
    }

    private static SensorRow Row(SensorReading r, Theme t) => r.Kind switch
    {
        SensorKind.Temperature => new SensorRow(r.Name, $"{r.Value:0} °C", r.Value >= 90 ? t.Critical : r.Value >= 80 ? t.Warning : t.Text),
        SensorKind.Fan => new SensorRow(r.Name, Loc.F("Gpu_FanRpm", r.Value), t.Text),
        SensorKind.Voltage => new SensorRow(r.Name, $"{r.Value:0.000} V", t.Text),
        SensorKind.Power => new SensorRow(r.Name, $"{r.Value:0.0} W", t.Text),
        // Remaining life of a drive: low is bad.
        _ => new SensorRow(r.Name, Fmt.Percent(r.Value / 100), r.Value <= 10 ? t.Critical : r.Value <= 25 ? t.Warning : t.Text),
    };
}

public partial class SensorsPanel : PopupWindow
{
    public SensorsPanel()
    {
        InitializeComponent();
    }

    public void Update(SensorsPanelState state) => DataContext = state;
}
