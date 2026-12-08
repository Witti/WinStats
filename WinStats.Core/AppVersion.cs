namespace WinStats.Core;

/// <summary>Version numbers as they appear in builds ("1.0.7+abc123", "0.0.0-dev") and release tags ("v1.0.8").</summary>
public static class AppVersion
{
    /// <summary>The numeric part of a version or tag; null when there is none.</summary>
    public static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string s = text.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(['+', '-', ' ']);
        if (cut >= 0) s = s[..cut];
        if (s.Length == 0) return null;
        if (!s.Contains('.')) s += ".0";
        return Version.TryParse(s, out Version? version) ? Normalize(version) : null;
    }

    /// <summary>Local builds without a release number; they neither check for updates nor offer to install themselves.</summary>
    public static bool IsDevBuild(string? version) =>
        version is null || version.Contains("-dev", StringComparison.OrdinalIgnoreCase) || Parse(version) is not { } v || v == new Version(0, 0, 0, 0);

    public static bool IsNewer(string? current, string? candidate) =>
        Parse(current) is { } have && Parse(candidate) is { } offered && offered > have;

    /// <summary>The version without build metadata, for display: "1.0.7+abc123" becomes "1.0.7".</summary>
    public static string Display(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational)) return "0.0.0";
        int plus = informational.IndexOf('+');
        return plus >= 0 ? informational[..plus] : informational;
    }

    // "1.0" and "1.0.0.0" are the same version; Version treats missing parts as -1.
    private static Version Normalize(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
