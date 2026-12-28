// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.Core.Support
{
    /// <summary>全局并发预算的**纯计算**部分（无 I/O、无状态、可自检）。</summary>
    public static class ConcurrencyBudget
    {
        /// <summary>单任务连接上限（与历史值一致）。</summary>
        public const int PerTaskCap = 64;

        /// <summary>自动模式的全局硬顶。</summary>
        public const int GlobalCap = 256;

        /// <summary>自动模式的下限：再小的机器也别低于这个数，否则批量下载退化成单线程。</summary>
        public const int GlobalFloor = 64;

        /// <summary>1GB 的字节数（语义常量，测试里也用）。</summary>
        public const long Gb = 1024L * 1024 * 1024;

        /// <summary>算全局并发上限。</summary>
        /// <param name="availableMemoryBytes">可用内存字节数（&lt;= 0 时按 CPU 一维推导）。</param>
        /// <param name="cpuCount">逻辑核数（&lt;= 0 按 1 算）。</param>
        /// <param name="explicitTier">用户显式档位（&gt; 0 时直接返回它，不做推导）。</param>
        public static int GlobalFor(long availableMemoryBytes, int cpuCount, int explicitTier)
        {
            if (explicitTier > 0)
                return explicitTier;

            int cpu = cpuCount > 0 ? cpuCount : 1;
            long byCpu = (long)cpu * 64L;

            long cap = byCpu;
            if (availableMemoryBytes > 0)
            {
                long memGb = availableMemoryBytes / Gb;
                long byMem = memGb * 64L;
                if (byMem < cap) cap = byMem;
            }

            if (cap < GlobalFloor) cap = GlobalFloor;
            if (cap > GlobalCap) cap = GlobalCap;
            return (int)cap;
        }

        /// <summary>显式档位下的全局预算 = 档位天花板 × 计划任务数（不夹：用户明确要求速度优先，3 任务各拿满档位）。</summary>
        /// <param name="tierCeiling">档位天花板（≤ 0 表示未配置）。</param>
        /// <param name="plannedTasks">同时下载任务数（≤ 0 按 1）。</param>
        /// <returns>全局预算；档位未配置时返回 0（调用方走自动推导）。</returns>
        public static int ForExplicit(int tierCeiling, int plannedTasks)
        {
            if (tierCeiling <= 0) return 0;
            int tasks = plannedTasks > 0 ? plannedTasks : 1;
            long v = (long)tierCeiling * tasks;
            if (v > int.MaxValue) return int.MaxValue;
            return (int)v;
        }

        /// <summary>单任务申请值按全局预算夹一道（全局越小，单任务越不可能开满 64）。</summary>
        public static int PerTaskFor(int globalBudget)
        {
            if (globalBudget <= 0) return PerTaskCap;
            return Math.Min(PerTaskCap, Math.Max(1, globalBudget));
        }

        /// <summary>把一次并发申请夹进预算：先夹单任务上限，再夹「全局还剩多少」。</summary>
        public static int Clamp(int want, int globalBudget, int alreadyInFlight)
        {
            int budget = globalBudget > 0 ? globalBudget : GlobalCap;
            int w = want < 1 ? 1 : Math.Min(want, PerTaskFor(budget));

            int inFlight = alreadyInFlight > 0 ? alreadyInFlight : 0;
            int remaining = budget - inFlight;
            if (remaining < 1) return 0;
            return Math.Min(w, remaining);
        }

        /// <summary>本机当前可用内存（失败返回 0，交给 CPU 一维推导）。</summary>
        public static long AvailableMemoryBytes()
        {
            try
            {
                var status = new MemoryStatusEx();
                status.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(MemoryStatusEx));
                if (!GlobalMemoryStatusEx(ref status))
                    return 0;
                return status.ullAvailPhys > long.MaxValue ? long.MaxValue : (long)status.ullAvailPhys;
            }
            catch
            {
                return 0;
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

        /// <summary>本机逻辑核数（失败按 1）。</summary>
        public static int CpuCount()
        {
            try { return Environment.ProcessorCount; }
            catch { return 1; }
        }
    }
}
