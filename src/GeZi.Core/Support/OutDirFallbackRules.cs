// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;

namespace GeZi.Core.Support
{
    /// <summary>下载目录「不可写时降级」的判据（纯函数，可自检）。</summary>
    public static class OutDirFallbackRules
    {
        /// <summary>降级候选目录的最低剩余空间（1GB）：再低的盘放不下一个像样的文件。</summary>
        public const long MinFreeBytes = 1024L * 1024 * 1024;

        /// <summary>按顺序挑第一个「可写且空间够」的候选。</summary>
        /// <param name="candidates">候选目录（按优先级）。</param>
        /// <param name="writable">判断是否可写。</param>
        /// <param name="freeOf">取剩余字节；返回 &lt;= 0 表示查不到（按放行处理）。</param>
        /// <returns>选中的目录；全部不可用时返回 null。</returns>
        public static string Pick(IEnumerable<string> candidates,
                                  Func<string, bool> writable,
                                  Func<string, long> freeOf)
        {
            if (candidates == null) return null;

            foreach (string c in candidates)
            {
                if (string.IsNullOrEmpty(c)) continue;
                if (writable == null || !writable(c)) continue;

                long free = freeOf != null ? freeOf(c) : 0;
                if (free > 0 && free < MinFreeBytes) continue;

                return c;
            }

            return null;
        }
    }
}
