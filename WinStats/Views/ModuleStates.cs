using System.Windows;
using WinStats.Services;

namespace WinStats.Views;

public sealed record ValueRow(string Name, System.Windows.Media.ImageSource? Icon, string Value);

internal static class Fmt
{
    public static string Percent(double fraction) => $"{fraction * 100:0} %";

    public static string Count(long value) => value.ToString("N0");
}

/// <summary>Everything the CPU panel shows, already formatted.</summary>
public sealed record CpuPanelState(
    string Name,
    string Frequency,
    string Cores,
    string Uptime,
    string System,
    string User,
    string Idle,
    string PerformanceCores,
    string EfficiencyCores,
    Visibility HybridVisibility,
    string Processes,
    string Threads,
    string Handles,
    IReadOnlyList<ValueRow> TopProcesses)
{
    public static CpuPanelState From(CpuMonitor cpu, CpuSnapshot s, IReadOnlyList<ProcessValue> top)
    {
        string cores = cpu.IsHybrid
            ? $"{cpu.PerformanceCoreCount} P + {cpu.EfficiencyCoreCount} E · {cpu.LogicalProcessors} Threads"
            : $"{cpu.PhysicalCores} Kerne · {cpu.LogicalProcessors} Threads";

        return new CpuPanelState(
            Name: cpu.Name,
            Frequency: s.FrequencyMhz > 0 ? $"{s.FrequencyMhz / 1000:0.00} GHz" : "–",
            Cores: cores,
            Uptime: Readings.Uptime(s.Uptime),
            System: Fmt.Percent(s.System),
            User: Fmt.Percent(s.User),
            Idle: Fmt.Percent(1 - s.Total),
            PerformanceCores: Fmt.Percent(s.PerformanceCoresUsage),
            EfficiencyCores: Fmt.Percent(s.EfficiencyCoresUsage),
            HybridVisibility: s.IsHybrid ? Visibility.Visible : Visibility.Collapsed,
            Processes: Fmt.Count(s.Processes),
            Threads: Fmt.Count(s.Threads),
            Handles: Fmt.Count(s.Handles),
            TopProcesses: top.Select(p => new ValueRow(p.Name, p.Icon, $"{p.Value * 100:0.0} %")).ToList());
    }
}

public sealed record VolumeRow(string Title, string FreeText, string Details, string Status, double Used, System.Windows.Media.Brush Fill);

/// <summary>Everything the storage panel shows, already formatted.</summary>
public sealed record StoragePanelState(
    string Read,
    string Write,
    string Active,
    string SystemDrive,
    string TotalRead,
    string TotalWritten,
    IReadOnlyList<VolumeRow> Volumes,
    IReadOnlyList<ValueRow> TopProcesses)
{
    public static StoragePanelState From(StorageSnapshot s, IReadOnlyList<ProcessValue> top,
        System.Windows.Media.Brush normal, System.Windows.Media.Brush warning, System.Windows.Media.Brush critical)
    {
        string systemLetter = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd(':');
        var volumes = s.Volumes.Select(v =>
        {
            string title = string.IsNullOrWhiteSpace(v.Label) ? $"{v.Letter}:" : $"{v.Letter}:  {v.Label}";
            // Model and type on the left (may be trimmed), health and activity on the right (always visible).
            string details = string.Join(" · ", new[] { v.DiskKind, v.DiskName }.Where(t => t.Length > 0 && t != "–"));
            string status = v.Health.Length > 0 ? $"{v.Health} · {Fmt.Percent(v.Active)} aktiv" : $"{Fmt.Percent(v.Active)} aktiv";
            var fill = v.UsedFraction >= 0.9 ? critical : v.UsedFraction >= 0.8 ? warning : normal;
            return new VolumeRow(title, $"{ByteFormat.Size(v.Free)} frei von {ByteFormat.Size(v.Size)}", details, status, v.UsedFraction, fill);
        }).ToList();

        return new StoragePanelState(
            Read: ByteFormat.Rate(s.ReadRate),
            Write: ByteFormat.Rate(s.WriteRate),
            Active: Fmt.Percent(s.MaxActive),
            SystemDrive: $"{systemLetter}:",
            TotalRead: ByteFormat.Size(s.TotalRead),
            TotalWritten: ByteFormat.Size(s.TotalWritten),
            Volumes: volumes,
            TopProcesses: top.Select(p => new ValueRow(p.Name, p.Icon, ByteFormat.Rate(p.Value))).ToList());
    }
}

