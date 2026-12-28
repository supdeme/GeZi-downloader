// GeZi - 鸽子下载器

using System;

namespace GeZi.DownloadEngine.Framework;

/// <summary>「这一片已经很久一个字节都没下动了」—— 2026-11-14 为「失败永不判死」加的熔断信号。</summary>
internal sealed class ChunkStalledException : Exception
{
    public ChunkStalledException(string message) : base(message)
    {
    }

    public ChunkStalledException(string message, Exception inner) : base(message, inner)
    {
    }
}
