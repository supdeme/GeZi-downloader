// GeZi - 鸽子下载器

using System;
using System.Threading.Tasks;
using GeZi.DownloadEngine.Framework.Extensions.Logging;

namespace GeZi.DownloadEngine;

/// <summary>把 bezzad 的 桥接到一个 Action&lt;string&gt;。</summary>
public sealed class ActionLogger : ILogger
{
    private readonly Action<string> _sink;

    public ActionLogger(Action<string> sink)
    {
        _sink = sink;
    }

    private void Write(string level, string message)
    {
        Action<string> sink = _sink;
        if (sink == null)
        {
            return;
        }

        try
        {
            sink("[" + level + "] " + message);
        }
        catch
        {
            // 日志回调本身出错绝不能影响下载
        }
    }

    // 🚨 2026-11-06：级别标签全部改中文（用户要求「日志全中文」）。
    // ⚠️ 改标签必须同步 MainWindow.Log.cs 的 StartsWith("[调试]") 判据 ——
    public void LogDebug(string message) => Write("调试", message);

    public void LogInfo(string message) => Write("信息", message);

    public void LogWarning(string message) => Write("警告", message);

    public void LogError(string message) => Write("错误", message);

    public void LogError(Exception exception, string message) =>
        Write("错误", message + (exception == null ? "" : "，" + exception.Message));

    public void LogCritical(string message) => Write("严重", message);

    public void LogCritical(Exception exception, string message) =>
        Write("严重", message + (exception == null ? "" : "，" + exception.Message));

    public string Formatter(string logType, string message, Exception exception)
    {
        return "[" + logType + "] " + message + (exception == null ? "" : "，" + exception.Message);
    }

    public Task FlushAsync()
    {
        return Task.FromResult(0);
    }
}
