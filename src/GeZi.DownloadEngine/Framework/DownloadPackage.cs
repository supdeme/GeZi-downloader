using GeZi.DownloadEngine.Framework.Extensions.Logging;
using GeZi.DownloadEngine.Storage;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GeZi.DownloadEngine.Framework;

public class DownloadPackage : IDisposable
{
    public bool IsSaving { get; set; }
    public bool IsSaveComplete { get; set; }
    public double SaveProgress { get; set; }
    public DownloadStatus Status { get; set; } = DownloadStatus.None;
    public string[] Urls { get; set; }
    public long TotalFileSize { get; set; }
    public string FileName { get; set; }
    public Chunk[] Chunks { get; set; }
    /// <summary>抢占切出来的「尾巴分片」已下载的字节数。</summary>
    public long ExtraReceivedBytes { get; set; }

    public long ReceivedBytesSize => (Chunks?.Sum(chunk => chunk.Position) ?? 0) + ExtraReceivedBytes;

    /// <summary>「真实已落盘字节数」—— 用于进度显示、播放判据与完成判据。</summary>
    public long EffectiveReceivedBytes
    {
        get
        {
            // 🚨 2026-11-22：顺序写原来返回 Storage.Length（已连续刷盘偏移），
            // 谁都不冒充谁（红线 13）。
            return ReceivedBytesSize;
        }
    }

    /// <summary>已连续写入磁盘的字节数（顺序写 = 可信任的前缀；共写 = 文件长度，预分配后恒为总长）。</summary>
    public long FlushedBytes
    {
        get
        {
            try
            {
                return Storage != null ? Storage.Length : ReceivedBytesSize;
            }
            catch
            {
                return ReceivedBytesSize;
            }
        }
    }

    /// <summary>当前阶段说明（收尾/校验）。</summary>
    public string Phase { get; set; }
    public bool IsSupportDownloadInRange { get; set; } = true;
    public bool InMemoryStream => string.IsNullOrWhiteSpace(FileName);
    /// <summary>落盘策略实例。具体实现由 按 选择。</summary>
    public IChunkStorage Storage { get; set; }

    public void Clear()
    {
        if (Chunks != null)
        {
            foreach (Chunk chunk in Chunks)
                chunk.Clear();
        }
        Chunks = null;
    }

    /// <summary>收尾刷盘 —— **必须 force**：即使处于暂停也要把已收下的数据真正落盘， 否则「暂停 → 取消下载」会丢掉最后一个窗口的数据。</summary>
    public async Task FlushAsync()
    {
        if (Storage?.CanWrite == true)
            await Storage.FlushAsync(force: true).ConfigureAwait(false);
    }

    [Obsolete("This method has been deprecated. Please use FlushAsync instead.")]
    public void Flush()
    {
        IChunkStorage storage = Storage;
        if (storage?.CanWrite == true)
        {
            // 🚨 2026-12-04（T12 死锁）：原来直接 <c>FlushAsync(force: true).Wait()</c>。
            // → 死锁。IChunkStorage 是公开接口，不能假设所有实现都 ConfigureAwait(false)。
            Task.Run(() => storage.FlushAsync(force: true)).GetAwaiter().GetResult();
        }
    }

    public void Validate()
    {
        foreach (var chunk in Chunks)
        {
            if (chunk.IsValidPosition() == false)
            {
                var realLength = Storage?.Length ?? 0;
                if (realLength <= chunk.Position)
                {
                    chunk.Clear();
                }
            }

            if (!IsSupportDownloadInRange)
                chunk.Clear();
        }
    }

    /// <summary>按落盘策略创建存储。</summary>
    /// <param name="reserveFileSize">仅共写模式使用：是否预分配成满尺寸。</param>
    /// <param name="maxMemoryBufferBytes">仅共写模式使用：内存缓冲上限。</param>
    /// <param name="logger">日志。</param>
    /// <param name="mode">落盘策略；默认顺序。</param>
    /// <param name="sequentialWindowBytes">顺序模式的重排窗口；0 = 默认 32 MB。</param>
    /// <param name="preserveExisting">续传命中时为 true：保留目标文件已有内容。</param>
    /// <param name="preserveFromOffset">续传时「已可信的连续前缀」长度（第一个未完成分片的起点）。</param>
    public void BuildStorage(bool reserveFileSize, long maxMemoryBufferBytes = 0, ILogger logger = null,
        StorageMode mode = StorageMode.Shared, long sequentialWindowBytes = 0,
        bool preserveExisting = false, long preserveFromOffset = -1,
        int batchMaxCount = 0, long batchMaxBytes = 0, bool fragmentMerge = false)
    {
        bool memory = string.IsNullOrWhiteSpace(FileName);

        if (mode == StorageMode.Shared)
        {
            Storage = memory
                ? new SharedFileStorage(maxMemoryBufferBytes, logger)
                : new SharedFileStorage(FileName, reserveFileSize ? TotalFileSize : 0, maxMemoryBufferBytes, logger,
                    batchMaxCount, batchMaxBytes);
        }
        else if (fragmentMerge && !memory && TotalFileSize > 0)
        {
            // 顺序模式（新实现，2026-11-22）：分片独立落盘 + 流式按序合并。
            Storage = new FragmentMergeStorage(FileName, TotalFileSize, preserveExisting, preserveFromOffset);
        }
        else
        {
            // 顺序模式（旧实现，保留作回退）：内存重排窗口 + 严格按序追加。
            // preserveExisting 只在「续传命中」时为 true —— 那时必须保留已有内容。
            Storage = new SequentialFileStorage(
                FileName, TotalFileSize, sequentialWindowBytes, preserveExisting, preserveFromOffset);
        }
    }

    public void Dispose()
    {
        Clear();
        Storage?.Dispose();
    }
}