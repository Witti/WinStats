using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinStats.Services;

public sealed record MemorySnapshot(
    long Total,
    long InUse,
    long Compressed,
    long Modified,
    long Standby,
    long Free,
    long Available,
    long Committed,
    long CommitLimit,
    long PagedPool,
    long NonPagedPool,
    double Load,
    double HardFaultsPerSecond)
{
    public double UsedFraction => Total == 0 ? 0 : (double)InUse / Total;
}

/// <summary>
/// RAM split the way Task Manager's memory composition shows it: in use, modified, standby (cache), free.
/// </summary>
public sealed class MemoryMonitor
{
    private readonly PerformanceCounterCategory _category = new("Memory");
    private InstanceDataCollectionCollection? _previous;

    public History UsedHistory { get; } = new();

    public long Installed { get; } = ReadInstalled();

    /// <summary>Call about once per second, off the UI thread.</summary>
    public MemorySnapshot Sample(IReadOnlyList<ProcessEntry> processes)
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref status);
        long total = (long)status.ullTotalPhys;
        long available = (long)status.ullAvailPhys;

        long modified = 0, standby = 0, free = available, committed = 0, limit = 0, paged = 0, nonPaged = 0;
        double hardFaults = 0;
        try
        {
            InstanceDataCollectionCollection current = _category.ReadCategory();
            modified = Raw(current, "Modified Page List Bytes");
            standby = Raw(current, "Standby Cache Core Bytes")
                      + Raw(current, "Standby Cache Normal Priority Bytes")
                      + Raw(current, "Standby Cache Reserve Bytes");
            free = Raw(current, "Free & Zero Page List Bytes");
            committed = Raw(current, "Committed Bytes");
            limit = Raw(current, "Commit Limit");
            paged = Raw(current, "Pool Paged Bytes");
            nonPaged = Raw(current, "Pool Nonpaged Bytes");
            if (_previous is not null) hardFaults = Rate(_previous, current, "Pages Input/sec");
            _previous = current;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Counters unavailable: fall back to "available" only.
        }

        long inUse = Math.Max(0, total - modified - standby - free);
        long compressed = processes.FirstOrDefault(p => p.Name == "Memory Compression").PrivateWorkingSet;

        var snapshot = new MemorySnapshot(
            total, inUse, compressed, modified, standby, free, available, committed, limit, paged, nonPaged,
            status.dwMemoryLoad / 100.0, hardFaults);
        UsedHistory.Add(snapshot.UsedFraction);
        return snapshot;
    }

    private static long Raw(InstanceDataCollectionCollection data, string counter)
    {
        InstanceDataCollection? values = data[counter];
        if (values is null) return 0;
        foreach (InstanceData value in values.Values) return value.RawValue;
        return 0;
    }

    private static double Rate(InstanceDataCollectionCollection previous, InstanceDataCollectionCollection current, string counter)
    {
        InstanceData? before = previous[counter]?.Values.Cast<InstanceData>().FirstOrDefault();
        InstanceData? after = current[counter]?.Values.Cast<InstanceData>().FirstOrDefault();
        if (before is null || after is null) return 0;
        float value = CounterSample.Calculate(before.Sample, after.Sample);
        return float.IsFinite(value) ? value : 0;
    }

    private static long ReadInstalled() =>
        GetPhysicallyInstalledSystemMemory(out long kilobytes) ? kilobytes * 1024 : 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    [DllImport("kernel32.dll")]
    private static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);
}
