namespace WinStats.Core;

public static class ByteFormat
{
    // Translated, because French writes octets: "o", "Ko", "Mo", ...
    private static readonly string[] UnitKeys = ["Unit_B", "Unit_KB", "Unit_MB", "Unit_GB", "Unit_TB"];

    /// <summary>
    /// Splits a byte count into a display number (regional number format) and its unit
    /// in the UI language, e.g. ("1.4", "MB") or ("1,4", "Mo").
    /// </summary>
    public static (string Value, string Unit) Split(double bytes)
    {
        if (bytes < 0 || double.IsNaN(bytes)) bytes = 0;
        int i = 0;
        while (bytes >= 1024 && i < UnitKeys.Length - 1)
        {
            bytes /= 1024;
            i++;
        }
        string value = i == 0 || bytes >= 100 ? bytes.ToString("0") : bytes.ToString("0.0");
        return (value, Loc.T(UnitKeys[i]));
    }

    public static string Size(double bytes)
    {
        var (value, unit) = Split(bytes);
        return $"{value} {unit}";
    }

    public static string Rate(double bytesPerSecond) => Size(bytesPerSecond) + "/s";

    /// <summary>At most four characters, for the tray icon: "0", "12K", "1.4M", "230M".</summary>
    public static string Compact(double bytesPerSecond)
    {
        double kb = bytesPerSecond / 1024;
        if (kb < 1) return "0";
        if (kb < 1000) return $"{kb:0}K";
        double mb = kb / 1024;
        if (mb < 10) return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{mb:0.0}M");
        if (mb < 1000) return $"{mb:0}M";
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{mb / 1024:0.0}G");
    }
}
