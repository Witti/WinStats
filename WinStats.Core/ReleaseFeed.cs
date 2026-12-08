using System.Text.Json;

namespace WinStats.Core;

/// <summary>A published release. SetupUrl is null when the release has no installer that may be downloaded.</summary>
public sealed record ReleaseInfo(string Tag, string PageUrl, string? SetupUrl);

/// <summary>
/// Reads the "latest release" answer of GitHub and Gitea/Forgejo; both use the same field names
/// (tag_name, html_url, assets[].name, assets[].browser_download_url).
/// </summary>
public static class ReleaseFeed
{
    /// <summary>Asset names of the installer look like "WinStats-Setup-1.0.8-win-x64.exe".</summary>
    public const string SetupPrefix = "WinStats-Setup";

    /// <summary>The release in <paramref name="json"/>; null for drafts, pre-releases and anything unreadable.</summary>
    public static ReleaseInfo? Parse(string json, string feedUrl)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (Flag(root, "draft") || Flag(root, "prerelease")) return null;

            string? tag = Text(root, "tag_name");
            if (AppVersion.Parse(tag) is null) return null;

            string? setup = null;
            if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assets.EnumerateArray())
                {
                    string? name = Text(asset, "name");
                    string? url = Text(asset, "browser_download_url");
                    if (name is null || url is null) continue;
                    if (!name.StartsWith(SetupPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!IsTrustedDownload(feedUrl, url)) continue;
                    setup = url;
                    break;
                }
            }

            string page = Text(root, "html_url") is { } html && IsHttps(html) ? html : "";
            return new ReleaseInfo(tag!, page, setup);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// An installer is only downloaded over HTTPS from the server the feed itself comes from
    /// (for GitHub: the feed is on api.github.com, downloads are on github.com).
    /// </summary>
    public static bool IsTrustedDownload(string feedUrl, string downloadUrl)
    {
        if (!Uri.TryCreate(feedUrl, UriKind.Absolute, out Uri? feed) || !Uri.TryCreate(downloadUrl, UriKind.Absolute, out Uri? download)) return false;
        if (feed.Scheme != Uri.UriSchemeHttps || download.Scheme != Uri.UriSchemeHttps) return false;
        if (string.Equals(feed.Host, download.Host, StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(feed.Host, "api.github.com", StringComparison.OrdinalIgnoreCase)
               && string.Equals(download.Host, "github.com", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHttps(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.True;
}
