// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using System.Threading;

namespace GeZi.Core.Support
{
    /// <summary>连接计数器（2026-11-21 新增，**只读诊断**，不参与任何调度决策）。</summary>
    public static class ConnectionCounter
    {
        private static int _active;
        private static long _totalOpened;
        private static long _windowStartTicks;
        private static int _windowOpened;

        /// <summary>当前活跃连接数（已打开、尚未释放）。</summary>
        public static int Active
        {
            get { return Volatile.Read(ref _active); }
        }

        /// <summary>进程启动以来累计打开的连接数。</summary>
        public static long TotalOpened
        {
            get { return Interlocked.Read(ref _totalOpened); }
        }

        /// <summary>最近一个滑动窗口内新建连接数（用于算每秒速率）。</summary>
        public static int WindowOpened
        {
            get { return Volatile.Read(ref _windowOpened); }
        }

        /// <summary>滑动窗口起点（UTC ticks）。</summary>
        public static long WindowStartTicks
        {
            get { return Interlocked.Read(ref _windowStartTicks); }
        }

        /// <summary>一条连接被打开时调用。</summary>
        public static void OnOpened()
        {
            Interlocked.Increment(ref _active);
            Interlocked.Increment(ref _totalOpened);
            Interlocked.Increment(ref _windowOpened);
            if (Interlocked.Read(ref _windowStartTicks) == 0)
            {
                Interlocked.CompareExchange(ref _windowStartTicks, DateTime.UtcNow.Ticks, 0);
            }
        }

        /// <summary>一条连接被释放时调用。重复调用不会把活跃数打成负数。</summary>
        public static void OnClosed()
        {
            int after = Interlocked.Decrement(ref _active);
            if (after < 0)
            {
                // 防御：配对失误（比如 Dispose 被调两次）不能把活跃数打成负数，
                // 否则诊断包会显示「-3 条连接」这种没法解释的数字。
                Interlocked.Exchange(ref _active, 0);
            }
        }

        /// <summary>取最近一个窗口的「每秒新建连接数」。</summary>
        public static double ConnectionsPerSecond()
        {
            long start = Interlocked.Read(ref _windowStartTicks);
            if (start == 0)
                return 0;

            long elapsedTicks = DateTime.UtcNow.Ticks - start;
            long elapsedMs = elapsedTicks / TimeSpan.TicksPerMillisecond;
            if (elapsedMs <= 0)
                return 0;

            int opened = Volatile.Read(ref _windowOpened);

            // 满 1 秒就开新窗口：把计数清零，起点前移。
            // 用 CAS 保证只有一个线程重置成功，其他线程按新窗口读数。
            if (elapsedMs >= 1000)
            {
                long newStart = DateTime.UtcNow.Ticks;
                if (Interlocked.CompareExchange(ref _windowStartTicks, newStart, start) == start)
                {
                    Interlocked.Exchange(ref _windowOpened, 0);
                }
                return opened * 1000.0 / elapsedMs;
            }

            return opened * 1000.0 / elapsedMs;
        }

        /// <summary>测试用：清零所有计数。</summary>
        public static void Reset()
        {
            Interlocked.Exchange(ref _active, 0);
            Interlocked.Exchange(ref _totalOpened, 0);
            Interlocked.Exchange(ref _windowOpened, 0);
            Interlocked.Exchange(ref _windowStartTicks, 0);
        }
    }
}
