using System.Windows;
using System.Windows.Media;
using WinStats.Services;

namespace WinStats.Views;

public sealed record DeviceBatteryRow(string Name, double Charge, string Text, Brush Fill);

/// <summary>Everything the battery panel shows, already formatted.</summary>
public sealed record BatteryPanelState(
    string Status, string Remaining, string Health, string Cycles, string Power,
    IReadOnlyList<DeviceBatteryRow> Devices,
    Visibility SystemVisibility, Visibility DevicesVisibility, Visibility EmptyVisibility)
{
    /// <summary>A battery is the other way round from a load: low is bad. 0 fine, 1 low (from 20 %), 2 nearly empty (from 10 %).</summary>
    public static int Level(double charge) => charge <= 0.10 ? 2 : charge <= 0.20 ? 1 : 0;

    public static Brush Fill(double charge)
    {
        Theme t = Theme.Current;
        return Level(charge) switch { 2 => t.Critical, 1 => t.Warning, _ => t.Online };
    }

    public static BatteryPanelState From(BatterySnapshot s)
    {
        SystemBattery? b = s.System;
        var devices = s.Devices.Select(d => new DeviceBatteryRow(d.Name, d.Charge, Fmt.Percent(d.Charge), Fill(d.Charge))).ToList();

        string status = b is null ? "" : Loc.T(b.Charging ? "Battery_Charging" : b.PluggedIn ? "Battery_PluggedIn" : "Battery_OnBattery");
        return new BatteryPanelState(
            Status: status,
            Remaining: b?.Remaining is { } r ? Readings.Uptime(r) : "–",
            Health: b?.Health is { } h ? Fmt.Percent(h) : "–",
            Cycles: b?.Cycles is { } c ? Fmt.Count(c) : "–",
            Power: b?.PowerWatts is { } w ? $"{w:0.0} W" : "–",
            Devices: devices,
            SystemVisibility: b is null ? Visibility.Collapsed : Visibility.Visible,
            DevicesVisibility: devices.Count > 0 ? Visibility.Visible : Visibility.Collapsed,
            EmptyVisibility: b is null && devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed);
    }
}

public partial class BatteryPanel : PopupWindow
{
    public BatteryPanel()
    {
        InitializeComponent();
    }

    public void Update(BatteryPanelState state, BatterySnapshot snapshot)
    {
        DataContext = state;
        if (snapshot.System is { } battery)
        {
            Gauge.SetData([new Segment(battery.Charge, BatteryPanelState.Fill(battery.Charge))], Fmt.Percent(battery.Charge));
        }
    }
}
