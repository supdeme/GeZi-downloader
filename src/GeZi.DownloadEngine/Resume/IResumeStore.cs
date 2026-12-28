// GeZi - 鸽子下载器

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GeZi.DownloadEngine.Resume;

/// <summary>续传分片表里的一行：区间 [Start, End] 与已写入的字节数 Position。</summary>
public sealed class ResumeChunk
{
    public long Start { get; set; }

    public long End { get; set; }

    public long Position { get; set; }

    /// <summary>本片长度（含首尾）。</summary>
    public long Length => End >= Start ? End - Start + 1 : 0;

    public bool IsComplete => Length > 0 && Position >= Length;

    public override string ToString()
    {
        return Start + "-" + End + "@" + Position;
    }
}

/// <summary>续传状态与本次任务是不是同一个源文件。</summary>
public enum ResumeSourceMatch
{
    /// <summary>能证明是同一个文件（validator 一致，或本次缺 validator 但本地指纹一致）。</summary>
    Same = 0,

    /// <summary>能证明不是同一个文件（validator 明确不一致）——必须作废。</summary>
    Different = 1,

    /// <summary>本次拿不到 validator，本地指纹也证明不了 —— 按原严格规则作废。</summary>
    Unknown = 2,
}

/// <summary>一次下载的续传状态。</summary>
public sealed class ResumeState
{
    /// <summary>格式版本。解析到不认识的版本一律当没有续传，避免读错旧格式。</summary>
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>文件总长度。与本次探测结果不一致时整份续传作废。</summary>
    public long TotalBytes { get; set; }

    /// <summary>探测阶段捕获的资源标识（强 ETag 或 Last-Modified）。</summary>
    public string Validator { get; set; } = "";

    /// <summary>2026-11-04 新增：这条续传状态**属于哪个源文件**的指纹。</summary>
    public string SourceKey { get; set; } = "";

    public ResumeChunk[] Chunks { get; set; } = new ResumeChunk[0];

    public DateTime SavedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>2026-12-04 新增：保存这一刻的现场摘要（分片数、已下载/总长、刷盘字节…）。</summary>
    public string Diagnostics { get; set; } = "";

    /// <summary>保存前**吃掉分片表里的空洞**（2026-11-01，续传可靠性方案 B）。</summary>
    /// <param name="maxGapBytes">可接受的最大补洞尺寸；0 表示用默认 16MB。</param>
    /// <returns>补掉的空洞数量；0 表示本来就连续或没有可补的。</returns>
    public int NormalizeGaps(long maxGapBytes = 0)
    {
        if (maxGapBytes <= 0) maxGapBytes = DefaultMaxGapBytes;
        if (Chunks == null || Chunks.Length < 2) return 0;

        var sorted = Chunks.Where(c => c != null).OrderBy(c => c.Start).ToArray();
        if (sorted.Length < 2) return 0;

        var merged = new List<ResumeChunk>(sorted.Length);
        int filled = 0;
        ResumeChunk prev = null;
        foreach (var c in sorted)
        {
            if (prev == null) { prev = CloneChunk(c); merged.Add(prev); continue; }

            long expect = prev.End + 1;
            if (c.Start <= expect)
            {
                // 重叠或相邻：直接并进前一片（保留较大的 Position 相对值）
                if (c.End > prev.End)
                {
                    // 扩展 prev 到 c.End，Position 取「到 expect 为止的已完成量 + c 的已完成量」
                    long prevDone = prev.Position;
                    long cDone = c.Position;
                    prev.End = c.End;
                    long newPos = prevDone + cDone;
                    long newLen = prev.Length;
                    prev.Position = newPos > newLen ? newLen : newPos;
                }
                continue;
            }

            long gap = c.Start - expect;
            if (gap <= maxGapBytes)
            {
                // 🚨 2026-11-01 自检抓到过一个 bug：原来这里写的是 prev.End = c.End，
                long prevLenBefore = prev.Length;
                prev.End = c.Start - 1;
                prev.Position = prevLenBefore;   // 只保留 gap 之前已完成的部分
                filled++;

                // c 本身接着放进去（它没有被吞并）
                prev = CloneChunk(c);
                merged.Add(prev);
                continue;
            }
            else
            {
                // gap 太大：不补，原样保留（后面 IsUsable 会判废，这是正确的）
                prev = CloneChunk(c);
                merged.Add(prev);
            }
        }

        if (filled > 0)
            Chunks = merged.ToArray();
        return filled;
    }

    /// <summary>补洞的默认上限：16MB。</summary>
    public const long DefaultMaxGapBytes = 16L * 1024 * 1024;

