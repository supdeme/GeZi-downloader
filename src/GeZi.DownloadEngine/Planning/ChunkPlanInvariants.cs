// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using GeZi.DownloadEngine.Framework;

namespace GeZi.DownloadEngine.Planning
{
    /// <summary>分片规划的不变量（T39）。</summary>
    public static class ChunkPlanInvariants
    {
        /// <summary>校验一份区间表是否「升序、不重叠、首尾相接、完整覆盖 [startOffset, startOffset+total)」。</summary>
        public static List<string> Validate(long totalFileSize, long startOffset,
            IReadOnlyList<(long Start, long End)> ranges)
        {
            var errors = new List<string>();

            if (totalFileSize <= 0)
            {
                return errors;
            }

            if (ranges == null || ranges.Count == 0)
            {
                errors.Add("分片表为空，但计划长度是 " + totalFileSize);
                return errors;
            }

            if (startOffset < 0)
            {
                errors.Add("起始偏移为负：" + startOffset);
                startOffset = 0;
            }

            long sum = 0;
            long cursor = startOffset;

            for (int i = 0; i < ranges.Count; i++)
            {
                long start = ranges[i].Start;
                long end = ranges[i].End;

                if (end < start)
                {
                    errors.Add("第 " + i + " 片是空区间 [" + start + ", " + end + "]");
                    continue;
                }

                if (start != cursor)
                {
                    if (start < cursor)
                    {
                        errors.Add("第 " + i + " 片与前一片重叠：前一片到 " + (cursor - 1)
                                   + "，本片从 " + start + " 开始");
                    }
                    else
                    {
                        errors.Add("第 " + i + " 片之前有空洞：从 " + cursor + " 到 " + (start - 1)
                                   + " 没有任何分片覆盖");
                    }
                }

                sum += end - start + 1;
                cursor = end + 1;
            }

            long expectedEnd = startOffset + totalFileSize;
            if (cursor != expectedEnd)
            {
                errors.Add("分片总覆盖 [" + startOffset + ", " + (cursor - 1) + "]，应为 ["
                           + startOffset + ", " + (expectedEnd - 1) + "]");
            }

            if (sum != totalFileSize)
            {
                errors.Add("各片长度之和 " + sum + " != 计划长度 " + totalFileSize);
            }

            return errors;
        }

        /// <summary>同上，输入是规划器产出的 数组。</summary>
        public static List<string> Validate(long totalFileSize, long startOffset, Chunk[] chunks)
        {
            if (chunks == null)
            {
                return Validate(totalFileSize, startOffset, (IReadOnlyList<(long, long)>)null);
            }

            var ranges = new List<(long Start, long End)>(chunks.Length);
            foreach (Chunk chunk in chunks)
            {
                if (chunk == null)
                {
                    ranges.Add((startOffset, startOffset - 1));
                    continue;
                }

                ranges.Add((chunk.Start, chunk.End));
            }

            return Validate(totalFileSize, startOffset, ranges);
        }

        /// <summary>开发期断言：规划结果必须合法。</summary>
        [Conditional("DEBUG")]
        public static void EnsureValid(string where, long totalFileSize, long startOffset,
            IReadOnlyList<(long Start, long End)> ranges)
        {
            List<string> errors = Validate(totalFileSize, startOffset, ranges);
            if (errors.Count == 0)
            {
                return;
            }

            string message = "[分片不变量] " + where + " 产出了非法的分片表（total=" + totalFileSize
                             + ", start=" + startOffset + "，共 " + (ranges?.Count ?? 0) + " 片）："
                             + string.Join("；", errors);
            Debug.WriteLine(message);
            throw new InvalidOperationException(message);
        }

        /// <summary>开发期断言（ 数组版本）。</summary>
        [Conditional("DEBUG")]
        public static void EnsureValid(string where, long totalFileSize, long startOffset, Chunk[] chunks)
        {
            List<string> errors = Validate(totalFileSize, startOffset, chunks);
            if (errors.Count == 0)
            {
                return;
            }

            string message = "[分片不变量] " + where + " 产出了非法的分片表（total=" + totalFileSize
                             + ", start=" + startOffset + "，共 " + (chunks?.Length ?? 0) + " 片）："
                             + string.Join("；", errors);
            Debug.WriteLine(message);
            throw new InvalidOperationException(message);
        }
    }
}
