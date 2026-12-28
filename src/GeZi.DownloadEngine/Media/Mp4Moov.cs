// 鸽子下载器 — 多网盘下载器

using System;
using System.Collections.Generic;

namespace GeZi.DownloadEngine.Media
{
    /// <summary>MP4 里 moov（索引表）的位置信息。</summary>
    public sealed class Mp4MoovInfo
    {
        /// <summary>moov 在文件内的绝对偏移。</summary>
        public long Offset;

        /// <summary>moov 整个 box 的字节数（含 8 字节 box 头）。</summary>
        public long Size;

        /// <summary>是否位于文件尾部（即 mdat 之后）。</summary>
        public bool IsAtTail;

        public override string ToString()
        {
            return "moov@" + Offset + " size=" + Size + (IsAtTail ? " (tail)" : " (head)");
        }
    }

    /// <summary>极简 MP4/ISO-BMFF 结构解析：只为回答一个问题 —— 索引表 moov 到底在文件开头还是结尾？</summary>
    public static class Mp4Moov
    {
        /// <summary>读头部时建议的字节数。正常文件前几个 box 的头部都在这个范围内。</summary>
        public const int HeadProbeBytes = 64 * 1024;

        /// <summary>从 mdat 结尾往后读的字节数。</summary>
        public const int TailProbeBytes = 128 * 1024;

        /// <summary>判断这个文件是否值得做「moov 优先」。</summary>
        public static bool LooksLikeMp4(string fileNameOrUrl)
        {
            if (string.IsNullOrEmpty(fileNameOrUrl)) return false;
            string s = fileNameOrUrl;
            int q = s.IndexOf('?');
            if (q >= 0) s = s.Substring(0, q);
            int dot = s.LastIndexOf('.');
            if (dot < 0 || dot == s.Length - 1) return false;
            string ext = s.Substring(dot + 1).ToLowerInvariant();
            return ext == "mp4" || ext == "m4v" || ext == "mov";
        }

        /// <summary>从文件头部的字节里解析 box 链，找出 mdat 的结束位置。</summary>
        /// <param name="head">文件开头若干字节（至少 32 字节，建议 ）。</param>
        /// <param name="headLength">head 里有效字节数。</param>
        /// <param name="totalSize">文件总长度（用于判断 mdat 是否吃到尾）。</param>
        /// <param name="mdatEnd">输出：mdat box 结束处的绝对偏移。</param>
        public static bool TryFindMdatEnd(byte[] head, int headLength, long totalSize, out long mdatEnd)
        {
            mdatEnd = -1;
            if (head == null || headLength < 8 || totalSize <= 0) return false;

            long pos = 0;
            // 只看头部能覆盖的范围；box 链一般不超过 4 个
            for (int guard = 0; guard < 16; guard++)
            {
                if (pos + 8 > headLength) return false;
                long size = ReadU32(head, (int)pos);
                string type = ReadType(head, (int)pos + 4);
                long headerLen = 8;

                if (size == 1)
                {
                    // 64 位 largesize
                    if (pos + 16 > headLength) return false;
                    size = ReadU64(head, (int)pos + 8);
                    headerLen = 16;
                }
                else if (size == 0)
                {
                    // size==0 表示"延伸到文件末尾"，只有 mdat 会这么写
                    if (type == "mdat") return false;
                    return false;
                }

                if (size < headerLen) return false;          // 明显损坏
                long boxEnd = pos + size;
                if (boxEnd > totalSize) return false;        // 超出文件，别乱猜

                if (type == "moov")
                {
                    // 头部就有 moov —— 已经是 faststart，不需要任何特殊处理
                    return false;
                }

                if (type == "mdat")
                {
                    // mdat 之后还有内容（moov/free 等）才值得做
                    if (boxEnd < totalSize) { mdatEnd = boxEnd; return true; }
                    return false;
                }

                // 跳过未知 box（ftyp / free / wide / uuid / moof …）
                pos = boxEnd;
                if (pos >= totalSize) return false;
            }
            return false;
        }

        /// <summary>在文件尾部读到的字节里找 moov。</summary>
        /// <param name="tail">从某个绝对偏移开始读到文件尾的字节。</param>
        /// <param name="tailLength">有效字节数。</param>
        /// <param name="tailStartOffset">tail[0] 对应的文件绝对偏移。</param>
        /// <param name="totalSize">文件总长度。</param>
        /// <param name="info">输出 moov 位置。</param>
        public static bool TryFindMoovInTail(byte[] tail, int tailLength, long tailStartOffset,
                                             long totalSize, out Mp4MoovInfo info)
        {
            info = null;
            if (tail == null || tailLength < 8) return false;

            // 先按 box 链正常解析（快、准）
            long pos = 0;
            for (int guard = 0; guard < 64; guard++)
            {
                if (pos + 8 > tailLength) break;
                long size = ReadU32(tail, (int)pos);
                string type = ReadType(tail, (int)pos + 4);
                long headerLen = 8;

                if (size == 1)
                {
                    if (pos + 16 > tailLength) break;
                    size = ReadU64(tail, (int)pos + 8);
                    headerLen = 16;
                }
                else if (size == 0)
                {
                    break;   // 吃到尾，无法继续
                }

                if (size < headerLen) break;
                long boxEnd = pos + size;

                if (type == "moov")
                {
                    long absOffset = tailStartOffset + pos;
                    // 完整性：必须真的落在文件内，且长度对得上
                    if (absOffset >= 0 && absOffset + size <= totalSize)
                    {
                        info = new Mp4MoovInfo { Offset = absOffset, Size = size, IsAtTail = true };
                        return true;
                    }
                    return false;
                }

                if (boxEnd > tailLength) break;   // 这个 box 跨越了 tail 边界，解析不下去
                pos = boxEnd;
            }

            // 兜底：逐字节找 "moov" 四个字节（只在 box 链解析失败时用）。
            // 命中后必须能读出合理的 size 才算数，否则视为误判（视频数据里也可能出现这四个字节）。
            for (int i = 0; i + 8 <= tailLength; i++)
            {
                if (tail[i + 4] != (byte)'m' || tail[i + 5] != (byte)'o'
                    || tail[i + 6] != (byte)'o' || tail[i + 7] != (byte)'v')
                    continue;

                long size = ReadU32(tail, i);
                if (size < 8) continue;
                long absOffset = tailStartOffset + i;
                if (absOffset < 0 || absOffset + size > totalSize) continue;

                info = new Mp4MoovInfo { Offset = absOffset, Size = size, IsAtTail = true };
                return true;
            }
            return false;
        }

        private static long ReadU32(byte[] b, int i)
        {
            return ((long)b[i] << 24) | ((long)b[i + 1] << 16) | ((long)b[i + 2] << 8) | b[i + 3];
        }

        private static long ReadU64(byte[] b, int i)
        {
            long hi = ReadU32(b, i);
            long lo = ReadU32(b, i + 4);
            if (hi > 0x7FFFFFFFL) return long.MaxValue;   // 大得离谱，当作不可用
            return (hi << 32) | lo;
        }

        private static string ReadType(byte[] b, int i)
        {
            return new string(new[] { (char)b[i], (char)b[i + 1], (char)b[i + 2], (char)b[i + 3] });
        }
    }
}
