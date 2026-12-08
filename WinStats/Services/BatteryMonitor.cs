using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace WinStats.Services;

/// <summary>The computer's own battery. Health and cycles are null when the firmware does not report them.</summary>
public sealed record SystemBattery(
    double Charge, bool PluggedIn, bool Charging, TimeSpan? Remaining, double? Health, int? Cycles, double? PowerWatts);

/// <summary>A wireless device (mouse, keyboard, headset, controller) and its charge, 0-1.</summary>
public sealed record DeviceBattery(string Name, double Charge);

public sealed record BatterySnapshot(SystemBattery? System, IReadOnlyList<DeviceBattery> Devices)
{
    public static readonly BatterySnapshot Empty = new(null, []);

    /// <summary>The charge that matters most: the computer's battery, otherwise the emptiest device.</summary>
    public double? LowestCharge => System?.Charge ?? (Devices.Count > 0 ? Devices.Min(d => d.Charge) : null);
}

/// <summary>
/// Battery of the computer and of Bluetooth devices that report one. Reading these takes a moment,
/// so it runs on its own every 30 seconds instead of in the one-second sampling.
/// </summary>
public sealed class BatteryMonitor
{
    private volatile BatterySnapshot _latest = BatterySnapshot.Empty;

    public BatterySnapshot Latest => _latest;

    public async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            while (true)
            {
                try
                {
                    _latest = new BatterySnapshot(ReadSystem(), ReadDevices());
                }
                catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
                {
                    // Keep the previous values; the next round tries again.
                }
                await Task.Delay(TimeSpan.FromSeconds(30), cancel);
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    private static SystemBattery? ReadSystem()
    {
        if (!GetSystemPowerStatus(out SYSTEM_POWER_STATUS status)) return null;
        if (status.BatteryFlag == 128 || status.BatteryLifePercent > 100) return null; // no battery

        bool pluggedIn = status.ACLineStatus == 1;
        bool charging = (status.BatteryFlag & 8) != 0;
        TimeSpan? remaining = !pluggedIn && status.BatteryLifeTime is > 0 and < 7 * 24 * 3600
            ? TimeSpan.FromSeconds(status.BatteryLifeTime)
            : null;

        long? full = Wmi("BatteryFullChargedCapacity", "FullChargedCapacity");
        long? design = Wmi("BatteryStaticData", "DesignedCapacity");
        long? cycles = Wmi("BatteryCycleCount", "CycleCount");
        long? rate = Wmi("BatteryStatus", "DischargeRate") is > 0 and var discharge ? discharge : Wmi("BatteryStatus", "ChargeRate");

        return new SystemBattery(
            status.BatteryLifePercent / 100.0, pluggedIn, charging, remaining,
            Health: full > 0 && design > 0 ? Math.Min(1, (double)full.Value / design.Value) : null,
            Cycles: cycles > 0 ? (int)cycles.Value : null,
            PowerWatts: rate > 0 ? rate.Value / 1000.0 : null); // reported in milliwatts
    }

    /// <summary>A value of the battery classes in root\wmi; null when the class or value is missing.</summary>
    private static long? Wmi(string className, string property)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", $"SELECT {property} FROM {className}");
            foreach (ManagementBaseObject item in searcher.Get())
            {
                using (item)
                {
                    if (item[property] is { } value) return Convert.ToInt64(value);
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException or InvalidCastException or FormatException)
        {
            // Not reported on this machine.
        }
        return null;
    }

    /// <summary>Present Bluetooth devices with a battery level; a device with several entries is listed once.</summary>
    private static List<DeviceBattery> ReadDevices()
    {
        var devices = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        Guid bluetooth = BluetoothClass;
        IntPtr set = SetupDiGetClassDevs(ref bluetooth, null, IntPtr.Zero, DIGCF_PRESENT);
        if (set == InvalidHandle) return [];
        try
        {
            var info = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                DEVPROPKEY battery = BatteryKey;
                var level = new byte[1];
                if (!SetupDiGetDeviceProperty(set, ref info, ref battery, out uint type, level, 1, out _, 0)) continue;
                if (type != DEVPROP_TYPE_BYTE || level[0] > 100) continue;

                string? name = Text(set, ref info, FriendlyNameKey) ?? Text(set, ref info, DeviceDescKey);
                if (string.IsNullOrWhiteSpace(name)) continue;
                devices[name] = level[0] / 100.0;
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return devices.OrderBy(d => d.Key, StringComparer.CurrentCultureIgnoreCase).Select(d => new DeviceBattery(d.Key, d.Value)).ToList();
    }

    private static string? Text(IntPtr set, ref SP_DEVINFO_DATA info, DEVPROPKEY key)
    {
        var buffer = new byte[512];
        if (!SetupDiGetDeviceProperty(set, ref info, ref key, out uint type, buffer, (uint)buffer.Length, out uint size, 0)) return null;
        if (type != DEVPROP_TYPE_STRING || size < 2) return null;
        return Encoding.Unicode.GetString(buffer, 0, (int)size - 2);
    }

    private static readonly Guid BluetoothClass = new("e0cbf06c-cd8b-4647-bb8a-263b43f0f974");
    private static readonly DEVPROPKEY BatteryKey = new() { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
    private static readonly DEVPROPKEY FriendlyNameKey = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
    private static readonly DEVPROPKEY DeviceDescKey = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 2 };
    private static readonly IntPtr InvalidHandle = new(-1);
    private const uint DIGCF_PRESENT = 0x2, DEVPROP_TYPE_BYTE = 0x3, DEVPROP_TYPE_STRING = 0x12;

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA info);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDevicePropertyW", SetLastError = true)]
    private static extern bool SetupDiGetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA info, ref DEVPROPKEY key,
        out uint type, byte[] buffer, uint bufferSize, out uint requiredSize, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
}
