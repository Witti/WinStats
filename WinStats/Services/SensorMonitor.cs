using LibreHardwareMonitor.Hardware;

namespace WinStats.Services;

public enum SensorKind { Temperature, Fan, Voltage, Power, Life }

public sealed record SensorReading(SensorKind Kind, string Name, double Value);

public sealed record SensorGroup(string Name, IReadOnlyList<SensorReading> Readings);

/// <summary>What is missing and why, so the panel can say how to get it.</summary>
public sealed record SensorSnapshot(
    IReadOnlyList<SensorGroup> Groups, bool Loading, bool CpuTemperatureMissing, bool StorageMissing, bool IsElevated);

/// <summary>
/// Temperatures, fans, voltages and drive health through LibreHardwareMonitor.
/// The library is only loaded when the sensors panel is opened for the first time, and only read while
/// something shows its values, because it costs memory and a little CPU.
/// CPU and mainboard sensors need the PawnIO driver and administrator rights; drive sensors need
/// administrator rights. Graphics card sensors work without either.
/// </summary>
public sealed class SensorMonitor : IDisposable
{
    private readonly object _gate = new();
    private readonly bool _isElevated;
    private Computer? _computer;
    private bool _opening;
    private SensorSnapshot _latest;

    public SensorMonitor(bool isElevated)
    {
        _isElevated = isElevated;
        _latest = new SensorSnapshot([], Loading: true, false, false, isElevated);
    }

    /// <summary>The last readings; empty with Loading set until the library has been opened and read once.</summary>
    public SensorSnapshot Latest
    {
        get { lock (_gate) return _latest; }
    }

    /// <summary>
    /// Call about every two seconds while sensor values are on screen. The first call opens the library on a
    /// background thread (that takes about a second); later calls read the sensors.
    /// </summary>
    public void Refresh()
    {
        Computer? computer;
        lock (_gate)
        {
            computer = _computer;
            if (computer is null)
            {
                if (_opening) return;
                _opening = true;
            }
        }

        if (computer is null)
        {
            _ = Task.Run(Open);
            return;
        }

        try
        {
            SensorSnapshot snapshot = Read(computer);
            lock (_gate) _latest = snapshot;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException)
        {
            // A device went away mid-read; the next round reads again.
        }
    }

    private void Open()
    {
        try
        {
            var computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
                IsStorageEnabled = true,
            };
            computer.Open();
            SensorSnapshot snapshot = Read(computer);
            lock (_gate)
            {
                _computer = computer;
                _latest = snapshot;
            }
        }
        catch (Exception)
        {
            // The library could not start on this machine: show an empty panel instead of failing.
            lock (_gate) _latest = new SensorSnapshot([], Loading: false, true, true, _isElevated);
        }
        finally
        {
            lock (_gate) _opening = false;
        }
    }

    private SensorSnapshot Read(Computer computer)
    {
        var groups = new List<SensorGroup>();
        bool cpuTemperature = false, storage = false;

        foreach (IHardware hardware in computer.Hardware)
        {
            var readings = new List<SensorReading>();
            Collect(hardware, readings);
            if (hardware.HardwareType == HardwareType.Cpu) cpuTemperature |= readings.Any(r => r.Kind == SensorKind.Temperature);
            if (hardware.HardwareType == HardwareType.Storage) storage |= readings.Count > 0;
            if (readings.Count > 0) groups.Add(new SensorGroup(hardware.Name, readings));
        }

        return new SensorSnapshot(groups, Loading: false, !cpuTemperature, !storage, _isElevated);
    }

    private static void Collect(IHardware hardware, List<SensorReading> readings)
    {
        hardware.Update();
        foreach (ISensor sensor in hardware.Sensors.OrderBy(s => s.SensorType).ThenBy(s => s.Index))
        {
            if (sensor.Value is not { } value || float.IsNaN(value)) continue;
            SensorKind? kind = sensor.SensorType switch
            {
                SensorType.Temperature when Wanted(hardware, sensor) => SensorKind.Temperature,
                SensorType.Fan when value > 0 => SensorKind.Fan,
                SensorType.Voltage when value > 0 => SensorKind.Voltage,
                SensorType.Power when value > 0 => SensorKind.Power,
                // Drives report remaining life as a level in percent.
                SensorType.Level when sensor.Name.Contains("Life", StringComparison.OrdinalIgnoreCase) => SensorKind.Life,
                _ => null,
            };
            if (kind is { } k) readings.Add(new SensorReading(k, sensor.Name, value));
        }
        foreach (IHardware sub in hardware.SubHardware) Collect(sub, readings);
    }

    /// <summary>A CPU reports one temperature per core; the package and the hottest core say enough.</summary>
    private static bool Wanted(IHardware hardware, ISensor sensor)
    {
        if (sensor.Value is <= 0) return false;
        if (hardware.HardwareType != HardwareType.Cpu) return true;
        string name = sensor.Name;
        return !name.Contains("Distance", StringComparison.OrdinalIgnoreCase)
               && !name.Contains("Core #", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        Computer? computer;
        lock (_gate)
        {
            computer = _computer;
            _computer = null;
        }
        try
        {
            computer?.Close();
        }
        catch (Exception)
        {
            // shutting down
        }
    }
}
