namespace WinStats.Core;

/// <summary>A value of one process; for a group, Pid is the process with the largest single value.</summary>
public readonly record struct NamedValue(string Name, int Pid, double Value);

public static class TopList
{
    /// <summary>
    /// Adds up the values of processes with the same name (browser tabs, helpers), like Task Manager's app groups,
    /// and returns the largest groups first. Groups below <paramref name="minimum"/> are left out.
    /// </summary>
    public static IReadOnlyList<NamedValue> GroupByName(IEnumerable<NamedValue> items, int max, double minimum = double.NegativeInfinity)
    {
        var groups = new Dictionary<string, (double Sum, int Pid, double Best)>();
        foreach (NamedValue item in items)
        {
            if (groups.TryGetValue(item.Name, out var g))
            {
                groups[item.Name] = item.Value > g.Best
                    ? (g.Sum + item.Value, item.Pid, item.Value)
                    : (g.Sum + item.Value, g.Pid, g.Best);
            }
            else
            {
                groups[item.Name] = (item.Value, item.Pid, item.Value);
            }
        }

        return groups
            .Where(g => g.Value.Sum >= minimum)
            .OrderByDescending(g => g.Value.Sum)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .Select(g => new NamedValue(g.Key, g.Value.Pid, g.Value.Sum))
            .ToList();
    }
}
