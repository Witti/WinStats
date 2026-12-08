using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace WinStats.Services;

public sealed record ProcessTraffic(string Name, ImageSource? Icon, double UploadRate, double DownloadRate);

/// <summary>
/// Per-process network throughput from the kernel's TCP/IP trace events (ETW).
/// Kernel tracing needs administrator rights; without them <see cref="IsAvailable"/> is false.
/// </summary>
public sealed class ProcessTrafficMonitor : IDisposable
{
    private const string SessionName = "WinStats-Network";
    private const int MaxRows = 8;

    private readonly object _gate = new();
    private Dictionary<int, (long Up, long Down)> _pending = new();
    private readonly Dictionary<int, (string Name, string? Path, TimeSpan Seen)> _processInfo = new();
    private readonly Dictionary<string, (double Up, double Down, string? Path)> _smoothed = new();
    private readonly Dictionary<string, ImageSource?> _icons = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _lastSample;
    private TraceEventSession? _session;

    public bool IsAvailable { get; } = TraceEventSession.IsElevated() == true;

    public string? Error { get; private set; }

    /// <summary>Exact bytes per program counted by the last <see cref="Sample"/> call, for the traffic history.</summary>
    public IReadOnlyDictionary<string, (long Up, long Down)> LastBytesByProgram { get; private set; } =
        new Dictionary<string, (long Up, long Down)>();

    public void Start()
    {
        if (!IsAvailable) return;
        new Thread(Run) { IsBackground = true, Name = "WinStats ETW" }.Start();
    }

    private void Run()
    {
        try
        {
            // Creating a session with an existing name replaces a leftover one from a crashed run.
            _session = new TraceEventSession(SessionName) { StopOnDispose = true };
            _session.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP);

            KernelTraceEventParser kernel = _session.Source.Kernel;
            kernel.TcpIpSend += e => Add(e.ProcessID, e.size, 0);
            kernel.TcpIpSendIPV6 += e => Add(e.ProcessID, e.size, 0);
            kernel.TcpIpRecv += e => Add(e.ProcessID, 0, e.size);
            kernel.TcpIpRecvIPV6 += e => Add(e.ProcessID, 0, e.size);
            kernel.UdpIpSend += e => Add(e.ProcessID, e.size, 0);
            kernel.UdpIpSendIPV6 += e => Add(e.ProcessID, e.size, 0);
            kernel.UdpIpRecv += e => Add(e.ProcessID, 0, e.size);
            kernel.UdpIpRecvIPV6 += e => Add(e.ProcessID, 0, e.size);

            _session.Source.Process(); // blocks until the session is disposed
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    private void Add(int pid, long up, long down)
    {
        lock (_gate)
        {
            _pending.TryGetValue(pid, out var current);
            _pending[pid] = (current.Up + up, current.Down + down);
        }
    }

    /// <summary>Call about once per second, off the UI thread. Returns the busiest processes first.</summary>
    public IReadOnlyList<ProcessTraffic> Sample()
    {
        if (!IsAvailable) return [];

        Dictionary<int, (long Up, long Down)> batch;
        lock (_gate)
        {
            batch = _pending;
            _pending = new Dictionary<int, (long, long)>();
        }

        TimeSpan now = _clock.Elapsed;
        double seconds = Math.Max(0.2, (now - _lastSample).TotalSeconds);
        _lastSample = now;

        // Several processes of one program (browser tabs, helpers) are shown as one row.
        var current = new Dictionary<string, (double Up, double Down, string? Path)>();
        var lastBytes = new Dictionary<string, (long Up, long Down)>();
        LastBytesByProgram = lastBytes;
        foreach (var (pid, bytes) in batch)
        {
            var (name, path) = Describe(pid, now);
            current.TryGetValue(name, out var sum);
            current[name] = (sum.Up + bytes.Up / seconds, sum.Down + bytes.Down / seconds, sum.Path ?? path);
            lastBytes.TryGetValue(name, out var counted);
            lastBytes[name] = (counted.Up + bytes.Up, counted.Down + bytes.Down);
        }

        // Smooth the rates so rows do not flicker in and out between two samples.
        foreach (string name in _smoothed.Keys.Union(current.Keys).ToList())
        {
            _smoothed.TryGetValue(name, out var old);
            current.TryGetValue(name, out var cur);
            var next = (Up: old.Up * 0.5 + cur.Up * 0.5, Down: old.Down * 0.5 + cur.Down * 0.5, Path: old.Path ?? cur.Path);
            if (next.Up + next.Down < 16) _smoothed.Remove(name);
            else _smoothed[name] = next;
        }

        foreach (int pid in _processInfo.Where(p => now - p.Value.Seen > TimeSpan.FromSeconds(30)).Select(p => p.Key).ToList())
        {
            _processInfo.Remove(pid);
        }

        return _smoothed
            .OrderByDescending(p => p.Value.Up + p.Value.Down)
            .Take(MaxRows)
            .Select(p => new ProcessTraffic(p.Key, IconFor(p.Value.Path), p.Value.Up, p.Value.Down))
            .ToList();
    }

    private (string Name, string? Path) Describe(int pid, TimeSpan now)
    {
        if (_processInfo.TryGetValue(pid, out var known))
        {
            _processInfo[pid] = (known.Name, known.Path, now);
            return (known.Name, known.Path);
        }

        string name;
        string? path = null;
        if (pid is 0 or 4)
        {
            name = "System";
        }
        else
        {
            try
            {
                using Process process = Process.GetProcessById(pid);
                name = process.ProcessName;
                try { path = process.MainModule?.FileName; }
                catch { /* protected process: no path, no icon */ }
            }
            catch
            {
                name = $"PID {pid}"; // already exited
            }
        }

        _processInfo[pid] = (name, path, now);
        return (name, path);
    }

    private ImageSource? IconFor(string? path)
    {
        if (path is null) return null;
        if (_icons.TryGetValue(path, out ImageSource? cached)) return cached;

        ImageSource? image = null;
        try
        {
            using System.Drawing.Icon? icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is not null)
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                source.Freeze();
                image = source;
            }
        }
        catch
        {
            image = null;
        }
        _icons[path] = image;
        return image;
    }

    public void Dispose() => _session?.Dispose();
}
