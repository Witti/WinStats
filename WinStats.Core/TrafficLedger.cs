using System.Globalization;
using System.Text.Json;

namespace WinStats.Core;

/// <summary>Bytes of one day; Apps maps a program name to [uploaded, downloaded].</summary>
public sealed class TrafficDay
{
    public long Up { get; set; }
    public long Down { get; set; }
    public Dictionary<string, long[]> Apps { get; set; } = new();
}

public readonly record struct TrafficTotal(long Up, long Down)
{
    public long Sum => Up + Down;
}

/// <summary>
/// Network traffic per day, kept across restarts: totals, and per program where that is known
/// (per-process traffic needs administrator rights). Not thread-safe; use it from one thread.
/// </summary>
public sealed class TrafficLedger
{
    /// <summary>Keyed by date as yyyy-MM-dd, so the stored file reads naturally and sorts by date.</summary>
    public SortedDictionary<string, TrafficDay> Days { get; set; } = new(StringComparer.Ordinal);

    public void Add(DateOnly day, long up, long down)
    {
        if (up <= 0 && down <= 0) return;
        TrafficDay entry = Entry(day);
        entry.Up += Math.Max(0, up);
        entry.Down += Math.Max(0, down);
    }

    public void AddApp(DateOnly day, string app, long up, long down)
    {
        if (string.IsNullOrWhiteSpace(app) || (up <= 0 && down <= 0)) return;
        Dictionary<string, long[]> apps = Entry(day).Apps;
        if (!apps.TryGetValue(app, out long[]? bytes) || bytes.Length != 2) apps[app] = bytes = new long[2];
        bytes[0] += Math.Max(0, up);
        bytes[1] += Math.Max(0, down);
    }

    public TrafficTotal Day(DateOnly day) =>
        Days.TryGetValue(Key(day), out TrafficDay? entry) ? new TrafficTotal(entry.Up, entry.Down) : default;

    /// <summary>Total of the calendar month that <paramref name="day"/> is in.</summary>
    public TrafficTotal Month(DateOnly day)
    {
        long up = 0, down = 0;
        foreach (var (_, entry) in InMonth(day))
        {
            up += entry.Up;
            down += entry.Down;
        }
        return new TrafficTotal(up, down);
    }

    /// <summary>The last <paramref name="count"/> days ending with <paramref name="today"/>, oldest first; days without traffic are zero.</summary>
    public IReadOnlyList<TrafficTotal> LastDays(DateOnly today, int count) =>
        Enumerable.Range(0, count).Select(i => Day(today.AddDays(i - count + 1))).ToList();

    /// <summary>The programs with the most traffic in the month of <paramref name="day"/>.</summary>
    public IReadOnlyList<(string App, TrafficTotal Total)> TopApps(DateOnly day, int max)
    {
        var sums = new Dictionary<string, (long Up, long Down)>();
        foreach (var (_, entry) in InMonth(day))
        {
            foreach (var (app, bytes) in entry.Apps)
            {
                if (bytes.Length != 2) continue;
                sums.TryGetValue(app, out var sum);
                sums[app] = (sum.Up + bytes[0], sum.Down + bytes[1]);
            }
        }
        return sums
            .Select(s => (s.Key, new TrafficTotal(s.Value.Up, s.Value.Down)))
            .OrderByDescending(s => s.Item2.Sum)
            .ThenBy(s => s.Key, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// Keeps the file small: drops days older than <paramref name="keepDays"/> and, for days before today,
    /// all but the <paramref name="appsPerDay"/> busiest programs.
    /// </summary>
    public void Prune(DateOnly today, int keepDays = 400, int appsPerDay = 40)
    {
        string oldest = Key(today.AddDays(-keepDays)), current = Key(today);
        foreach (string key in Days.Keys.Where(k => string.CompareOrdinal(k, oldest) < 0).ToList()) Days.Remove(key);

        foreach (var (key, entry) in Days)
        {
            if (key == current || entry.Apps.Count <= appsPerDay) continue;
            entry.Apps = entry.Apps
                .OrderByDescending(a => a.Value.Sum())
                .Take(appsPerDay)
                .ToDictionary(a => a.Key, a => a.Value);
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>A missing or damaged file starts a new ledger rather than failing.</summary>
    public static TrafficLedger FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new TrafficLedger();
        try
        {
            TrafficLedger? ledger = JsonSerializer.Deserialize<TrafficLedger>(json);
            if (ledger?.Days is null) return new TrafficLedger();
            // The comparer is not stored, and a hand-edited file may hold keys that are not dates.
            var days = new SortedDictionary<string, TrafficDay>(StringComparer.Ordinal);
            foreach (var (key, entry) in ledger.Days)
            {
                if (entry is not null && DateOnly.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                {
                    entry.Apps ??= new Dictionary<string, long[]>();
                    days[key] = entry;
                }
            }
            return new TrafficLedger { Days = days };
        }
        catch (JsonException)
        {
            return new TrafficLedger();
        }
    }

    private IEnumerable<KeyValuePair<string, TrafficDay>> InMonth(DateOnly day)
    {
        string prefix = day.ToString("yyyy-MM-", CultureInfo.InvariantCulture);
        return Days.Where(d => d.Key.StartsWith(prefix, StringComparison.Ordinal));
    }

    private TrafficDay Entry(DateOnly day)
    {
        string key = Key(day);
        if (!Days.TryGetValue(key, out TrafficDay? entry)) Days[key] = entry = new TrafficDay();
        return entry;
    }

    private static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
