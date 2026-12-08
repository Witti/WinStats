namespace WinStats.Tests;

public class ReleaseFeedTests
{
    private const string GiteaFeed = "https://git.example.org/api/v1/repos/someone/WinStats/releases/latest";
    private const string GitHubFeed = "https://api.github.com/repos/someone/WinStats/releases/latest";

    private static string Release(string tag, string assets, string extra = "") => $$"""
        { "tag_name": "{{tag}}", "html_url": "https://git.example.org/someone/WinStats/releases/tag/{{tag}}", {{extra}}
          "assets": [ {{assets}} ] }
        """;

    private static string Asset(string name, string url) => $$"""{ "name": "{{name}}", "browser_download_url": "{{url}}" }""";

    [Fact]
    public void Reads_tag_page_and_installer()
    {
        string json = Release("v1.0.8",
            Asset("WinStats-1.0.8-win-x64.zip", "https://git.example.org/dl/WinStats-1.0.8-win-x64.zip") + "," +
            Asset("WinStats-Setup-1.0.8-win-x64.exe", "https://git.example.org/dl/WinStats-Setup-1.0.8-win-x64.exe"));

        ReleaseInfo? release = ReleaseFeed.Parse(json, GiteaFeed);

        Assert.NotNull(release);
        Assert.Equal("v1.0.8", release.Tag);
        Assert.Equal("https://git.example.org/someone/WinStats/releases/tag/v1.0.8", release.PageUrl);
        Assert.Equal("https://git.example.org/dl/WinStats-Setup-1.0.8-win-x64.exe", release.SetupUrl);
    }

    [Fact]
    public void A_release_without_installer_is_still_a_release()
    {
        ReleaseInfo? release = ReleaseFeed.Parse(
            Release("v1.0.8", Asset("WinStats-1.0.8-win-x64.zip", "https://git.example.org/dl/a.zip")), GiteaFeed);

        Assert.NotNull(release);
        Assert.Null(release.SetupUrl);
    }

    [Theory]
    [InlineData("https://evil.example.com/WinStats-Setup-1.0.8-win-x64.exe")] // other server
    [InlineData("http://git.example.org/dl/WinStats-Setup-1.0.8-win-x64.exe")] // not encrypted
    public void An_installer_from_elsewhere_is_ignored(string url)
    {
        ReleaseInfo? release = ReleaseFeed.Parse(Release("v1.0.8", Asset("WinStats-Setup-1.0.8-win-x64.exe", url)), GiteaFeed);

        Assert.NotNull(release);
        Assert.Null(release.SetupUrl);
    }

    [Fact]
    public void Only_setup_exes_count_as_installer()
    {
        string json = Release("v1.0.8",
            Asset("WinStats-Setup-1.0.8.exe.sha256", "https://git.example.org/dl/x.sha256") + "," +
            Asset("Other-Tool.exe", "https://git.example.org/dl/Other-Tool.exe"));

        Assert.Null(ReleaseFeed.Parse(json, GiteaFeed)!.SetupUrl);
    }

    [Theory]
    [InlineData("\"draft\": true,")]
    [InlineData("\"prerelease\": true,")]
    public void Drafts_and_prereleases_are_skipped(string flag)
    {
        Assert.Null(ReleaseFeed.Parse(Release("v1.0.8", "", flag), GiteaFeed));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{ \"tag_name\": \"nightly\" }")]
    [InlineData("{ \"message\": \"Not Found\" }")]
    public void Unreadable_answers_give_no_release(string json)
    {
        Assert.Null(ReleaseFeed.Parse(json, GiteaFeed));
    }

    [Theory]
    [InlineData(GiteaFeed, "https://git.example.org/someone/WinStats/releases/download/v1/a.exe", true)]
    [InlineData(GitHubFeed, "https://github.com/someone/WinStats/releases/download/v1/a.exe", true)]
    [InlineData(GitHubFeed, "https://api.github.com/x/a.exe", true)]
    [InlineData(GiteaFeed, "https://github.com/someone/WinStats/releases/download/v1/a.exe", false)]
    [InlineData(GitHubFeed, "https://github.com.evil.example/a.exe", false)]
    [InlineData(GiteaFeed, "http://git.example.org/a.exe", false)]
    [InlineData("http://git.example.org/api", "https://git.example.org/a.exe", false)]
    [InlineData(GiteaFeed, "not a url", false)]
    [InlineData("", "https://git.example.org/a.exe", false)]
    public void Downloads_are_trusted_only_from_the_release_server_over_https(string feed, string url, bool expected)
    {
        Assert.Equal(expected, ReleaseFeed.IsTrustedDownload(feed, url));
    }
}
