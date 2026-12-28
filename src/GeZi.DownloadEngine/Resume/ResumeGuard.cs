// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.DownloadEngine.Resume
{
    /// <summary>「资源标识（ETag / Last-Modified）这一关该不该放行」的唯一判据。</summary>
    public static class ResumeGuard
    {
        /// <summary>这次探测到的资源标识，还能不能沿用旧续传状态。</summary>
        /// <param name="oldValidator">续传记录里存的标识（可能为空 = 老记录）。</param>
        /// <param name="nowValidator">本次探测到的标识（可能为空 = 探测失败/CDN 不回）。</param>
        /// <param name="oldSourceKey">续传记录里的源文件指纹。</param>
        /// <param name="nowSourceKey">本次任务的源文件指纹。</param>
        /// <returns>true = 保留旧状态接着续；false = 这不是同一个文件，丢弃。</returns>
        public static bool ValidatorUsable(string oldValidator, string nowValidator,
            string oldSourceKey, string nowSourceKey)
        {
            bool hasOld = !string.IsNullOrEmpty(oldValidator);
            bool hasNow = !string.IsNullOrEmpty(nowValidator);

            // 老记录没有标识 → 向后兼容，放行（后面还有指纹与总长两道）
            if (!hasOld) return true;

            // 两边都有且完全一致 → 铁证，放行
            if (hasNow && string.Equals(oldValidator, nowValidator, StringComparison.Ordinal))
                return true;

            // 都不能单独判死 —— 交给本地源文件指纹裁决。
            return SourceKeyRule.Same(oldSourceKey, nowSourceKey);
        }

        /// <summary>续传安全余量的下限（字节）。</summary>
        public const long MinResumeSafetyMargin = 64L * 1024;

        /// <summary>安全余量向下对齐的粒度（字节）。</summary>
        private const long ResumeMarginAlign = 4L * 1024;

        /// <summary>崩溃续传时每个「下了半截」的分片该回退多少字节（纯判据，便于自检）。</summary>
        /// <param name="batchBytes">写合并批的字节上限；≤0 表示默认 16 MB。</param>
        /// <param name="partialChunks">有进度但未下完的分片数。</param>
        public static long ResumeSafetyMargin(long batchBytes, int partialChunks)
        {
            if (batchBytes <= 0) batchBytes = 16L * 1024 * 1024;
            if (batchBytes < MinResumeSafetyMargin) batchBytes = MinResumeSafetyMargin;

            long margin = partialChunks > 1 ? batchBytes / partialChunks : batchBytes;
            if (margin < MinResumeSafetyMargin) margin = MinResumeSafetyMargin;

            return margin - margin % ResumeMarginAlign;
        }

        /// <summary>续传位图与数据文件是否对得上：文件存在，且长度盖住位图里所有**已落盘**的字节。</summary>
        /// <param name="state">读出来的续传状态。</param>
        /// <param name="path">目标数据文件的路径。</param>
        /// <param name="needed">位图要求磁盘上至少有的字节数；0 表示位图里没有已完成的进度。</param>
        /// <param name="actual">数据文件当前长度；-1 表示文件不存在。</param>
        /// <returns>true = 可以接着续；false = 位图与磁盘脱节，应作废重下。</returns>
        public static bool DataFileMatchesResume(ResumeState state, string path,
            out long needed, out long actual)
        {
            needed = 0;
            actual = -1;

            if (state?.Chunks == null || state.Chunks.Length == 0 || string.IsNullOrEmpty(path))
            {
                return true;    // 没有进度可核对（或没有目标路径）：维持原有行为
            }

            foreach (ResumeChunk c in state.Chunks)
            {
                if (c == null || c.Position <= 0) continue;
                long end = c.Start + c.Position;
                if (end > needed) needed = end;
            }

            // 位图里一个字节都没下完 → 数据文件存不存在都不影响续传（下载自己会建）
            if (needed <= 0) return true;
            // 2026-12-22（issue #56）：File.Exists 瞬时 false（句柄/杀软）重试两次再判不存在。
            if (!System.IO.File.Exists(path))
            {
                System.Threading.Thread.Sleep(100);
                if (!System.IO.File.Exists(path))
                {
                    System.Threading.Thread.Sleep(150);
                    if (!System.IO.File.Exists(path)) return false;
                }
            }

            try
            {
                actual = new System.IO.FileInfo(path).Length;
            }
            catch
            {
                // 读不到长度（权限/被占用）时不擅自作废进度：交给后面真实的写入错误暴露。
                return true;
            }

            return actual >= needed;
        }
    }
}
