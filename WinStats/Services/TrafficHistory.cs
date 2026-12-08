using System.IO;

namespace WinStats.Services;

/// <summary>
/// Counts network traffic per day and keeps it in %APPDATA%\WinStats\traffic.json, so daily and monthly
/// totals survive restarts. Used from the sampling thread only.
/// </summary>
public sealed class TrafficHistory
{
    private static string DataFile => Path.Combine(AppInfo.SettingsDir, "traffic.json");

    private readonly TrafficLedger _ledger;
    private string _interfaceId = "";
    private long _lastSent, _lastReceived;
    private bool _hasBaseline, _dirty;
    private DateTime _savedAt = DateTime.UtcNow;

    public TrafficHistory()
    {
        string? json = null;
        try
        {
            if (File.Exists(DataFile)) json = File.ReadAllText(DataFile);
        }
        catch (IOException)
        {
            json = null;
        }
        _ledger = TrafficLedger.FromJson(json);
    }

    public TrafficLedger Ledger => _ledger;

    /// <summary>Adds what the interface transferred since the previous call, and what each program did.</summary>
    public void Record(NetworkSnapshot net, IReadOnlyDictionary<string, (long Up, long Down)> programs)
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);

        // Counters restart with a new interface or after standby; the first reading is only a baseline.
        if (net.InterfaceId.Length > 0 && net.InterfaceId == _interfaceId && _hasBaseline
            && net.TotalSent >= _lastSent && net.TotalReceived >= _lastReceived)
        {
            long up = net.TotalSent - _lastSent, down = net.TotalReceived - _lastReceived;
            if (up > 0 || down > 0)
            {
                _ledger.Add(today, up, down);
                _dirty = true;
            }
        }
        _interfaceId = net.InterfaceId;
        _lastSent = net.TotalSent;
        _lastReceived = net.TotalReceived;
        _hasBaseline = net.InterfaceId.Length > 0;

        foreach (var (name, bytes) in programs)
        {
            _ledger.AddApp(today, name, bytes.Up, bytes.Down);
            _dirty = true;
        }

        if (_dirty && DateTime.UtcNow - _savedAt > TimeSpan.FromMinutes(1)) Save();
    }

    /// <summary>Writes the file now; also called when the app exits.</summary>
    public void Save()
    {
        if (!_dirty) return;
        try
        {
            _ledger.Prune(DateOnly.FromDateTime(DateTime.Now));
            Directory.CreateDirectory(AppInfo.SettingsDir);
            string temp = DataFile + ".tmp";
            File.WriteAllText(temp, _ledger.ToJson());
            File.Move(temp, DataFile, overwrite: true);
            _dirty = false;
            _savedAt = DateTime.UtcNow;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Try again with the next save.
        }
    }
}
