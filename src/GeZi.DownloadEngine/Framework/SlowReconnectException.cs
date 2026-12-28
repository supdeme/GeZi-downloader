using System;

namespace GeZi.DownloadEngine.Framework;

/// <summary>「连接太慢，主动换一条」专用的异常（2026-11-05 新增）。</summary>
internal sealed class SlowReconnectException : Exception
{
    /// <summary>触发本次重连时的实测速度（字节/秒），仅供日志与诊断。</summary>
    public double MeasuredBps { get; }

    public SlowReconnectException(string message, double measuredBps) : base(message)
    {
        MeasuredBps = measuredBps;
    }
}
