// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;

namespace GeZi.DownloadEngine
{
    /// <summary>把「总连接预算」按**文件大小比例**分给一批下载任务。</summary>
    public static class ThreadAllocator
    {
        /// <summary>单网盘的总连接预算（2026-11-08 测试期从 512 提到 2048，与 PanConnBudget 和 ChunkSplitter.MaxRealConcurrency 同步）。</summary>
        public const int DefaultBudget = 2048;

        /// <summary>单个文件至少给几条连接 —— 保证小文件也下得动，不会被大文件挤成 0。</summary>
        public const int MinPerFile = 4;

        /// <summary>按大小比例分配线程数，返回与入参等长的数组。</summary>
        /// <param name="sizes">每个任务的文件字节数（未知填 0 或负数）。</param>
        /// <param name="perFileCap">用户设的「单文件并发连接数」，同时是每项的上限。</param>
        /// <param name="budget">总预算。</param>
        /// <param name="minPerFile">每项下限。</param>
        /// <param name="concurrency">同时最多跑几个任务（= 设置页的「同时下载任务数」）。</param>
        /// <remarks>
        /// · **只有一个文件** → 直接给 <paramref name="perFileCap"/>（行为与改动前一致）。
        /// · **多个文件等大** → 退化成"平分"，与 Python 版行为一致。
        /// · **大小全未知** → 也退回平分，不会把所有任务饿到只剩下限。
        /// · 结果永远落在 [<paramref name="minPerFile"/>, <paramref name="perFileCap"/>]。
        /// 调度器用信号量限制**同时只跑
        /// <paramref name="concurrency"/> 个**任务，所以 N 个文件其实是分
        /// ⌈N/concurrency⌉ 批跑完的。如果预算只按 512 分给全部 N 个，
        /// 文件一多（比如 200 个）每份就被压到下限 4 路 —— 而同时其实只有 3 个在跑，
        /// 白白浪费了额度。所以这里把预算乘上"批数"：
        /// <c>有效预算 = budget × ⌈N / concurrency⌉</c>，
        /// 这样**同时**在跑的那几个加起来正好落在 budget 附近，而文件之间的
        /// **大小比例关系完全不变**（放大系数是统一的）。
        /// </remarks>
        public static int[] Allocate(IList<long> sizes, int perFileCap,
            int budget = DefaultBudget, int minPerFile = MinPerFile, int concurrency = 1)
        {
            int cap = Math.Max(1, perFileCap);
            if (minPerFile < 1) minPerFile = 1;
            if (minPerFile > cap) minPerFile = cap;

            int n = sizes == null ? 0 : sizes.Count;
            var result = new int[n];
            if (n == 0) return result;

            if (n == 1)
            {
                result[0] = cap;             // 单文件：保持原行为
                return result;
            }

            // 有效预算：按"要分几批才跑完"放大（见 remarks）
            int k = Math.Max(1, concurrency);
            int waves = (n + k - 1) / k;
            long effBudget = (long)budget * Math.Max(1, waves);

            long total = 0;
            for (int i = 0; i < n; i++)
                if (sizes[i] > 0) total += sizes[i];

            if (total <= 0)
            {
                // 大小未知 → 退回"平分"（Python 版行为），避免所有任务只吃下限
                long even = effBudget / n;
                if (even < minPerFile) even = minPerFile;
                if (even > cap) even = cap;
                for (int i = 0; i < n; i++) result[i] = (int)even;
                return result;
            }

            for (int i = 0; i < n; i++)
            {
                double share = sizes[i] > 0 ? effBudget * ((double)sizes[i] / total) : 0;
                int t = (int)Math.Round(share);
                if (t < minPerFile) t = minPerFile;   // 下限：小文件也要下得动
                if (t > cap) t = cap;                 // 上限：不超过用户设的单文件档位
                result[i] = t;
            }

            // ⚠️ 扣的时候不能把任何一项压到下限以下 —— **下限优先于预算**：
            // 宁可总量略微超预算，也不能让小文件下不动（这正是用户强调的那句
            long sum = 0;
            for (int i = 0; i < n; i++) sum += result[i];
            int guard = 0;
            while (sum > effBudget && guard++ < 100000)
            {
                int best = -1;
                for (int i = 0; i < n; i++)
                    if (result[i] > minPerFile && (best < 0 || result[i] > result[best]))
                        best = i;
                if (best < 0) break;   // 所有项都到下限了，无法再扣
                result[best]--;
                sum--;
            }

            // ⚠️ 必须**保持大小比例**：slack 只在「未封顶的文件」之间按 size 比例分摊。
            // 绝不能平均加 —— 那会退化成"平均分配"，直接违背用户当初的要求
            for (int round = 0; round < 64; round++)
            {
                long used = 0;
                for (int i = 0; i < n; i++) used += result[i];
                long slack = effBudget - used;
                if (slack <= 0) break;

                long activeSize = 0;
                for (int i = 0; i < n; i++)
                    if (sizes[i] > 0 && result[i] < cap) activeSize += sizes[i];
                if (activeSize <= 0) break;     // 全部封顶 / 全是未知大小 → 无料可分

                bool progressed = false;
                for (int i = 0; i < n; i++)
                {
                    if (sizes[i] <= 0 || result[i] >= cap) continue;
                    long add = slack * sizes[i] / activeSize;   // 按比例
                    if (add <= 0) continue;
                    long room = cap - result[i];
                    if (add > room) add = room;                 // 不许越过单文件上限
                    result[i] += (int)add;
                    progressed = true;
                }
                if (progressed) continue;

                // 比例分摊后 floor 全为 0（slack 已不够让每个 active 项各 +1）
                for (int pass = 0; pass < n && slack > 0; pass++)
                {
                    int best = -1;
                    for (int i = 0; i < n; i++)
                    {
                        if (sizes[i] <= 0 || result[i] >= cap) continue;
                        if (best < 0 || sizes[i] > sizes[best]) best = i;
                    }
                    if (best < 0) break;
                    result[best]++;
                    slack--;
                }
                break;
            }

            return result;
        }
    }
}
