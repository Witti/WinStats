using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace WinStats.Services;

/// <summary>
/// Looks for a newer release once a day and installs it on request: the installer of the new version is
/// downloaded from the release server and started; it replaces this version and starts the new one.
/// </summary>
public sealed class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    /// <summary>The newer release, or null when this version is current (or the check has not run or failed).</summary>
    public ReleaseInfo? Available { get; private set; }

    /// <summary>Raised (on a background thread) when <see cref="Available"/> changed.</summary>
    public event Action? Changed;

    /// <summary>False for local builds and builds without a release address.</summary>
    public static bool IsSupported => !AppInfo.IsDevBuild && AppInfo.UpdateFeed.Length > 0;

    /// <summary>Host that is asked, for telling the user: e.g. "github.com".</summary>
    public static string FeedHost =>
        Uri.TryCreate(AppInfo.UpdateFeed, UriKind.Absolute, out Uri? uri) ? uri.Host.Replace("api.github.com", "github.com") : "";

    public async Task RunAsync(Func<bool> enabled, CancellationToken cancel)
    {
        if (!IsSupported) return;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), cancel); // not during startup
            while (true)
            {
                if (enabled()) await CheckAsync();
                await Task.Delay(TimeSpan.FromHours(24), cancel);
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    public async Task CheckAsync()
    {
        ReleaseInfo? found = null;
        try
        {
            string json = await Http.GetStringAsync(AppInfo.UpdateFeed);
            ReleaseInfo? latest = ReleaseFeed.Parse(json, AppInfo.UpdateFeed);
            if (latest is not null && AppVersion.IsNewer(AppInfo.Version, latest.Tag)) found = latest;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            found = null; // offline or server unreachable: try again tomorrow
        }

        if (found != Available)
        {
            Available = found;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Downloads the installer of <paramref name="release"/> and starts it. Returns true when it was started;
    /// the caller must then quit this instance so the installer can replace it.
    /// </summary>
    public async Task<bool> DownloadAndStartAsync(ReleaseInfo release, IProgress<double> progress)
    {
        // Only an installed copy can be replaced in place, and only by an installer from the release server.
        if (release.SetupUrl is null || !AppInfo.IsInstalled) return false;
        if (!ReleaseFeed.IsTrustedDownload(AppInfo.UpdateFeed, release.SetupUrl)) return false;

        string file = Path.Combine(Path.GetTempPath(), $"WinStats-Setup-{AppVersion.Parse(release.Tag)}.exe");
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(release.SetupUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;

            await using (Stream source = await response.Content.ReadAsStreamAsync())
            await using (FileStream target = File.Create(file))
            {
                var buffer = new byte[1 << 16];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0) progress.Report((double)done / total.Value);
                }
            }

            Process.Start(new ProcessStartInfo(file, "--install --silent") { UseShellExecute = false });
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        // GitHub's API rejects requests without a user agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"WinStats/{AppVersion.Parse(AppInfo.Version) ?? new Version(0, 0)}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }
}
