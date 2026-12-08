using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WinStats.Services;

public sealed record CoreLoad(int Index, bool IsEfficiency, double Usage);

public sealed record CpuSnapshot(
    double Total,
    double System,
    double User,
    double FrequencyMhz,
    double PerformanceCoresUsage,
    double EfficiencyCoresUsage,
    bool IsHybrid,
    IReadOnlyList<CoreLoad> Cores,
    int Processes,
    int Threads,
    int Handles,
    TimeSpan Uptime);

/// <summary>
/// CPU load from the "Processor Information" counters, the same source Task Manager uses
/// ("% Processor Utility", so turbo clocks count as in Task Manager).
/// </summary>
public sealed class CpuMonitor
{
    private const string Category = "Processor Information";

    private readonly PerformanceCounterCategory _category = new(Category);
    private readonly Dictionary<string, bool> _efficiencyByInstance;
    private InstanceDataCollectionCollection? _previous;

    public CpuMonitor()
    {
        Name = ReadName();
        LogicalProcessors = Environment.ProcessorCount;
        _efficiencyByInstance = CoreTopology.EfficiencyByInstance();
        IsHybrid = _efficiencyByInstance.Values.Distinct().Count() > 1;
        PhysicalCores = CoreTopology.PhysicalCoreCount();
        PerformanceCoreCount = CoreTopology.PhysicalCoreCount(efficiency: false);
        EfficiencyCoreCount = CoreTopology.PhysicalCoreCount(efficiency: true);
    }

    public string Name { get; }
    public int LogicalProcessors { get; }
    public int PhysicalCores { get; }
    public int PerformanceCoreCount { get; }
    public int EfficiencyCoreCount { get; }
    public bool IsHybrid { get; }

    public History TotalHistory { get; } = new();
    public History SystemHistory { get; } = new();

    /// <summary>Call about once per second, off the UI thread.</summary>
    public CpuSnapshot Sample(IReadOnlyList<ProcessEntry> processes)
    {
        InstanceDataCollectionCollection current;
        try
        {
            current = _category.ReadCategory();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return Empty(processes);
        }

        InstanceDataCollectionCollection? previous = _previous;
        _previous = current;
        if (previous is null) return Empty(processes);

        double total = Percent(previous, current, "% Processor Utility", "_Total");
        double system = Math.Min(total, Percent(previous, current, "% Privileged Utility", "_Total"));
        // Current clock = base clock (MHz) × "% Processor Performance", which goes above 100 % with turbo.
        double frequency = Value(current, "Processor Frequency", "_Total")
                           * Ratio(previous, current, "% Processor Performance", "_Total");

        var cores = new List<CoreLoad>();
        InstanceDataCollection? utility = current["% Processor Utility"];
        if (utility is not null)
        {
            foreach (string instance in utility.Keys)
            {
                if (instance.Contains("_Total")) continue;
                if (!CounterInstances.TryParseProcessor(instance, out int index)) continue;
                _efficiencyByInstance.TryGetValue(instance, out bool isEfficiency);
                cores.Add(new CoreLoad(index, isEfficiency, Percent(previous, current, "% Processor Utility", instance)));
            }
        }
        cores.Sort((a, b) => a.Index.CompareTo(b.Index));

        double pCores = Average(cores.Where(c => !c.IsEfficiency));
        double eCores = Average(cores.Where(c => c.IsEfficiency));

        TotalHistory.Add(total);
        SystemHistory.Add(system);

        return new CpuSnapshot(
            total, system, Math.Max(0, total - system), frequency, pCores, eCores, IsHybrid, cores,
            processes.Count, processes.Sum(p => p.Threads), processes.Sum(p => p.Handles),
            TimeSpan.FromMilliseconds(Environment.TickCount64));
    }

    private CpuSnapshot Empty(IReadOnlyList<ProcessEntry> processes) =>
        new(0, 0, 0, 0, 0, 0, IsHybrid, [], processes.Count, processes.Sum(p => p.Threads),
            processes.Sum(p => p.Handles), TimeSpan.FromMilliseconds(Environment.TickCount64));

