namespace WinStats.Core;

public enum MemoryPressure { Normal, Elevated, Critical }

/// <summary>Small interpretations and texts shared by the panels, in the UI language.</summary>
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
        MemoryPressure.Critical => Loc.T("Pressure_Critical"),
        MemoryPressure.Elevated => Loc.T("Pressure_Elevated"),
        _ => Loc.T("Pressure_Normal"),
    };

    /// <summary>The two largest units, e.g. "4 d 10 h", "3 h 5 min" or "12 min" in English.</summary>
    public static string Uptime(TimeSpan span) =>
        span.TotalDays >= 1 ? Loc.F("Uptime_Days", (int)span.TotalDays, span.Hours) :
        span.TotalHours >= 1 ? Loc.F("Uptime_Hours", span.Hours, span.Minutes) :
        Loc.F("Uptime_Minutes", span.Minutes);

    /// <summary>Load level for the taskbar colours: 0 normal, 1 warning (from 75 %), 2 critical (from 90 %).</summary>
    public static int LoadLevel(double load) => load >= 0.9 ? 2 : load >= 0.75 ? 1 : 0;
}
