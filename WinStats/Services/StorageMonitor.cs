using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;

namespace WinStats.Services;

public sealed record VolumeInfo(
    string Letter, string Label, long Size, long Free, string DiskName, string DiskKind, string Health, double Active)
{
    public double UsedFraction => Size == 0 ? 0 : 1 - (double)Free / Size;
}

public sealed record StorageSnapshot(
    double ReadRate,
    double WriteRate,
    long TotalRead,
    long TotalWritten,
    double MaxActive,
    IReadOnlyList<VolumeInfo> Volumes);

/// <summary>
/// Drives with free space, throughput and active time per physical disk ("PhysicalDisk" counters),
/// plus model, type and health from the Windows storage provider (no admin rights needed).
/// </summary>
public sealed class StorageMonitor
{
    private readonly PerformanceCounterCategory _category = new("PhysicalDisk");
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private InstanceDataCollectionCollection? _previous;
    private Dictionary<int, (string Name, string Kind, string Health)> _disks = new();
    private TimeSpan? _disksReadAt;

    public History ReadHistory { get; } = new();
    public History WriteHistory { get; } = new();

    /// <summary>Call about once per second, off the UI thread.</summary>
    public StorageSnapshot Sample()
    {
        // Model and health change rarely; asking the storage provider is slow-ish, so only every 5 minutes.
        if (_disksReadAt is not { } readAt || _clock.Elapsed - readAt > TimeSpan.FromMinutes(5))
        {
            _disksReadAt = _clock.Elapsed;
            _disks = ReadPhysicalDisks();
        }

        InstanceDataCollectionCollection? current = null;
        try
        {
            current = _category.ReadCategory();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            current = null;
        }
        InstanceDataCollectionCollection? previous = _previous;
        _previous = current;

        double read = 0, write = 0;
        long totalRead = 0, totalWritten = 0;
        var activeByDisk = new Dictionary<int, double>();
        var diskByLetter = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        if (current is not null)
        {
            totalRead = Raw(current, "Disk Read Bytes/sec", "_Total");
            totalWritten = Raw(current, "Disk Write Bytes/sec", "_Total");
            if (previous is not null)
            {
                read = Rate(previous, current, "Disk Read Bytes/sec", "_Total");
                write = Rate(previous, current, "Disk Write Bytes/sec", "_Total");
            }

            InstanceDataCollection? idle = current["% Idle Time"];
            if (idle is not null)
            {
                foreach (string instance in idle.Keys)
                {
                    if (!CounterInstances.TryParsePhysicalDisk(instance, out int disk, out var letters)) continue;
                    foreach (string letter in letters) diskByLetter[letter] = disk;
                    if (previous is not null)
                    {
                        // Active time as in Task Manager: 100 % minus idle time.
                        activeByDisk[disk] = Math.Clamp(1 - Rate(previous, current, "% Idle Time", instance) / 100, 0, 1);
                    }
                }
            }
        }

        var volumes = new List<VolumeInfo>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
                string letter = drive.Name.TrimEnd('\\').TrimEnd(':');
                string name = "–", kind = "", health = "";
                double active = 0;
                if (diskByLetter.TryGetValue(letter, out int disk))
                {
                    activeByDisk.TryGetValue(disk, out active);
                    if (_disks.TryGetValue(disk, out var info)) (name, kind, health) = info;
                }
                volumes.Add(new VolumeInfo(letter, drive.VolumeLabel, drive.TotalSize, drive.AvailableFreeSpace, name, kind, health, active));
            }
            catch (IOException)
            {
                // Drive went away between listing and reading.
            }
        }

        ReadHistory.Add(read);
        WriteHistory.Add(write);
        return new StorageSnapshot(read, write, totalRead, totalWritten,
            activeByDisk.Count == 0 ? 0 : activeByDisk.Values.Max(), volumes);
    }

    private static long Raw(InstanceDataCollectionCollection data, string counter, string instance) =>
        data[counter]?[instance]?.RawValue ?? 0;

    private static double Rate(InstanceDataCollectionCollection previous, InstanceDataCollectionCollection current, string counter, string instance)
    {
        InstanceData? before = previous[counter]?[instance];
        InstanceData? after = current[counter]?[instance];
        if (before is null || after is null) return 0;
        float value = CounterSample.Calculate(before.Sample, after.Sample);
        return float.IsFinite(value) && value > 0 ? value : 0;
    }

    /// <summary>Disk number → model, "NVMe SSD" etc., and health as Windows reports it.</summary>
    private static Dictionary<int, (string, string, string)> ReadPhysicalDisks()
    {
        var result = new Dictionary<int, (string, string, string)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus FROM MSFT_PhysicalDisk");
            foreach (ManagementBaseObject disk in searcher.Get())
            {
                using (disk)
                {
                    if (!int.TryParse(disk["DeviceId"]?.ToString(), out int id)) continue;
                    string name = (disk["FriendlyName"]?.ToString() ?? "–").Replace("NVMe ", "").Replace("_", " ");
                    string media = Convert.ToInt32(disk["MediaType"] ?? 0) switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => "" };
                    string bus = Convert.ToInt32(disk["BusType"] ?? 0) switch
                    {
                        17 => "NVMe", 11 => "SATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 15 => Loc.T("Bus_Virtual"), _ => "",
                    };
                    string health = Convert.ToInt32(disk["HealthStatus"] ?? 5) switch
                    {
                        0 => Loc.T("Health_Good"), 1 => Loc.T("Health_Warning"), 2 => Loc.T("Health_Unhealthy"), _ => Loc.T("Health_Unknown"),
                    };
                    result[id] = (name, $"{bus} {media}".Trim(), health);
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // Without the storage provider the drives are still listed, just without model and health.
        }
        return result;
    }
}
