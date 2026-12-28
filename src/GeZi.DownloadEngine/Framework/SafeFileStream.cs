// GeZi 鸽子下载器 — 多网盘下载器

using System;
using System.IO;

namespace GeZi.DownloadEngine.Framework;

/// <summary>目标文件句柄的安全层：**漏一次 Dispose 不能变成进程秒退**。</summary>
internal static class SafeFileStream
{
    /// <summary>开一个目标文件句柄，并卸掉 FileStream 的终结器（理由见类型注释）。</summary>
    public static FileStream Open(string path, FileMode mode, FileAccess access, FileShare share,
        int bufferSize, FileOptions options)
    {
        var stream = new FileStream(path, mode, access, share, bufferSize, options);
        GC.SuppressFinalize(stream);
        return stream;
    }

    /// <summary>尽力刷盘再释放，任何异常都不外传。</summary>
    public static void DisposeQuietly(Stream stream)
    {
        if (stream == null) return;

        try { stream.Flush(); } catch { /* DisposeQuietly 的契约就是「任何异常都不外传」：Flush 失败最多丢最后一段，由长度 / 哈希校验兜底。 */ }
        try { stream.Dispose(); } catch { /* 同上：释放失败没有补救动作，且不能因为收尾异常把调用方的成功结果翻成失败。 */ }
    }
}
