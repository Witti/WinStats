namespace WinStats.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("1.0.7", "1.0.7.0")]
    [InlineData("v1.0.8", "1.0.8.0")]
    [InlineData("V2.1", "2.1.0.0")]
    [InlineData("1.0.7+abc123", "1.0.7.0")]
    [InlineData("0.0.0-dev", "0.0.0.0")]
    [InlineData(" v3 ", "3.0.0.0")]
    public void Parse_reads_versions_and_tags(string text, string expected)
    {
        Assert.Equal(Version.Parse(expected), AppVersion.Parse(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v")]
    public void Parse_rejects_text_without_a_number(string? text)
    {
        Assert.Null(AppVersion.Parse(text));
    }

    [Theory]
    [InlineData("1.0.7", "v1.0.8", true)]
    [InlineData("1.0.9", "v1.0.10", true)] // numeric, not alphabetical
    [InlineData("1.0.8", "v1.0.8", false)]
    [InlineData("1.0.8", "v1.0", false)]
    [InlineData("1.0.8", "v1.0.7", false)]
    [InlineData("1.0.8", "nightly", false)]
    [InlineData("garbage", "v1.0.8", false)]
    public void IsNewer_compares_numerically(string current, string candidate, bool expected)
    {
        Assert.Equal(expected, AppVersion.IsNewer(current, candidate));
    }

    [Theory]
    [InlineData("0.0.0-dev", true)]
    [InlineData("0.0.0", true)]
    [InlineData(null, true)]
    [InlineData("1.0.7", false)]
    [InlineData("1.0.7+abc123", false)]
    public void Dev_builds_are_recognised(string? version, bool expected)
    {
        Assert.Equal(expected, AppVersion.IsDevBuild(version));
    }

    [Theory]
    [InlineData("1.0.7+abc123", "1.0.7")]
    [InlineData("0.0.0-dev+abc", "0.0.0-dev")]
    [InlineData("1.0.7", "1.0.7")]
    [InlineData(null, "0.0.0")]
    public void Display_drops_build_metadata(string? informational, string expected)
    {
        Assert.Equal(expected, AppVersion.Display(informational));
    }
}
