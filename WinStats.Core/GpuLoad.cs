namespace WinStats.Core;

/// <summary>Usage (0-1) of one engine by one process during the last interval.</summary>
public readonly record struct EngineSample(int Pid, int Engine, string Type, double Usage);

public sealed record GpuLoadResult(
    double Overall, IReadOnlyDictionary<string, double> ByType, IReadOnlyDictionary<int, double> ByPid);

/// <summary>
/// GPU load the way Task Manager computes it: per engine the sum over all processes (capped at 100 %),
/// per engine type the busiest engine of that type, overall the busiest engine.
/// A process's load is its busiest engine.
/// </summary>
public static class GpuLoad
{
    public static GpuLoadResult Aggregate(IEnumerable<EngineSample> samples)
    {
        var engineSum = new Dictionary<int, double>();
        var engineType = new Dictionary<int, string>();
        var byPid = new Dictionary<int, double>();

        foreach (EngineSample s in samples)
        {
            if (!(s.Usage > 0)) continue;
            engineSum[s.Engine] = engineSum.GetValueOrDefault(s.Engine) + s.Usage;
            engineType[s.Engine] = s.Type;
            byPid[s.Pid] = Math.Max(byPid.GetValueOrDefault(s.Pid), s.Usage);
        }

        // Counter instance names come in lower case ("engtype_3d"), so types are matched case-insensitively.
        var byType = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (engine, sum) in engineSum)
        {
            string type = engineType[engine];
            byType[type] = Math.Max(byType.GetValueOrDefault(type), Math.Min(1, sum));
        }

        double overall = byType.Count == 0 ? 0 : byType.Values.Max();
        return new GpuLoadResult(overall, byType, byPid);
    }
}
