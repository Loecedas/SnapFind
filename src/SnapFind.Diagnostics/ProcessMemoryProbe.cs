using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SnapFind.Diagnostics
{
    /// <summary>
    /// 读取进程内存计数器（与任务管理器“内存”列同源：Private Working Set 私有工作集）。
    /// </summary>
    public static class ProcessMemoryProbe
    {
        private const int ProcessVmCounters = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_MEMORY_COUNTERS_EX
        {
            public uint cb;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
            public UIntPtr PrivateUsage;
        }

        // VM_COUNTERS_EX2 (x64 Windows 10/11): PrivateWorkingSetSize 位于末尾
        [StructLayout(LayoutKind.Sequential)]
        private struct VM_COUNTERS_EX2
        {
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
            public UIntPtr PrivateUsage;
            public UIntPtr PrivateWorkingSetSize;
            public UIntPtr SharedCommitUsage;
        }

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool GetProcessMemoryInfo(
            IntPtr hProcess, out PROCESS_MEMORY_COUNTERS_EX counters, uint cb);

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(
            IntPtr processHandle,
            int processInformationClass,
            out VM_COUNTERS_EX2 processInformation,
            uint processInformationLength,
            out uint returnLength);

        public readonly record struct Snapshot(
            long PrivateWorkingSetBytes,
            long WorkingSetBytes,
            long PrivateBytes,
            long PeakWorkingSetBytes)
        {
            public double PrivateWorkingSetMb => PrivateWorkingSetBytes / 1024.0 / 1024.0;
            public double WorkingSetMb => WorkingSetBytes / 1024.0 / 1024.0;
            public double PrivateMb => PrivateBytes / 1024.0 / 1024.0;
            public double PeakWorkingSetMb => PeakWorkingSetBytes / 1024.0 / 1024.0;
        }

        public static Snapshot Read(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return default;

            int status = NtQueryInformationProcess(
                handle,
                ProcessVmCounters,
                out VM_COUNTERS_EX2 vm,
                (uint)Marshal.SizeOf<VM_COUNTERS_EX2>(),
                out _);

            if (status >= 0 && vm.WorkingSetSize != UIntPtr.Zero)
            {
                return new Snapshot(
                    (long)vm.PrivateWorkingSetSize,
                    (long)vm.WorkingSetSize,
                    (long)vm.PrivateUsage,
                    (long)vm.PeakWorkingSetSize);
            }

            var counters = new PROCESS_MEMORY_COUNTERS_EX
            {
                cb = (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS_EX>()
            };
            if (!GetProcessMemoryInfo(handle, out counters, counters.cb))
            {
                return default;
            }

            return new Snapshot(
                (long)counters.WorkingSetSize,
                (long)counters.WorkingSetSize,
                (long)counters.PrivateUsage,
                (long)counters.PeakWorkingSetSize);
        }

        public static Snapshot Self()
        {
            using var p = Process.GetCurrentProcess();
            return Read(p.Handle);
        }

        public static Snapshot OfProcess(int pid)
        {
            if (pid <= 0) return default;
            try
            {
                using var p = Process.GetProcessById(pid);
                return Read(p.Handle);
            }
            catch
            {
                return default;
            }
        }
    }
}
