using System.Runtime.InteropServices;

namespace WinStats.Services;

public sealed record GpuAdapter(string Name, uint LuidLow, int LuidHigh, long DedicatedMemory, long SharedMemory)
{
    /// <summary>The adapter part of "GPU Engine" / "GPU Adapter Memory" counter instance names.</summary>
    public string CounterLuid => CounterInstances.GpuLuid(LuidLow, LuidHigh);
}

public readonly record struct GpuSensors(double? TemperatureC, int? FanRpm, double? PowerFraction, double? CoreClockMhz, double? MemoryClockMhz);

/// <summary>Adapter list from DXGI and live sensors from the display kernel (what Task Manager shows), both without admin rights.</summary>
internal static unsafe class GpuInterop
{
    private static readonly Guid IID_IDXGIFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");

    /// <summary>Hardware adapters, largest dedicated memory first.</summary>
    public static List<GpuAdapter> EnumerateAdapters()
    {
        var adapters = new List<GpuAdapter>();
        Guid iid = IID_IDXGIFactory1;
        if (CreateDXGIFactory1(ref iid, out IntPtr factory) < 0 || factory == IntPtr.Zero) return adapters;
        try
        {
            void** factoryVtbl = *(void***)factory;
            var enumAdapters1 = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)factoryVtbl[12];
            for (uint i = 0; ; i++)
            {
                IntPtr adapter;
                if (enumAdapters1(factory, i, &adapter) < 0) break; // DXGI_ERROR_NOT_FOUND ends the list
                try
                {
                    void** adapterVtbl = *(void***)adapter;
                    var getDesc1 = (delegate* unmanaged[Stdcall]<IntPtr, DXGI_ADAPTER_DESC1*, int>)adapterVtbl[10];
                    DXGI_ADAPTER_DESC1 desc;
                    if (getDesc1(adapter, &desc) < 0) continue;
                    if ((desc.Flags & 2) != 0) continue; // DXGI_ADAPTER_FLAG_SOFTWARE (Microsoft Basic Render)
                    string name = new string(desc.Description).TrimEnd('\0').Trim();
                    adapters.Add(new GpuAdapter(name, desc.LuidLow, desc.LuidHigh,
                        (long)desc.DedicatedVideoMemory, (long)desc.SharedSystemMemory));
                }
                finally
                {
                    Release(adapter);
                }
            }
        }
        finally
        {
            Release(factory);
        }
        return adapters.OrderByDescending(a => a.DedicatedMemory).ToList();
    }

    private static void Release(IntPtr com)
    {
        void** vtbl = *(void***)com;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2])(com);
    }

    /// <summary>Temperature, fan, power and clocks; each value is null when the driver does not report it.</summary>
    public static GpuSensors ReadSensors(GpuAdapter adapter)
    {
        var open = new D3DKMT_OPENADAPTERFROMLUID { LuidLow = adapter.LuidLow, LuidHigh = adapter.LuidHigh };
        if (D3DKMTOpenAdapterFromLuid(ref open) != 0) return default;
        try
        {
            double? temperature = null, power = null, memoryClock = null, coreClock = null;
            int? fan = null;

            var perf = new D3DKMT_ADAPTER_PERFDATA { PhysicalAdapterIndex = 0 };
            if (Query(open.hAdapter, KMTQAITYPE_ADAPTERPERFDATA, &perf, sizeof(D3DKMT_ADAPTER_PERFDATA)))
            {
                if (perf.Temperature > 0) temperature = perf.Temperature / 10.0;   // deci-°C
                if (perf.Power > 0) power = perf.Power / 1000.0;                   // tenths of a percent
                if (perf.FanRPM > 0) fan = (int)perf.FanRPM;
                if (perf.MemoryFrequency > 0) memoryClock = perf.MemoryFrequency / 1_000_000.0;
            }

            // Node 0 is the 3D engine on current drivers.
            var node = new D3DKMT_NODE_PERFDATA { NodeOrdinal = 0, PhysicalAdapterIndex = 0 };
            if (Query(open.hAdapter, KMTQAITYPE_NODEPERFDATA, &node, sizeof(D3DKMT_NODE_PERFDATA)) && node.Frequency > 0)
            {
                coreClock = node.Frequency / 1_000_000.0;
            }

            return new GpuSensors(temperature, fan, power, coreClock, memoryClock);
        }
        finally
        {
            var close = new D3DKMT_CLOSEADAPTER { hAdapter = open.hAdapter };
            D3DKMTCloseAdapter(ref close);
        }
    }

    private static bool Query(uint adapter, int type, void* data, int size)
    {
        var query = new D3DKMT_QUERYADAPTERINFO
        {
            hAdapter = adapter,
            Type = type,
            pPrivateDriverData = (IntPtr)data,
            PrivateDriverDataSize = (uint)size,
        };
        return D3DKMTQueryAdapterInfo(ref query) == 0;
    }

    private const int KMTQAITYPE_NODEPERFDATA = 61;
    private const int KMTQAITYPE_ADAPTERPERFDATA = 62;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        public fixed char Description[128];
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_OPENADAPTERFROMLUID { public uint LuidLow; public int LuidHigh; public uint hAdapter; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_CLOSEADAPTER { public uint hAdapter; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_QUERYADAPTERINFO
    {
        public uint hAdapter;
        public int Type;
        public IntPtr pPrivateDriverData;
        public uint PrivateDriverDataSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_ADAPTER_PERFDATA
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency;
        public ulong MaxMemoryFrequency;
        public ulong MaxMemoryFrequencyOC;
        public ulong MemoryBandwidth;
        public ulong PCIEBandwidth;
        public uint FanRPM;
        public uint Power;
        public uint Temperature;
        public byte PowerStateOverride;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_NODE_PERFDATA
    {
        public uint NodeOrdinal;
        public uint PhysicalAdapterIndex;
        public ulong Frequency;
        public ulong MaxFrequency;
        public ulong MaxFrequencyOC;
        public uint Voltage;
        public uint VoltageMax;
        public uint VoltageMaxOC;
        public ulong MaxTransitionLatency;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTOpenAdapterFromLuid(ref D3DKMT_OPENADAPTERFROMLUID args);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTCloseAdapter(ref D3DKMT_CLOSEADAPTER args);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTQueryAdapterInfo(ref D3DKMT_QUERYADAPTERINFO args);
}
