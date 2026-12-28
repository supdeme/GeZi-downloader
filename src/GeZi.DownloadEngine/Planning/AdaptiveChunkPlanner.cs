// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using GeZi.DownloadEngine.Framework;

namespace GeZi.DownloadEngine.Planning
{
    /// <summary>自适应分片：用我们自研引擎（）的算法切 bezzad 的分片。</summary>
    public sealed class AdaptiveChunkPlanner : IChunkPlanner
    {
        /// <summary>无状态单例（规划是纯函数，实例可全局共享）。</summary>
        public static readonly AdaptiveChunkPlanner Instance = new AdaptiveChunkPlanner();

        public string Name => "adaptive";

        public bool SupportsDynamicResplit => false;

        public Chunk[] Plan(long totalFileSize, DownloadConfiguration config)
        {
            if (config == null)
                config = new DownloadConfiguration();

            long startOffset = config.RangeLow;
            if (startOffset < 0)
                startOffset = 0;

            // 并发数：bezzad 里 ChunkCount 是「切几片」，我们借用它表达「几个连接」。
            // 真正想要的并发由调用方通过 ChunkCount/ParallelCount 传入。
            int threads = config.ChunkCount > 0 ? config.ChunkCount : 1;

            // 🚨 2026-11-22：只有顺序写需要「头部快点落盘」——它的进度是按连续前缀算的。
            //   共写不依赖连续性，传 false 就走原规则，片表与以前逐字节相同。
            bool zoomHead = config.StorageMode == GeZi.DownloadEngine.Storage.StorageMode.Sequential;

            // 🚨 2026-11-22：顺序写要把片长压到「窗口 ÷ 并发」以内，否则 spinner
            long seqMaxSegBytes = 0;
            // 2026-11-22：分片落盘（SequentialFragmentMerge）没有重排窗口，片长不需要被窗口约束 ——
            if (zoomHead && !config.SequentialFragmentMerge)
            {
                long window = config.SequentialWindowBytes;
                if (window <= 0)
                    window = GeZi.Core.Support.DownloadSizing.SequentialWindowBytes(threads);
                int conn = threads > 0 ? threads : 1;
                seqMaxSegBytes = window / conn;
            }

            List<(long Start, long End)> ranges = ChunkSplitter.Split(totalFileSize, threads, zoomHead, seqMaxSegBytes);

            if (ranges.Count == 0)
            {
                // 空文件 / 零长度：给一片占位，避免调用方拿到空数组后除零或空引用。
                return new[] { StaticChunkPlanner.NewChunk("0", startOffset, startOffset, config) };
            }

            var chunks = new Chunk[ranges.Count];
            for (int i = 0; i < ranges.Count; i++)
            {
                long start = startOffset + ranges[i].Start;
                long end = startOffset + ranges[i].End;
                chunks[i] = StaticChunkPlanner.NewChunk(i.ToString(), start, end, config);
            }

            return chunks;
        }
    }
}
