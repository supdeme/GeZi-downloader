// GeZi 鸽子下载器

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GeZi.Core.Support;

namespace GeZi.DownloadEngine.Transport
{
    /// <summary>基于 OpenSSL 3.5.7 原生库的取流实现（UC 专用）。</summary>
    public sealed class OpenSslChunkTransport : IChunkTransport
    {
        /// <summary>共享单例（无状态）。</summary>
        public static readonly OpenSslChunkTransport Instance = new OpenSslChunkTransport();

        /// <inheritdoc />
        public string Name
        {
            get { return "openssl"; }
        }

        /// <summary>当前环境能否使用（原生库是否可加载）。</summary>
        public bool IsAvailable
        {
            get { return OpenSslTls.IsAvailable; }
        }

        /// <inheritdoc />
        public Task<ChunkResponse> OpenAsync(ChunkRequest request, CancellationToken cancel)
        {
            if (request == null) throw new ArgumentNullException("request");
            cancel.ThrowIfCancellationRequested();

            // OpenSslTls 是同步阻塞 API（SSL_read 阻塞）。必须放专用线程池，不能扔进 .NET 全局池：
            // 全局池每秒只补 1~2 个线程，开几百条连接时池被占满，UI 的 await 回调跟着排队变卡。
            return GeZi.Core.Support.BlockingIoPool.RunAsync(() =>
            {
                cancel.ThrowIfCancellationRequested();

                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (request.Start > 0 || request.End >= request.Start)
                {
                    headers["Range"] = request.End >= request.Start
                        ? string.Format("bytes={0}-{1}", request.Start, request.End)
                        : string.Format("bytes={0}-", request.Start);
                }
                if (!string.IsNullOrEmpty(request.Referer)) headers["Referer"] = request.Referer;
                if (!string.IsNullOrEmpty(request.UserAgent)) headers["User-Agent"] = request.UserAgent;
                if (!string.IsNullOrEmpty(request.Origin)) headers["Origin"] = request.Origin;
                if (!string.IsNullOrEmpty(request.Cookie)) headers["Cookie"] = request.Cookie;
                if (!string.IsNullOrEmpty(request.IfRange)) headers["If-Range"] = request.IfRange;

                if (request.ExtraHeaders != null)
                {
                    foreach (var kv in request.ExtraHeaders)
                    {
                        if (string.IsNullOrEmpty(kv.Key)) continue;
                        if (string.Equals(kv.Key, "Range", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Equals(kv.Key, "Host", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Equals(kv.Key, "Content-Length", StringComparison.OrdinalIgnoreCase)) continue;
                        headers[kv.Key] = kv.Value;
                    }
                }

                OpenSslTls.OpenChunkStream stream = OpenSslTls.OpenChunk(
                    request.Host, request.PathAndQuery, headers,
                    request.TimeoutMs, request.TimeoutMs, request.ExpectedBytes);

                var result = new ChunkResponse();
                result.Stream = stream;
                result.StatusCode = stream.StatusCode;
                result.ContentRangeStart = stream.ContentRangeStart;
                result.ContentRangeTotal = stream.ContentRangeTotal;
                result.ETag = stream.ETag;
                result.LastModified = stream.LastModified;
                return result;
            }, cancel);
        }
    }
}
