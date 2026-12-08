using System.ComponentModel;
using System.Diagnostics;

namespace WinStats.Services;

public sealed record GpuEngineLoad(string Name, double Usage);

public sealed record GpuSnapshot(
    double Usage,
    IReadOnlyList<GpuEngineLoad> Engines,
    long DedicatedUsed,
    long SharedUsed,
    GpuSensors Sensors,
    IReadOnlyList<ProcessValue> TopProcesses);

/// <summary>
/// GPU load the way Task Manager computes it: per engine the sum over all processes,
/// the busiest engine is the overall load. Source: the "GPU Engine" counters.
/// </summary>
public sealed class GpuMonitor
{
    private const int MaxRows = 8;

    // The engine types Task Manager shows by default, with the keys of their translated names.
    private static readonly (string Type, string NameKey)[] ShownEngines =
    [
        ("3D", "Gpu_Engine3D"), ("Copy", "Gpu_EngineCopy"), ("VideoDecode", "Gpu_EngineDecode"), ("VideoEncode", "Gpu_EngineEncode"),
    ];

    private readonly PerformanceCounterCategory? _engines;
    private readonly PerformanceCounterCategory? _memory;
    private InstanceDataCollectionCollection? _previous;

    public GpuMonitor()
    {
        try
        {
            Adapter = GpuInterop.EnumerateAdapters().FirstOrDefault();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Adapter = null;
        }

        if (PerformanceCounterCategory.Exists("GPU Engine")) _engines = new PerformanceCounterCategory("GPU Engine");
        if (PerformanceCounterCategory.Exists("GPU Adapter Memory")) _memory = new PerformanceCounterCategory("GPU Adapter Memory");
    }

    /// <summary>The GPU with the most dedicated memory; null without a hardware GPU.</summary>
    public GpuAdapter? Adapter { get; }

    public History UsageHistory { get; } = new();

    /// <summary>Call about once per second, off the UI thread.</summary>
    public GpuSnapshot Sample(IReadOnlyList<ProcessEntry> processes)
    {
        if (Adapter is null) return new GpuSnapshot(0, [], 0, 0, default, []);
        string luid = Adapter.CounterLuid;

        InstanceDataCollectionCollection? current = Read(_engines);
        InstanceDataCollectionCollection? previous = _previous;
        _previous = current;

        var samples = new List<EngineSample>();
        InstanceDataCollection? now = current?["Utilization Percentage"];
        InstanceDataCollection? before = previous?["Utilization Percentage"];
        if (now is not null && before is not null)
        {
            foreach (string instance in now.Keys)
            {
                if (!CounterInstances.TryParseGpuEngine(instance, out GpuEngineInstance e)) continue;
                if (!e.Luid.Equals(luid, StringComparison.OrdinalIgnoreCase)) continue;
                InstanceData? old = before[instance];
                if (old is null) continue;

                float value = CounterSample.Calculate(old.Sample, now[instance]!.Sample);
                if (float.IsFinite(value) && value > 0) samples.Add(new EngineSample(e.Pid, e.Engine, e.Type, value / 100.0));
            }
        }

        GpuLoadResult load = GpuLoad.Aggregate(samples);
        var engines = ShownEngines.Select(e => new GpuEngineLoad(Loc.T(e.NameKey), load.ByType.GetValueOrDefault(e.Type))).ToList();
        double overall = load.Overall;

        long dedicated = 0, shared = 0;
        InstanceDataCollectionCollection? memory = Read(_memory);
        if (memory is not null)
        {
            foreach (InstanceData data in memory["Dedicated Usage"]?.Values.Cast<InstanceData>() ?? [])
            {
                if (data.InstanceName.StartsWith(luid, StringComparison.OrdinalIgnoreCase)) dedicated += data.RawValue;
            }
            foreach (InstanceData data in memory["Shared Usage"]?.Values.Cast<InstanceData>() ?? [])
            {
                if (data.InstanceName.StartsWith(luid, StringComparison.OrdinalIgnoreCase)) shared += data.RawValue;
            }
        }

        GpuSensors sensors;
        try
        {
            sensors = GpuInterop.ReadSensors(Adapter);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            sensors = default;
        }

        UsageHistory.Add(overall);
        return new GpuSnapshot(overall, engines, dedicated, shared, sensors, TopProcesses(load.ByPid, processes));
    }

    private static IReadOnlyList<ProcessValue> TopProcesses(IReadOnlyDictionary<int, double> usageByPid, IReadOnlyList<ProcessEntry> processes)
    {
        if (usageByPid.Count == 0) return [];
        var names = new Dictionary<int, string>(processes.Count);
        foreach (ProcessEntry p in processes) names[p.Pid] = p.Name;

        return TopList.GroupByName(
                usageByPid.Select(u => new NamedValue(names.GetValueOrDefault(u.Key, $"PID {u.Key}"), u.Key, u.Value)),
                MaxRows, minimum: 0.001)
            .Select(g => new ProcessValue(g.Name, ProcessIcons.ForPid(g.Pid), Math.Min(1, g.Value)))
            .ToList();
    }

    private static InstanceDataCollectionCollection? Read(PerformanceCounterCategory? category)
    {
        if (category is null) return null;
        try
        {
            return category.ReadCategory();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }
}
