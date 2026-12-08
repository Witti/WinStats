using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WinStats.Tests;

/// <summary>
/// Keeps the translations complete: every language has every text, placeholders match,
/// and every key the app uses exists. A missing translation fails here instead of showing "[Key]" in the app.
/// </summary>
public partial class LocalizationTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string ResourceDir = Path.Combine(RepoRoot, "WinStats.Core", "Resources");

    public static TheoryData<string> Translations => new() { "de", "fr", "es" };

    [Fact]
    public void English_is_the_neutral_language_and_has_texts()
    {
        Dictionary<string, string> english = ReadResx("Strings.resx");
        Assert.NotEmpty(english);
        Assert.All(english, e => Assert.False(string.IsNullOrWhiteSpace(e.Value), $"{e.Key} is empty"));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Every_language_has_exactly_the_english_keys(string language)
    {
        var english = ReadResx("Strings.resx").Keys.ToHashSet();
        var translated = ReadResx($"Strings.{language}.resx").Keys.ToHashSet();

        Assert.Empty(english.Except(translated)); // missing translations
        Assert.Empty(translated.Except(english)); // leftovers without an English text
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Translations_are_filled_and_keep_the_placeholders(string language)
    {
        Dictionary<string, string> english = ReadResx("Strings.resx");
        Dictionary<string, string> translated = ReadResx($"Strings.{language}.resx");

        foreach (var (key, text) in translated)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), $"{language}: {key} is empty");
            Assert.True(
                Placeholders(english[key]).SetEquals(Placeholders(text)),
                $"{language}: {key} has other placeholders than English (\"{english[key]}\" vs \"{text}\")");
        }
    }

    [Fact]
    public void Every_key_used_in_the_app_exists()
    {
        var known = ReadResx("Strings.resx").Keys.ToHashSet();
        var used = UsedKeys().ToList();

        Assert.NotEmpty(used);
        Assert.All(used, u => Assert.True(known.Contains(u.Key), $"{u.File} uses unknown key {u.Key}"));
    }

    [Theory]
    [InlineData("en", "Memory_Title", "Memory")]
    [InlineData("de", "Memory_Title", "Arbeitsspeicher")]
    [InlineData("fr", "Memory_Title", "Mémoire")]
    [InlineData("es", "Memory_Title", "Memoria")]
    [InlineData("de-AT", "Network_Title", "Netzwerk")] // regional variants use their language
    [InlineData("it", "Network_Title", "Network")]     // languages without a translation fall back to English
    public void Texts_follow_the_ui_language(string language, string key, string expected)
    {
        using var _ = CultureScope.Of(language);
        Assert.Equal(expected, Loc.T(key));
    }

    [Fact]
    public void Unknown_keys_are_visible_instead_of_failing()
    {
        Assert.Equal("[No_Such_Key]", Loc.T("No_Such_Key"));
    }

    [Fact]
    public void Formatted_texts_use_the_regional_number_format()
    {
        using var _ = CultureScope.Of("en");
        Assert.Equal("12%", Loc.F("Format_Percent", 12.4));
        using var __ = CultureScope.Of("de");
        Assert.Equal("12 %", Loc.F("Format_Percent", 12.4));
    }

    // Keys appear as {views:Tr Key} in XAML, as Loc.T("Key") / Loc.F("Key", ...) in C#,
    // and as "Palette_..." name keys in the theme's palette list.
    [GeneratedRegex(@"\{views:Tr (\w+)\}|Loc\.[TF]\(""(\w+)""|""(Palette_\w+)""|\(""\w+"", ""(Gpu_\w+)""\)")]
    private static partial Regex KeyUsage();

    private static IEnumerable<(string File, string Key)> UsedKeys()
    {
        string appDir = Path.Combine(RepoRoot, "WinStats");
        string coreDir = Path.Combine(RepoRoot, "WinStats.Core");
        var files = Directory.EnumerateFiles(appDir, "*.*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(coreDir, "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".xaml"))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

        foreach (string file in files)
        {
            foreach (Match m in KeyUsage().Matches(File.ReadAllText(file)))
            {
                string key = m.Groups.Values.Skip(1).First(g => g.Success).Value;
                yield return (Path.GetFileName(file), key);
            }
        }
    }

    [GeneratedRegex(@"\{(\d+)")]
    private static partial Regex Placeholder();

    private static HashSet<string> Placeholders(string text) =>
        Placeholder().Matches(text).Select(m => m.Groups[1].Value).ToHashSet();

    private static Dictionary<string, string> ReadResx(string file) =>
        XDocument.Load(Path.Combine(ResourceDir, file)).Root!
            .Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "");

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WinStats.sln"))) return dir.FullName;
        }
        throw new InvalidOperationException("WinStats.sln not found above " + AppContext.BaseDirectory);
    }
}
