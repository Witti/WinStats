using System.Globalization;

namespace WinStats.Tests;

/// <summary>
/// Sets the UI language (texts) and the regional format (numbers) for the current test and restores them afterwards,
/// so results do not depend on the language of the machine or CI runner.
/// </summary>
internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

    private CultureScope(string uiLanguage, string format)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(uiLanguage);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(format);
    }

    /// <summary>Texts in <paramref name="uiLanguage"/>; numbers in <paramref name="format"/>, by default the same.</summary>
    public static CultureScope Of(string uiLanguage, string? format = null) => new(uiLanguage, format ?? uiLanguage);

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }
}