public sealed record EngineRow(string Name, double Usage, string Text);

/// <summary>Everything the GPU panel shows, already formatted.</summary>
public sealed record GpuPanelState(
    string Name,
    string Temperature,
    string CoreClock,
    string MemoryClock,
    string Fan,
    string Power,
    string Dedicated,
    double DedicatedFraction,
    string Shared,
    IReadOnlyList<EngineRow> Engines,
    IReadOnlyList<ValueRow> TopProcesses,
    Visibility ContentVisibility,
    Visibility MissingVisibility)
{
    public static GpuPanelState From(GpuMonitor monitor, GpuSnapshot s)
    {
        GpuAdapter? adapter = monitor.Adapter;
        GpuSensors sensors = s.Sensors;
        long dedicatedTotal = adapter?.DedicatedMemory ?? 0;

        return new GpuPanelState(
            Name: adapter?.Name ?? "Keine Grafikkarte",
            Temperature: sensors.TemperatureC is { } t ? $"{t:0} °C" : "–",
            CoreClock: sensors.CoreClockMhz is { } c ? $"{c:0} MHz" : "–",
            MemoryClock: sensors.MemoryClockMhz is { } m ? $"{m:0} MHz" : "–",
            Fan: sensors.FanRpm is { } f ? $"{f:N0} U/min" : "steht / –",
            Power: sensors.PowerFraction is { } p ? Fmt.Percent(p) : "–",
            Dedicated: $"{ByteFormat.Size(s.DedicatedUsed)} / {ByteFormat.Size(dedicatedTotal)}",
            DedicatedFraction: dedicatedTotal == 0 ? 0 : (double)s.DedicatedUsed / dedicatedTotal,
            Shared: $"{ByteFormat.Size(s.SharedUsed)} / {ByteFormat.Size(adapter?.SharedMemory ?? 0)}",
            Engines: s.Engines.Select(e => new EngineRow(e.Name, e.Usage, Fmt.Percent(e.Usage))).ToList(),
            TopProcesses: s.TopProcesses.Select(p => new ValueRow(p.Name, p.Icon, Fmt.Percent(p.Value))).ToList(),
            ContentVisibility: adapter is null ? Visibility.Collapsed : Visibility.Visible,
            MissingVisibility: adapter is null ? Visibility.Visible : Visibility.Collapsed);
    }
}

/// <summary>Everything the RAM panel shows, already formatted.</summary>
public sealed record MemoryPanelState(
    string Used,
    string Total,
    string Available,
    string Compressed,
    string Pressure,
    string InUse,
    string Modified,
    string Standby,
    string Free,
    string Committed,
    string PagedPool,
    string NonPagedPool,
    string HardFaults,
    string Installed,
    IReadOnlyList<ValueRow> TopProcesses)
{
    public static MemoryPanelState From(MemoryMonitor monitor, MemorySnapshot s, IReadOnlyList<ProcessValue> top)
    {
        string pressure = Readings.MemoryPressureText(Readings.ClassifyMemory(s.Load, s.Committed, s.CommitLimit));

        return new MemoryPanelState(
            Used: ByteFormat.Size(s.InUse),
            Total: ByteFormat.Size(s.Total),
            Available: ByteFormat.Size(s.Available),
            Compressed: ByteFormat.Size(s.Compressed),
            Pressure: pressure,
            InUse: ByteFormat.Size(s.InUse),
            Modified: ByteFormat.Size(s.Modified),
            Standby: ByteFormat.Size(s.Standby),
            Free: ByteFormat.Size(s.Free),
            Committed: $"{ByteFormat.Size(s.Committed)} / {ByteFormat.Size(s.CommitLimit)}",
            PagedPool: ByteFormat.Size(s.PagedPool),
            NonPagedPool: ByteFormat.Size(s.NonPagedPool),
            HardFaults: $"{s.HardFaultsPerSecond:0}/s",
            Installed: monitor.Installed > 0 ? ByteFormat.Size(monitor.Installed) : "–",
            TopProcesses: top.Select(p => new ValueRow(p.Name, p.Icon, ByteFormat.Size(p.Value))).ToList());
    }
}
