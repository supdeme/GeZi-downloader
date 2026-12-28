// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.IO;

namespace GeZi.DownloadEngine.Framework
{
    /// <summary>写盘流「故障类别」（T05，2026-12-04）。</summary>
    public enum StreamFaultKind
    {
        /// <summary>还没有故障。</summary>
        None = 0,

        /// <summary>写盘（Watcher 落盘）抛出的 I/O 错误：磁盘满、掉盘、文件被删。</summary>
        Write = 1,

        /// <summary>收尾刷盘等待超时：队列在 30 秒内没有排空。</summary>
        FlushTimeout = 2,

        /// <summary>其它未归类的故障。</summary>
        Unknown = 3,
    }

    /// <summary>收尾刷盘超时（T07，2026-12-04）。</summary>
    public class FlushTimeoutException : IOException
    {
        public FlushTimeoutException(string message) : base(message)
        {
        }

        public FlushTimeoutException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
