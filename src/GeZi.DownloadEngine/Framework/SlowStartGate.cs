// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Threading;

namespace GeZi.DownloadEngine.Framework
{
    /// <summary>慢启动闸门：**分批**放行 worker，而不是一次性把 256/512 条连接全捅出去。</summary>
    public class SlowStartGate
    {
        // 🚨 2026-11-08 用户实测后拍板：「线程爬升确实有点慢了改回以前的吧」。

        private readonly int _maxWorkers;
        private int _allowed;

        /// <summary>创建一个闸门。 小于 1 时按 1 处理。</summary>
        public SlowStartGate(int maxWorkers)
        {
            _maxWorkers = maxWorkers < 1 ? 1 : maxWorkers;
            // 初始只放行 1 路：先确认「一条连接能通、能拿到数据」，再谈放量。
            _allowed = 1;
        }

        /// <summary>目标并发上限。</summary>
        public int MaxWorkers { get { return _maxWorkers; } }

        /// <summary>当前已放行的 worker 数。</summary>
        public int Allowed { get { return Volatile.Read(ref _allowed); } }

        /// <summary>是否已经放到上限。</summary>
        public bool Done { get { return Allowed >= _maxWorkers; } }

        /// <summary>算出「再放一批」之后应该是多少路。</summary>
        public static int NextAllowed(int current, int maxWorkers)
        {
            int max = maxWorkers < 1 ? 1 : maxWorkers;
            if (current < 1) return 1;
            if (current >= max) return max;
            if (current == 1) return Math.Min(2, max);

            // 纯平方：current² 超过 max 时直接封顶（256²=65536 对 3000/4096 上限就是一步到顶）。
            if (current > max / current) return max;
            int nextSquared = current * current;
            return nextSquared > max ? max : nextSquared;
        }

        /// <summary>推进到下一批。返回推进后的放行数；已经到上限时原样返回。</summary>
        public int Advance()
        {
            int cur = Volatile.Read(ref _allowed);
            int next = NextAllowed(cur, _maxWorkers);
            if (next > cur)
                Interlocked.Exchange(ref _allowed, next);
            return next;
        }

        /// <summary>直接放到满（下载失败重试 / 用户暂停后恢复时用，跳过爬坡）。</summary>
        public void OpenAll()
        {
            Interlocked.Exchange(ref _allowed, _maxWorkers);
        }

        /// <summary>判断某个 worker（序号从 0 开始）是否已经被放行。</summary>
        public bool IsAllowed(int workerIndex)
        {
            return workerIndex < Allowed;
        }
    }
}
