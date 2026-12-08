using System.Runtime.InteropServices;

namespace WinStats.Services;

/// <summary>ReadBytes/WriteBytes count all file I/O of the process (mostly disk, but also pipes and similar).</summary>
public readonly record struct ProcessEntry(
    int Pid, string Name, long CreateTime, long CpuTime, long PrivateWorkingSet, int Threads, int Handles,
    long ReadBytes, long WriteBytes);

/// <summary>
/// All processes with CPU time and memory in one system call. Unlike opening each process,
/// this needs no rights and also covers protected and elevated processes.
/// </summary>
public static class SystemProcesses
{
    /// <summary>Name given to process 0, the idle time of all processors; it is left out of the process lists.</summary>
    public const string IdleProcessName = "Idle";

    private const int SystemProcessInformation = 5;
    private const uint StatusInfoLengthMismatch = 0xC0000004;
    private static int _bufferSize = 1 << 20;

    public static List<ProcessEntry> Read()
    {
        while (true)
        {
            IntPtr buffer = Marshal.AllocHGlobal(_bufferSize);
            try
            {
                uint status = NtQuerySystemInformation(SystemProcessInformation, buffer, _bufferSize, out int needed);
                if (status == StatusInfoLengthMismatch)
                {
                    _bufferSize = Math.Max(_bufferSize * 2, needed + (1 << 16));
                    continue;
                }
                if (status != 0) return [];
                return Parse(buffer);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private static List<ProcessEntry> Parse(IntPtr buffer)
    {
        var result = new List<ProcessEntry>(400);
        IntPtr entry = buffer;
        while (true)
        {
            var info = Marshal.PtrToStructure<SYSTEM_PROCESS_INFORMATION>(entry);
            int pid = (int)info.UniqueProcessId;
            string name = pid switch
            {
                0 => IdleProcessName,
                _ when info.ImageName.Buffer == IntPtr.Zero => "System",
                _ => Marshal.PtrToStringUni(info.ImageName.Buffer, info.ImageName.Length / 2),
            };
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];

            result.Add(new ProcessEntry(
                pid, name, info.CreateTime, info.UserTime + info.KernelTime,
                info.WorkingSetPrivateSize, (int)info.NumberOfThreads, (int)info.HandleCount,
                info.ReadTransferCount, info.WriteTransferCount));

            if (info.NextEntryOffset == 0) break;
            entry += (int)info.NextEntryOffset;
        }
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    // Layout as documented for SystemProcessInformation (VM_COUNTERS_EX and IO_COUNTERS inlined); thread entries follow.
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_PROCESS_INFORMATION
    {
        public uint NextEntryOffset;
        public uint NumberOfThreads;
        public long WorkingSetPrivateSize;
        public uint HardFaultCount;
        public uint NumberOfThreadsHighWatermark;
        public ulong CycleTime;
        public long CreateTime;
        public long UserTime;
        public long KernelTime;
        public UNICODE_STRING ImageName;
        public int BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
        public uint HandleCount;
        public uint SessionId;
        public UIntPtr UniqueProcessKey;
        public UIntPtr PeakVirtualSize;
        public UIntPtr VirtualSize;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
        public UIntPtr PrivatePageCount;
        public long ReadOperationCount;
        public long WriteOperationCount;
        public long OtherOperationCount;
        public long ReadTransferCount;
        public long WriteTransferCount;
        public long OtherTransferCount;
    }

    [DllImport("ntdll.dll")]
    private static extern uint NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);
}
