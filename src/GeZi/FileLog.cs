// GeZi —— 多网盘下载器 (WPF/net48)

using GeZi.Core.Support;

namespace GeZi
{
    /// <summary>落盘的**唯一入口**（文件名 FileLog：避开各处已有的 LogSink 属性）。</summary>
    internal static class FileLog
    {
        /// <summary>写一行到 GeZi.log（自动加级别前缀并脱敏）。</summary>
        public static void Write(LogLevel level, string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try
            {
                LogStore.Append(LogRedactor.Redact(LogClassify.PrefixOf(level) + msg));
            }
            catch
            {
                // 写日志失败绝不能影响调用方（这条路径上有下载线程与持久化 catch）。
            }
        }
    }
}
