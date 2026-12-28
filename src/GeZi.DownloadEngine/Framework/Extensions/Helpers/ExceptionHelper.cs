using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace GeZi.DownloadEngine.Framework.Extensions.Helpers;

internal static class ExceptionHelper
{
    internal static bool IsMomentumError(this Exception error)
    {
        if (error.HasSource("System.Net.Http",
            "System.Net.Sockets",
            "System.Net.Security"))
            return true;

        if (error.HasTypeOf(typeof(WebException), typeof(SocketException)))
            return true;

        // 🚨🚨 2026-11-21：**h2 通道此前根本进不了这张白名单。**
        // ⇒ 整个融合引擎失败 ⇒ 全部 1024 个分片作废、连接池清空、重新取链重来。
        if (error.HasSourcePrefix("System.Net."))
            return true;

        if (error.HasTypeOf(typeof(System.Net.Http.HttpRequestException)))
            return true;

        // 🚨🚨 2026-11-14 修：把**传输层 IOException** 也算作「可重试的网络错误」。
        // ⇒ 整个任务被判「失败」，而且续传点丢失（用户实测 issue #18）。
        if (error is IOException && IsTransportIo(error))
            return true;

        return false;
    }

    /// <summary>判断一个 是不是「网络传输层断开」而不是「磁盘坏了」。</summary>
    internal static bool IsTransportIo(this Exception error) =>
        GeZi.Core.Support.RetryPolicy.IsTransportIo(error);

    internal static bool HasTypeOf(this Exception exp, params Type[] types)
    {
        Exception innerException = exp;
        while (innerException != null)
        {
            foreach (Type type in types)
            {
                if (innerException.GetType() == type)
                    return true;
            }

            innerException = innerException.InnerException;
        }

        return false;
    }

    /// <summary>与 相同，但按**前缀**匹配异常链上每一层的 Source。</summary>
    internal static bool HasSourcePrefix(this Exception exp, string prefix)
    {
        Exception innerException = exp;
        while (innerException != null)
        {
            string src = innerException.Source;
            if (!string.IsNullOrEmpty(src) &&
                src.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;

            innerException = innerException.InnerException;
        }

        return false;
    }

    internal static bool HasSource(this Exception exp, params string[] sources)
    {
        Exception innerException = exp;
        while (innerException != null)
        {
            foreach (string source in sources)
            {
                if (string.Equals(innerException.Source, source, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            innerException = innerException.InnerException;
        }

        return false;
    }
}
