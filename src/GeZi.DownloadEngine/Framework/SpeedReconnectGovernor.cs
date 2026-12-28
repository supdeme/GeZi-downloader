// GeZi - 夸克/UC/阿里/迅雷 网盘下载器

using System;
using System.Threading;

namespace GeZi.DownloadEngine.Framework;

/// <summary>全局「慢连接重连」节流器 —— 防止重连风暴。</summary>
internal static class SpeedReconnectGovernor
{
    /// <summary>滚动窗口长度（毫秒）。</summary>
    public const int WindowMs = 10000;

    /// <summary>一个窗口内最多允许几次「因慢而重连」。</summary>
    public const int MaxPerWindow = 4;

    private static long _windowStartTicks;
    private static int _countInWindow;

    /// <summary>申请一次「因慢而重连」的许可。</summary>
    /// <returns>拿到许可返回 true；被节流返回 false（调用方应放弃本次重连）。</returns>
    public static bool TryAcquire()
    {
        long now = DateTime.UtcNow.Ticks;

        // 用 CAS 循环决定「谁负责开新窗口」。
        while (true)
        {
            long start = Interlocked.Read(ref _windowStartTicks);
            long elapsedMs = start == 0 ? long.MaxValue : (now - start) / TimeSpan.TicksPerMillisecond;

            if (elapsedMs < WindowMs)
            {
                int used = Interlocked.Increment(ref _countInWindow);
                return used <= MaxPerWindow;
            }

            if (Interlocked.CompareExchange(ref _windowStartTicks, now, start) == start)
            {
                Interlocked.Exchange(ref _countInWindow, 0);
                int used = Interlocked.Increment(ref _countInWindow);
                return used <= MaxPerWindow;
            }
            // 别人抢先重置了窗口，重读状态再来一轮。
        }
    }

    /// <summary>测试用：把窗口和计数清零。</summary>
    public static void Reset()
    {
        Interlocked.Exchange(ref _windowStartTicks, 0);
        Interlocked.Exchange(ref _countInWindow, 0);
    }
}
