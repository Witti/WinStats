using System.Net;
using System.Net.NetworkInformation;

namespace WinStats.Services;

/// <summary>Pings a fixed public address every two seconds to report latency and jitter.</summary>
public sealed class LatencyMonitor
{
    private static readonly IPAddress Target = IPAddress.Parse("1.1.1.1");
    private readonly object _gate = new();
    private readonly Queue<double> _samples = new();
    private double? _latency, _jitter;

    public volatile bool Enabled = true;

    public (double? LatencyMs, double? JitterMs) Current
    {
        get { lock (_gate) return (_latency, _jitter); }
    }

    public async Task RunAsync(CancellationToken cancel)
    {
        using var ping = new Ping();
        while (!cancel.IsCancellationRequested)
        {
            double? result = null;
            if (Enabled)
            {
                try
                {
                    PingReply reply = await ping.SendPingAsync(Target, 1000);
                    if (reply.Status == IPStatus.Success) result = reply.RoundtripTime;
                }
                catch (Exception ex) when (ex is PingException or InvalidOperationException)
                {
                    result = null;
                }
            }
            Record(result);

            try { await Task.Delay(2000, cancel); }
            catch (OperationCanceledException) { return; }
        }
    }

    private void Record(double? ms)
    {
        lock (_gate)
        {
            if (ms is null)
            {
                _samples.Clear();
                _latency = _jitter = null;
                return;
            }

            _samples.Enqueue(ms.Value);
            while (_samples.Count > 10) _samples.Dequeue();
            _latency = ms;

            double[] values = _samples.ToArray();
            if (values.Length < 2)
            {
                _jitter = null;
                return;
            }
            double sum = 0;
            for (int i = 1; i < values.Length; i++) sum += Math.Abs(values[i] - values[i - 1]);
            _jitter = sum / (values.Length - 1);
        }
    }
}
