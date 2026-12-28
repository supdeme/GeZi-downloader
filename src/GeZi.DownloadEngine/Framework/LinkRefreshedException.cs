// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.DownloadEngine.Framework
{
    /// <summary>「这条分片的直链签名过期了，已经换上新链」—— 走零退避原地重试。</summary>
    internal sealed class LinkRefreshedException : Exception
    {
        /// <summary>触发换链的 HTTP 状态码（401 / 403 / 412），仅供日志与诊断。</summary>
        public int StatusCode { get; }

        public LinkRefreshedException(string message, int statusCode) : base(message)
        {
            StatusCode = statusCode;
        }
    }
}
