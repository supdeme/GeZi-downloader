using System;
using System.Collections.Generic;

namespace GeZi.Core.Support
{
    /// <summary>慢连接看门狗的**纯计算**部分（无 I/O、无状态、可自检）。</summary>
    public static class SlowWatchdog
    {
        /// <summary>死亡底线：低于这条线的连接，不管同伴多慢都值得换一条。</summary>
        public const long DeathFloorBps = 4L * 1024;

        /// <summary>中位数默认采样下限：少于 2 个样本时中位数没有统计意义。</summary>
        public const int MinMedianSamples = 2;

        /// <summary>求中位数。空集合返回 0；单个样本返回该样本。</summary>
        /// <param name="values">各连接本轮速度（字节/秒），负数按 0 计入。</param>
        /// <returns>中位数；样本为空返回 0。</returns>
        public static double Median(IList<double> values)
        {
            if (values == null || values.Count == 0)
                return 0;

            var sorted = new List<double>(values.Count);
            for (int i = 0; i < values.Count; i++)
            {
                double v = values[i];
                sorted.Add(v > 0 ? v : 0);
            }
            sorted.Sort();

            int n = sorted.Count;
            if ((n & 1) == 1)
                return sorted[n / 2];
            return (sorted[n / 2 - 1] + sorted[n / 2]) / 2.0;
        }

        /// <summary>由中位数算出供看门狗使用的动态判慢线（字节/秒）。</summary>
        /// <param name="medianBps">中位数速度；≤0 表示本轮样本不足、返回 0（调用方应保留上一轮的值）。</param>
        /// <param name="ratio">判慢比例（默认 0.5）；≤0 视为关闭相对判据、返回 0。</param>
        /// <returns>动态判慢线；0 表示「本轮不更新」。</returns>
        public static long DynamicFloorFromMedian(double medianBps, double ratio)
        {
            if (medianBps <= 0 || ratio <= 0)
                return 0;
            return (long)(medianBps * ratio);
        }

        /// <summary>本轮实际生效的判慢线。 🚨 **要害**：动态线有效时，**绝不把按网盘分档的绝对下限 max 进来** —— 只要还把 16 KB/s 的绝对线取 max，全员 13.5 KB/s 就还是会被全判慢，白改一场。</summary>
        /// <param name="dynamicFloor">动态判慢线（中位数 × 比例）；0 表示本轮没有。</param>
        /// <param name="absoluteFloor">按网盘分档的绝对下限（兜底用）。</param>
        /// <param name="deathFloor">死亡底线，默认 。</param>
        /// <returns>生效的判慢线，恒 ≥ deathFloor（deathFloor ≤0 时按 ）。</returns>
        public static long EffectiveFloor(long dynamicFloor, long absoluteFloor, long deathFloor)
        {
            long death = deathFloor > 0 ? deathFloor : DeathFloorBps;
            long chosen = dynamicFloor > 0 ? dynamicFloor : absoluteFloor;
            return chosen > death ? chosen : death;
        }

        /// <summary>重连成本的保守估计（毫秒）：TCP + TLS 握手 + 请求头，实测 200~600ms。</summary>
        public const long ReconnectCostMs = 1000;

        /// <summary>收尾期的重连成本门槛（毫秒）。</summary>
        public const long EndgameReconnectCostMs = 5000;

        /// <summary>判慢之后，这条连接**到底值不值得**断开重连。</summary>
        /// <param name="bps">本窗口实测速度（字节/秒）。</param>
        /// <param name="remainingBytes">该分片剩余字节数。</param>
        /// <param name="costMs">重连成本估计（毫秒）；≤0 时用 。</param>
        public static bool ShouldReconnect(double bps, long remainingBytes, long costMs)
        {
            if (remainingBytes <= 0)
                return false;                       // 已经下完，没什么可换的

            long cost = costMs > 0 ? costMs : ReconnectCostMs;
            if (bps <= 0)
                return true;                        // 窗口内 0 字节 = 彻底挂死，必须换

            double remainMs = remainingBytes * 1000.0 / bps;
            return remainMs > cost;
        }

        /// <summary>的默认成本重载。</summary>
        public static bool ShouldReconnect(double bps, long remainingBytes)
        {
            return ShouldReconnect(bps, remainingBytes, ReconnectCostMs);
        }
    }
}
