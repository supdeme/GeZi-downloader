using System;

namespace GeZi.Core.Support
{
    /// <summary>「服务端忽略 Range 回了 200」的容忍闸门。</summary>
    public sealed class RangeDowngradeGate
    {
        /// <summary>默认容忍次数（与 refs/YunX 的 RANGE_IGNORED_TOLERANCE 一致）。</summary>
        public const int DefaultTolerance = 3;

        /// <summary>默认统计窗口（毫秒）。60 秒的依据：慢启动爬满 512 路约需 3~5 秒， 真降级时一个窗口内必然攒够容忍数；而偶发场景的间隔是分钟级。</summary>
        public const long DefaultWindowMs = 60_000;

        private readonly object _gate = new object();
        private int _count;
        private long _firstMs;

        /// <summary>本窗口内已发生的次数。</summary>
        public int Count
        {
            get { lock (_gate) { return _count; } }
        }

        /// <summary>重置（每次开始新下载时调，避免上次的残留影响这次）。</summary>
        public void Reset()
        {
            lock (_gate)
            {
                _count = 0;
                _firstMs = 0;
            }
        }

        /// <summary>记录一次「服务端回 200」。</summary>
        /// <param name="nowMs">当前时间（毫秒，调用方用 Environment.TickCount）。</param>
        /// <param name="tolerance">容忍次数，≤0 时用 。</param>
        /// <param name="windowMs">统计窗口，≤0 时用 。</param>
        /// <returns>true = 窗口内已超过容忍次数，应当按「服务端真的不支持 Range」处理； false = 还在容忍范围内，调用方应把这一片当普通失败重试。</returns>
        public bool Observe(long nowMs, int tolerance, long windowMs)
        {
            int tol = tolerance > 0 ? tolerance : DefaultTolerance;
            long win = windowMs > 0 ? windowMs : DefaultWindowMs;

            lock (_gate)
            {
                // ⚠️ 窗口过期必须**重置计数**而不是只换起点：
                // 否则一次持续一小时的低频偶发（每分钟一次）也会累加到 60，
                if (_count == 0 || nowMs - _firstMs > win || nowMs < _firstMs)
                {
                    _count = 1;
                    _firstMs = nowMs;
                }
                else
                {
                    _count++;
                }

                return _count > tol;
            }
        }
    }
}