    /// <summary>Usage between two reads, 0-1, capped like Task Manager does.</summary>
    private static double Percent(
        InstanceDataCollectionCollection previous, InstanceDataCollectionCollection current, string counter, string instance) =>
        Math.Clamp(Ratio(previous, current, counter, instance), 0, 1);

    /// <summary>A percentage counter between two reads as a fraction, not capped.</summary>
    private static double Ratio(
        InstanceDataCollectionCollection previous, InstanceDataCollectionCollection current, string counter, string instance)
    {
        InstanceData? before = previous[counter]?[instance];
        InstanceData? after = current[counter]?[instance];
        if (before is null || after is null) return 0;
        float value = CounterSample.Calculate(before.Sample, after.Sample);
        return float.IsFinite(value) && value > 0 ? value / 100.0 : 0;
    }

    private static double Value(InstanceDataCollectionCollection current, string counter, string instance) =>
        current[counter]?[instance]?.RawValue ?? 0;

    private static double Average(IEnumerable<CoreLoad> cores)
    {
        double sum = 0;
        int count = 0;
        foreach (CoreLoad core in cores)
        {
            sum += core.Usage;
            count++;
        }
        return count == 0 ? 0 : sum / count;
    }

    private static string ReadName()
    {
        string? name = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string;
        if (string.IsNullOrWhiteSpace(name)) return Loc.T("Cpu_DefaultName");
        return name.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
    }
}

/// <summary>Which logical processors belong to performance and which to efficiency cores (Intel hybrid CPUs).</summary>
internal static class CoreTopology
{
    private const int RelationProcessorCore = 0;

    /// <summary>Keyed by counter instance name ("group,index"); true for efficiency cores.</summary>
    public static Dictionary<string, bool> EfficiencyByInstance()
    {
        var result = new Dictionary<string, bool>();
        var cores = ReadCores();
        if (cores.Count == 0) return result;

        byte highest = cores.Max(c => c.EfficiencyClass);
        foreach (var core in cores)
        {
            for (int bit = 0; bit < 64; bit++)
            {
                if ((core.Mask & (1UL << bit)) != 0)
                {
                    // A higher efficiency class means a faster core; the highest class are the P-cores.
                    result[$"{core.Group},{bit}"] = core.EfficiencyClass < highest;
                }
            }
        }
        return result;
    }

    public static int PhysicalCoreCount(bool? efficiency = null)
    {
        var cores = ReadCores();
        if (cores.Count == 0) return Environment.ProcessorCount;
        if (efficiency is null) return cores.Count;
        byte highest = cores.Max(c => c.EfficiencyClass);
        return cores.Count(c => (c.EfficiencyClass < highest) == efficiency);
    }

    private static List<(byte EfficiencyClass, ushort Group, ulong Mask)> ReadCores()
    {
        var cores = new List<(byte, ushort, ulong)>();
        uint length = 0;
        GetLogicalProcessorInformationEx(RelationProcessorCore, IntPtr.Zero, ref length);
        if (length == 0) return cores;

        IntPtr buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetLogicalProcessorInformationEx(RelationProcessorCore, buffer, ref length)) return cores;
            int offset = 0;
            while (offset < length)
            {
                IntPtr item = buffer + offset;
                int size = Marshal.ReadInt32(item, 4);
                // PROCESSOR_RELATIONSHIP starts at 8: Flags, EfficiencyClass, Reserved[20], GroupCount, GroupMask[].
                byte efficiencyClass = Marshal.ReadByte(item, 9);
                ulong mask = (ulong)Marshal.ReadInt64(item, 32);
                ushort group = (ushort)Marshal.ReadInt16(item, 40);
                cores.Add((efficiencyClass, group, mask));
                offset += size;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return cores;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr buffer, ref uint length);
}
