namespace WinStats.Core;

public enum MemoryPressure { Normal, Elevated, Critical }

/// <summary>Small interpretations and texts shared by the panels.</summary>
public static class Readings
{
    /// <summary>
    /// Windows has no single "memory pressure" figure; memory load and how full the commit charge is come closest.
    /// Elevated from 80 %, critical from 90 % of either.
    /// </summary>
    public static MemoryPressure ClassifyMemory(double load, long committed, long commitLimit)
    {
        double commit = commitLimit <= 0 ? 0 : (double)committed / commitLimit;
        double worst = Math.Max(load, commit);
        return worst >= 0.9 ? MemoryPressure.Critical : worst >= 0.8 ? MemoryPressure.Elevated : MemoryPressure.Normal;
    }

    public static string MemoryPressureText(MemoryPressure pressure) => pressure switch
    {
        MemoryPressure.Critical => "Kritisch",
        MemoryPressure.Elevated => "Erhöht",
        _ => "Normal",
    };

    /// <summary>"4 T 10 Std", "3 Std 5 Min" or "12 Min".</summary>
    public static string Uptime(TimeSpan span) =>
        span.TotalDays >= 1 ? $"{(int)span.TotalDays} T {span.Hours} Std" :
        span.TotalHours >= 1 ? $"{span.Hours} Std {span.Minutes} Min" :
        $"{span.Minutes} Min";

    /// <summary>Load level for the taskbar colours: 0 normal, 1 warning (from 75 %), 2 critical (from 90 %).</summary>
    public static int LoadLevel(double load) => load >= 0.9 ? 2 : load >= 0.75 ? 1 : 0;
}
