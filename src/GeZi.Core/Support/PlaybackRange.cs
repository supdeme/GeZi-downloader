// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Core.Support
{
    /// <summary>边下边看：本地播放代理的请求分类判据（纯函数，自检覆盖）。</summary>
    public static class PlaybackRange
    {
        /// <summary>≤ 这个长度的范围视为探测请求（读 box 头、索引片段）。</summary>
        public const long ProbeMaxBytes = 1024 * 1024;

        /// <summary>落在文件尾部这个窗口内的请求视为索引区访问。</summary>
        public const long TailWindowBytes = 16L * 1024 * 1024;

        /// <summary>救援通道一次最多补这么多字节（只救索引/探测这类小区间）。</summary>
        public const long RescueMaxBytes = 4 * 1024 * 1024;

        /// <summary>这个请求是不是「探测/索引」而非数据流。</summary>
        /// <param name="start">请求起点（含）。</param>
        /// <param name="end">请求终点（含，已按 8MB 封顶前或后的值都可）。</param>
        /// <param name="total">文件总长（未知/0 时按数据流处理）。</param>
        /// <param name="suffix">是不是 bytes=-N 形态（读最后 N 字节）。</param>
        public static bool IsProbe(long start, long end, long total, bool suffix)
        {
            if (total <= 0)
                return false;
            if (suffix)
                return true;
            if (end < start)
                return false;
            if (end - start + 1 <= ProbeMaxBytes)
                return true;
            return start >= total - TailWindowBytes;
        }
    }
}