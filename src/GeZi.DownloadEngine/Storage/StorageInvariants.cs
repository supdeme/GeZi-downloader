// GeZi 鸽子下载器 — 多网盘下载器

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace GeZi.DownloadEngine.Storage;

/// <summary>落盘层的不变量（T39）。</summary>
public static class StorageInvariants
{
    /// <summary>校验一次写入是否落在文件内。</summary>
    public static List<string> ValidateWrite(long position, int length, long totalBytes)
    {
        var errors = new List<string>(2);

        if (position < 0)
        {
            errors.Add("写入偏移为负：" + position);
        }

        if (length <= 0)
        {
            errors.Add("写入长度为 " + length + "（应大于 0）");
        }

        if (totalBytes > 0 && position >= 0 && length > 0 && position + length > totalBytes)
        {
            errors.Add("写入越界：[" + position + ", " + (position + length - 1)
                       + "] 超出文件长度 " + totalBytes);
        }

        return errors;
    }

    /// <summary>校验进度账：已刷盘偏移与待写字节数都不能是负数，且已刷盘不得越过总长。</summary>
    public static List<string> ValidateProgress(long flushed, long pendingBytes, long totalBytes)
    {
        var errors = new List<string>(2);

        if (flushed < 0)
        {
            errors.Add("已刷盘偏移为负：" + flushed);
        }

        if (pendingBytes < 0)
        {
            errors.Add("待写字节数为负：" + pendingBytes);
        }

        if (totalBytes > 0 && flushed > totalBytes)
        {
            errors.Add("已刷盘偏移 " + flushed + " 越过文件总长 " + totalBytes);
        }

        return errors;
    }

    /// <summary>开发期断言：写入必须在文件内。</summary>
    [Conditional("DEBUG")]
    public static void EnsureWriteInRange(string where, long position, int length, long totalBytes)
    {
        List<string> errors = ValidateWrite(position, length, totalBytes);
        if (errors.Count == 0)
        {
            return;
        }

        string message = "[落盘不变量] " + where + "：" + string.Join("；", errors);
        Debug.WriteLine(message);
        throw new InvalidOperationException(message);
    }

    /// <summary>开发期断言：进度账必须自洽。</summary>
    [Conditional("DEBUG")]
    public static void EnsureProgress(string where, long flushed, long pendingBytes, long totalBytes)
    {
        List<string> errors = ValidateProgress(flushed, pendingBytes, totalBytes);
        if (errors.Count == 0)
        {
            return;
        }

        string message = "[落盘不变量] " + where + "：" + string.Join("；", errors);
        Debug.WriteLine(message);
        throw new InvalidOperationException(message);
    }
}
