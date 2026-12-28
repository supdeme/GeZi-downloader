// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Threading;

namespace GeZi.DownloadEngine
{
    /// <summary>按直链分别累计已读字节数。</summary>
    public sealed class LinkByteCounter
    {
        /// <summary>可统计的直链上限（含主链）。</summary>
        public const int MaxLinks = 8;

        private readonly long[] _bytes = new long[MaxLinks];

        /// <summary>某条链又读到了 字节。越界索引按主链记。</summary>
        public void Add(int index, int count)
        {
            if (count <= 0) return;
            if (index < 0 || index >= MaxLinks) index = 0;
            Interlocked.Add(ref _bytes[index], count);
        }

        /// <summary>把各链累计字节拷进 （长度须为 ）。</summary>
        public void Sample(long[] dest)
        {
            if (dest == null) return;
            int n = dest.Length < MaxLinks ? dest.Length : MaxLinks;
            for (int i = 0; i < n; i++)
                dest[i] = Interlocked.Read(ref _bytes[i]);
        }
    }
}
