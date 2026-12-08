using System.Text.RegularExpressions;

namespace WinStats.Core;

/// <summary>One "GPU Engine" counter instance: a process using one engine of one adapter.</summary>
public readonly record struct GpuEngineInstance(int Pid, string Luid, int Engine, string Type);

/// <summary>Parses the instance names of the Windows performance counters WinStats reads.</summary>
public static partial class CounterInstances
{
    /// <summary>"Processor Information" instances look like "0,13" (processor group, index in group).</summary>
    public static bool TryParseProcessor(string instance, out int index)
    {
        index = 0;
        string[] parts = instance.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int group) || !int.TryParse(parts[1], out int number)) return false;
        if (group < 0 || number < 0) return false;
        index = group * 64 + number;
        return true;
    }

    /// <summary>
    /// "PhysicalDisk" instances look like "0 C:" or "1 D: E:": disk number, then its drive letters.
    /// Letters are returned without the colon. "_Total" is not a disk.
    /// </summary>
    public static bool TryParsePhysicalDisk(string instance, out int disk, out IReadOnlyList<string> letters)
    {
        letters = [];
        string[] parts = instance.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !int.TryParse(parts[0], out disk))
        {
            disk = -1;
            return false;
        }
        letters = parts.Skip(1).Select(p => p.TrimEnd(':')).Where(p => p.Length > 0).ToList();
        return true;
    }

    [GeneratedRegex(@"^pid_(\d+)_(luid_0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)_phys_\d+_eng_(\d+)_engtype_(.*)$")]
    private static partial Regex GpuEnginePattern();

    /// <summary>"GPU Engine" instances look like "pid_1234_luid_0x00000000_0x0000ED57_phys_0_eng_0_engtype_3D".</summary>
    public static bool TryParseGpuEngine(string instance, out GpuEngineInstance engine)
    {
        engine = default;
        Match m = GpuEnginePattern().Match(instance);
        if (!m.Success) return false;
        engine = new GpuEngineInstance(
            int.Parse(m.Groups[1].Value), m.Groups[2].Value, int.Parse(m.Groups[3].Value), m.Groups[4].Value);
        return true;
    }

    /// <summary>The adapter part of GPU counter instance names, from the adapter's LUID.</summary>
    public static string GpuLuid(uint low, int high) => $"luid_0x{high:X8}_0x{low:X8}";
}
