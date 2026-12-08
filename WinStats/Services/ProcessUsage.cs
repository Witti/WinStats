using System.Diagnostics;
using System.Windows.Media;

namespace WinStats.Services;

public sealed record ProcessValue(string Name, ImageSource? Icon, double Value);

/// <summary>
/// Top processes by CPU, by memory and by I/O. Processes of one program (browser tabs, helpers)
/// are added up into one row, like Task Manager's app groups.
/// </summary>
public sealed class ProcessUsage
{
    private const int MaxRows = 8;
    private static readonly HashSet<string> Hidden = [SystemProcesses.IdleProcessName];

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly int _processors = Environment.ProcessorCount;

    // A process is identified by pid plus start time, so a reused pid does not inherit old counters.
    private readonly CounterDeltas<(int Pid, long Created)> _cpu = new();
    private readonly CounterDeltas<(int Pid, long Created)> _io = new();
    private TimeSpan _lastCpu, _lastIo;

    /// <summary>CPU share of each program (0-1 of the whole machine) since the previous call.</summary>
    public IReadOnlyList<ProcessValue> TopCpu(IReadOnlyList<ProcessEntry> processes)
    {
        double elapsedTicks = Elapsed(ref _lastCpu).TotalSeconds * TimeSpan.TicksPerSecond * _processors;
        var values = new List<NamedValue>();
        foreach (ProcessEntry p in processes)
        {
            long? delta = _cpu.Record((p.Pid, p.CreateTime), p.CpuTime);
            if (delta is { } d && elapsedTicks > 0 && !Hidden.Contains(p.Name)) values.Add(new NamedValue(p.Name, p.Pid, d / elapsedTicks));
        }
        _cpu.EndRound();
        return ToRows(TopList.GroupByName(values, MaxRows), v => Math.Min(1, v));
    }

    /// <summary>Bytes read plus written per second and program since the previous call.</summary>
    public IReadOnlyList<ProcessValue> TopIo(IReadOnlyList<ProcessEntry> processes)
    {
        double seconds = Elapsed(ref _lastIo).TotalSeconds;
        var values = new List<NamedValue>();
        foreach (ProcessEntry p in processes)
        {
            long? delta = _io.Record((p.Pid, p.CreateTime), p.ReadBytes + p.WriteBytes);
            if (delta is > 0 && seconds > 0 && !Hidden.Contains(p.Name)) values.Add(new NamedValue(p.Name, p.Pid, delta.Value / seconds));
        }
        _io.EndRound();
        return ToRows(TopList.GroupByName(values, MaxRows), v => v);
    }

    /// <summary>Private working set per program, in bytes (Task Manager's "Memory" column).</summary>
    public static IReadOnlyList<ProcessValue> TopMemory(IReadOnlyList<ProcessEntry> processes) =>
        ToRows(TopList.GroupByName(
            processes.Where(p => !Hidden.Contains(p.Name)).Select(p => new NamedValue(p.Name, p.Pid, p.PrivateWorkingSet)),
            MaxRows), v => v);

    private TimeSpan Elapsed(ref TimeSpan last)
    {
        TimeSpan now = _clock.Elapsed;
        TimeSpan elapsed = now - last;
        last = now;
        return elapsed;
    }

    private static IReadOnlyList<ProcessValue> ToRows(IReadOnlyList<NamedValue> groups, Func<double, double> value) =>
        groups.Select(g => new ProcessValue(g.Name, ProcessIcons.ForPid(g.Pid), value(g.Value))).ToList();
}
