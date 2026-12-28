// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using GeZi.DownloadEngine.Framework;

namespace GeZi.DownloadEngine.Planning
{
    /// <summary>bezzad 原生分片：静态等分。</summary>
    public sealed class StaticChunkPlanner : IChunkPlanner
    {
        /// <summary>无状态单例（规划是纯函数，实例可全局共享）。</summary>
        public static readonly StaticChunkPlanner Instance = new StaticChunkPlanner();

        public string Name => "static";

        public bool SupportsDynamicResplit => false;

        public Chunk[] Plan(long totalFileSize, DownloadConfiguration config)
        {
            if (config == null)
                config = new DownloadConfiguration();

            int chunkCount = config.ChunkCount;
            long startOffset = config.RangeLow;

            if (startOffset < 0)
                startOffset = 0;

            if (totalFileSize < chunkCount)
                chunkCount = (int)totalFileSize;

            if (chunkCount < 1)
                chunkCount = 1;

            long chunkSize = totalFileSize / chunkCount;

            var chunks = new Chunk[chunkCount];
            for (int i = 0; i < chunkCount; i++)
            {
                long startPosition = startOffset + (i * chunkSize);
                long endPosition = startPosition + chunkSize - 1;
                chunks[i] = NewChunk(i.ToString(), startPosition, endPosition, config);
            }

            // 余数全塞给最后一片（与 bezzad 原生一致）。
            chunks[chunks.Length - 1].End += totalFileSize % chunkCount;

            return chunks;
        }

        /// <summary>造一个分片，并把配置里的重试次数与超时灌进去。</summary>
        internal static Chunk NewChunk(string id, long start, long end, DownloadConfiguration config)
        {
            var chunk = new Chunk(start, end)
            {
                Id = id,
                MaxTryAgainOnFailover = config.MaxTryAgainOnFailover,
                Timeout = config.Timeout
            };
            return chunk;
        }
    }
}