    /// <summary>分片表是否**完整覆盖**整个文件（允许中间有洞，只要洞的两侧都有片）。</summary>
    public bool CoversAll()
    {
        if (Version != CurrentVersion || TotalBytes <= 0) return false;
        if (Chunks == null || Chunks.Length == 0) return false;

        long maxEnd = -1;
        foreach (var c in Chunks)
        {
            if (c == null || c.Length <= 0) return false;
            if (c.Start < 0) return false;
            if (c.Position < 0 || c.Position > c.Length) return false;
            if (c.End > maxEnd) maxEnd = c.End;
        }

        // 首片必须从 0 开始（否则文件开头没人下），末片必须覆盖到 TotalBytes-1
        long minStart = long.MaxValue;
        foreach (var c in Chunks)
            if (c.Start < minStart) minStart = c.Start;

        return minStart == 0 && maxEnd == TotalBytes - 1;
    }

    /// <summary>把分片表**补齐成无洞的连续表**（方案 C）。</summary>
    /// <returns>插入的补洞分片数量。</returns>
    public int FillGapsWithPendingChunks()
    {
        if (Chunks == null || Chunks.Length == 0) return 0;

        var sorted = Chunks.Where(c => c != null).OrderBy(c => c.Start).ToArray();
        var result = new List<ResumeChunk>(sorted.Length + 8);
        int inserted = 0;
        long expect = 0;

        foreach (var c in sorted)
        {
            if (c.Start > expect)
            {
                // 洞：插一个待下分片（Position=0 = 一个字节都没下）
                result.Add(new ResumeChunk { Start = expect, End = c.Start - 1, Position = 0 });
                inserted++;
            }
            result.Add(CloneChunk(c));
            long next = c.End + 1;
            if (next > expect) expect = next;
        }

        if (inserted > 0)
            Chunks = result.ToArray();
        return inserted;
    }

    private static ResumeChunk CloneChunk(ResumeChunk c)
    {
        return new ResumeChunk { Start = c.Start, End = c.End, Position = c.Position };
    }

    /// <summary>已写入字节总数。</summary>
    public long ReceivedBytes
    {
        get
        {
            long sum = 0;
            if (Chunks != null)
            {
                foreach (ResumeChunk c in Chunks)
                {
                    if (c != null && c.Position > 0)
                    {
                        sum += c.Position;
                    }
                }
            }

            return sum;
        }
    }

    /// <summary>本次探测到的资源标识与服务端记录相比，是不是同一个源文件。</summary>
    public ResumeSourceMatch MatchSource(string currentValidator, string currentSourceKey)
    {
        bool hasNow = !string.IsNullOrEmpty(currentValidator);
        bool hasOld = !string.IsNullOrEmpty(Validator);

        if (hasNow && hasOld)
        {
            return string.Equals(Validator, currentValidator, StringComparison.Ordinal)
                ? ResumeSourceMatch.Same
                : ResumeSourceMatch.Different;
        }

        if (!hasNow && hasOld)
        {
            // 本次探测没拿到资源标识：退回本地指纹。两边都有且一致才算证明。
            bool sourceKeyProvesSame = !string.IsNullOrEmpty(SourceKey)
                && !string.IsNullOrEmpty(currentSourceKey)
                && string.Equals(SourceKey, currentSourceKey, StringComparison.Ordinal);
            return sourceKeyProvesSame ? ResumeSourceMatch.Same : ResumeSourceMatch.Unknown;
        }

        return ResumeSourceMatch.Same;
    }

    /// <summary>校验分片表是否可用：必须非空、按 Start 升序、首尾相连无空洞无重叠、 且总长度等于 。</summary>
    public bool IsUsable()
    {
        if (Version != CurrentVersion || TotalBytes <= 0)
        {
            return false;
        }

        if (Chunks == null || Chunks.Length == 0)
        {
            return false;
        }

        long expected = 0;
        foreach (ResumeChunk c in Chunks)
        {
            if (c == null || c.Length <= 0)
            {
                return false;
            }

            if (c.Start != expected)
            {
                return false;
            }

            // Position 越界说明记录被写坏（例如进程在写状态文件时被杀），整份作废
            if (c.Position < 0 || c.Position > c.Length)
            {
                return false;
            }

            expected = c.End + 1;
        }

        return expected == TotalBytes;
    }
}

/// <summary>续传状态存取。</summary>
public interface IResumeStore
{
    string Name { get; }

    /// <summary>读取续传状态。没有或不可用时返回 null，绝不抛异常打断下载。</summary>
    Task<ResumeState> LoadAsync(string key, CancellationToken cancel);

    /// <summary>写入续传状态。</summary>
    Task SaveAsync(string key, ResumeState state, CancellationToken cancel);

    /// <summary>删除续传状态（下载成功或用户取消时调用）。</summary>
    Task ClearAsync(string key, CancellationToken cancel);

    /// <summary>把续传状态**改名归档**（不删除）。</summary>
    Task ArchiveAsync(string key, string reason, CancellationToken cancel);
}
