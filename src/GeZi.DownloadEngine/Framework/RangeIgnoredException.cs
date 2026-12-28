using System;

namespace GeZi.DownloadEngine.Framework;

/// <summary>「分片请求了区间，服务端却回了 200 整文件」专用的异常（2026-11-07 新增）。</summary>
internal sealed class RangeIgnoredException : Exception
{
    /// <summary>本窗口内已累计的次数（含本次），仅供日志与诊断。</summary>
    public int Occurrence { get; }

    public RangeIgnoredException(string message, int occurrence) : base(message)
    {
        Occurrence = occurrence;
    }
}
