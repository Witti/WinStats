using System.Globalization;
using System.Resources;

[assembly: NeutralResourcesLanguage("en")]

namespace WinStats.Core;

/// <summary>
/// Translated UI texts. The language follows the Windows display language (CurrentUICulture);
/// English is used for every language without its own translation.
/// </summary>
public static class Loc
{
    /// <summary>Languages with a translation; the first one is the fallback.</summary>
    public static readonly IReadOnlyList<string> Languages = ["en", "de", "fr", "es"];

    private static readonly ResourceManager Resources = new("WinStats.Core.Resources.Strings", typeof(Loc).Assembly);

    /// <summary>The text for <paramref name="key"/>; a missing key shows up as "[key]" instead of failing.</summary>
    public static string T(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? $"[{key}]";

    /// <summary>The text for <paramref name="key"/> with placeholders filled in, numbers in the regional format.</summary>
    public static string F(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);
}
