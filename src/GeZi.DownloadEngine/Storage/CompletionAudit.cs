// GeZi 鸽子下载器 — 多网盘下载器

using System;
using System.Collections.Generic;

namespace GeZi.DownloadEngine.Storage;

/// <summary>完成审计的结论。故意只有三档：证据不足时绝不判坏。</summary>
public enum CompletionAuditStatus
{
    /// <summary>信息不足，什么都不判（不是失败，也不是通过）。</summary>
    Unknown = 0,

    /// <summary>可证明「每一字节都交给过落盘层」。</summary>
    Complete = 1,

    /// <summary>可证明「有区域从来没被写过」。</summary>
    Incomplete = 2,
}

/// <summary>完成审计的输入（纯数据，不含任何落盘实现细节）。</summary>
public sealed class CompletionAuditInput
{
    /// <summary>计划写入的总字节数（= Package.TotalFileSize）。</summary>
    public long PlannedBytes { get; set; }

    /// <summary>磁盘上文件的实际长度；-1 表示未知（不参与判定）。</summary>
    public long ActualFileLength { get; set; } = -1;

    /// <summary>落盘层是否提供了覆盖账本。</summary>
    public bool CoverageAvailable { get; set; }

    /// <summary>账本条目溢出（记不全了）——此时任何结论都不可信。</summary>
    public bool CoverageOverflowed { get; set; }

    /// <summary>已写入区间（升序、互不重叠、互不相邻）。</summary>
    public IReadOnlyList<ByteRange> CoveredRanges { get; set; }

    /// <summary>「不用重写也算数」的可信区间（续传时已完成的区域）。</summary>
    public IReadOnlyList<ByteRange> TrustedRanges { get; set; }
}

/// <summary>完成审计的结论与依据。</summary>
public sealed class CompletionAuditResult
{
    public CompletionAuditStatus Status { get; private set; }

    /// <summary>给日志/界面看的一句话结论。</summary>
    public string Reason { get; private set; } = "";

    /// <summary>是否找到了「从来没被写过」的区域（仅 时为 true）。</summary>
    public bool HasHole { get; private set; }

    public long FirstHoleStart { get; private set; } = -1;

    public long FirstHoleEnd { get; private set; } = -1;

    public long FirstHoleLength => HasHole ? FirstHoleEnd - FirstHoleStart + 1 : 0;

    public bool IsComplete => Status == CompletionAuditStatus.Complete;

    public bool IsIncomplete => Status == CompletionAuditStatus.Incomplete;

    internal static CompletionAuditResult Of(CompletionAuditStatus status, string reason)
    {
        return new CompletionAuditResult { Status = status, Reason = reason ?? "" };
    }

    internal static CompletionAuditResult Hole(long start, long end, string reason)
    {
        return new CompletionAuditResult
        {
            Status = CompletionAuditStatus.Incomplete,
            HasHole = true,
            FirstHoleStart = start,
            FirstHoleEnd = end,
            Reason = reason ?? "",
        };
    }

    public override string ToString()
    {
        return Status + (HasHole ? " 首个空洞 [" + FirstHoleStart + ", " + FirstHoleEnd + "]" : "")
               + "：" + Reason;
    }
}

/// <summary>下载完成时的落盘覆盖审计 —— 「合并前重算分片哈希」在共写模式下没有对应阶段之后的替代判据。</summary>
public static class CompletionAudit
{
    public static CompletionAuditResult Evaluate(CompletionAuditInput input)
    {
        if (input == null)
        {
            return CompletionAuditResult.Of(CompletionAuditStatus.Unknown, "没有审计输入");
        }

        if (input.PlannedBytes < 0)
        {
            return CompletionAuditResult.Of(CompletionAuditStatus.Unknown,
                "计划长度非法：" + input.PlannedBytes);
        }

        if (input.PlannedBytes == 0)
        {
            return CompletionAuditResult.Of(CompletionAuditStatus.Complete, "空文件，无需写入");
        }

        // ① 长度只判「短」。比计划长是预分配的常态，不是问题。
        if (input.ActualFileLength >= 0 && input.ActualFileLength < input.PlannedBytes)
        {
            return CompletionAuditResult.Of(CompletionAuditStatus.Incomplete,
                string.Format("文件比计划短（实际 {0} 字节，计划 {1} 字节）",
                    input.ActualFileLength, input.PlannedBytes));
        }

        if (!input.CoverageAvailable)
        {
            return CompletionAuditResult.Of(CompletionAuditStatus.Unknown,
                "落盘层没有提供写入账本，无法核对覆盖范围");
        }

        if (input.CoverageOverflowed)
        {
            return CompletionAuditResult.Of(CompletionAuditStatus.Unknown,
                "写入账本条目溢出（区间过多），放弃精确判定");
        }

        // ② 并集 ∪ 可信区间，找第一个没被覆盖的偏移。
        long holeStart;
        long holeEnd;
        if (TryFindFirstHole(input.PlannedBytes, input.CoveredRanges, input.TrustedRanges,
                out holeStart, out holeEnd))
        {
            return CompletionAuditResult.Hole(holeStart, holeEnd,
                string.Format("有 {0} 字节从未被写入：[{1}, {2}]", holeEnd - holeStart + 1, holeStart, holeEnd));
        }

        return CompletionAuditResult.Of(CompletionAuditStatus.Complete,
            string.Format("已写入区间完整覆盖 [0, {0})", input.PlannedBytes));
    }

    /// <summary>在 [0, planned) 里找第一个既不在 也不在 里的偏移。</summary>
    public static bool TryFindFirstHole(long planned, IReadOnlyList<ByteRange> covered,
        IReadOnlyList<ByteRange> trusted, out long holeStart, out long holeEnd)
    {
        holeStart = -1;
        holeEnd = -1;

        if (planned <= 0)
        {
            return false;
        }

        var merged = new List<ByteRange>(
            (covered?.Count ?? 0) + (trusted?.Count ?? 0));
        AppendClamped(merged, covered, planned);
        AppendClamped(merged, trusted, planned);
        merged.Sort(CompareByStart);

        long cursor = 0;
        foreach (ByteRange range in merged)
        {
            if (range.End < cursor)
            {
                continue;
            }

            if (range.Start > cursor)
            {
                holeStart = cursor;
                holeEnd = range.Start - 1;
                return true;
            }

            cursor = range.End + 1;
            if (cursor >= planned)
            {
                return false;
            }
        }

        if (cursor < planned)
        {
            holeStart = cursor;
            holeEnd = planned - 1;
            return true;
        }

        return false;
    }

    private static void AppendClamped(List<ByteRange> into, IReadOnlyList<ByteRange> ranges, long planned)
    {
        if (ranges == null)
        {
            return;
        }

        foreach (ByteRange range in ranges)
        {
            long start = range.Start < 0 ? 0 : range.Start;
            long end = range.End > planned - 1 ? planned - 1 : range.End;
            if (end >= start)
            {
                into.Add(new ByteRange(start, end));
            }
        }
    }

    private static int CompareByStart(ByteRange a, ByteRange b)
    {
        int cmp = a.Start.CompareTo(b.Start);
        return cmp != 0 ? cmp : a.End.CompareTo(b.End);
    }
}
