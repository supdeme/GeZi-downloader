// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using GeZi.DownloadEngine.Framework;

namespace GeZi.DownloadEngine.Planning
{
    /// <summary>分片规划器：决定一个文件被切成哪些区间。</summary>
    public interface IChunkPlanner
    {
        /// <summary>规划器名字，仅用于日志与诊断。</summary>
        string Name { get; }

        /// <summary>是否支持运行期把一个大分片再切小（工作窃取）。</summary>
        bool SupportsDynamicResplit { get; }

        /// <summary>规划分片区间。</summary>
        /// <param name="totalFileSize">文件总字节数（已扣除 RangeLow 之后的有效长度）。</param>
        /// <param name="config">下载配置，实现方只读取自己需要的字段（ChunkCount / RangeLow 等）。</param>
        /// <returns>按起点升序、互不重叠、首尾相接覆盖整个文件的分片数组。</returns>
        Chunk[] Plan(long totalFileSize, DownloadConfiguration config);
    }
}
