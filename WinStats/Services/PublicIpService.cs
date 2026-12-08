using System.Net;
using System.Net.Http;

namespace WinStats.Services;

/// <summary>Looks up the public IP from an external service. Only used when the user switched it on.</summary>
public sealed class PublicIpService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);

    private int _busy;
    private DateTime _fetchedAt = DateTime.MinValue;
    private string _fetchedFor = "";

    public string? Value { get; private set; }

    /// <summary>Refreshes in the background when the value is old or the network changed.</summary>
    public void RefreshIfStale(string interfaceId)
    {
        bool stale = interfaceId != _fetchedFor || DateTime.UtcNow - _fetchedAt > MaxAge;
        if (!stale || Interlocked.Exchange(ref _busy, 1) == 1) return;

        _fetchedFor = interfaceId;
        _fetchedAt = DateTime.UtcNow;
        _ = Task.Run(async () =>
        {
            try
            {
                string text = (await Http.GetStringAsync("https://api.ipify.org")).Trim();
                Value = IPAddress.TryParse(text, out _) ? text : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                Value = null;
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        });
    }

    public void Clear()
    {
        Value = null;
        _fetchedAt = DateTime.MinValue;
    }
}
