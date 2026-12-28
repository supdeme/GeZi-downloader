// GeZi 鸽子下载器 — 多网盘下载器

using System;
using System.Collections.Generic;

namespace GeZi.DownloadEngine.Storage;

/// <summary>文件内的半开区间写成含端点的 [, ]。</summary>
public readonly struct ByteRange
{
    public readonly long Start;

    /// <summary>结束偏移（含）。</summary>
    public readonly long End;

    public ByteRange(long start, long end)
    {
        Start = start;
        End = end;
    }

    public long Length => End >= Start ? End - Start + 1 : 0;

    public bool IsEmpty => End < Start;

    public override string ToString()
    {
        return "[" + Start + ", " + End + "]";
    }
}

/// <summary>「落盘层实际收到过写入」的区间并集账本。</summary>
public sealed class ChunkWriteLedger
{
    /// <summary>最多保留多少个不连续区间。</summary>
    public const int DefaultMaxSegments = 16384;

    private readonly object _gate = new object();
    private readonly List<ByteRange> _ranges = new List<ByteRange>(64);
    private readonly int _maxSegments;

    private long _coveredBytes;
    private long _recordedBytes;
    private bool _overflowed;

    public ChunkWriteLedger(int maxSegments = DefaultMaxSegments)
    {
        _maxSegments = maxSegments > 0 ? maxSegments : DefaultMaxSegments;
    }

    /// <summary>区间数超过上限，账本已不再精确（审计必须据此返回「未知」）。</summary>
    public bool Overflowed
    {
        get { lock (_gate) return _overflowed; }
    }

    /// <summary>去重后的覆盖字节数（同一段写十次只算一次）。</summary>
    public long CoveredBytes
    {
        get { lock (_gate) return _coveredBytes; }
    }

    /// <summary>累计被请求写入的字节数（含重复写，仅用于诊断对照）。</summary>
    public long RecordedBytes
    {
        get { lock (_gate) return _recordedBytes; }
    }

    /// <summary>记一段写入。位置与长度按「文件内绝对偏移」理解（已扣除 RangeLow）。</summary>
    public void Record(long position, long length)
    {
        if (length <= 0 || position < 0)
        {
            return;
        }

        lock (_gate)
        {
            _recordedBytes += length;

            if (_overflowed)
            {
                // 已经记不全了，继续记只会给出「看似精确」的错数据，直接放弃。
                return;
            }

            long start = position;
            long end = position + length - 1;

            // 二分找到第一个 Start > start 的位置
            int lo = 0;
            int hi = _ranges.Count - 1;
            int idx = _ranges.Count;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (_ranges[mid].Start <= start) lo = mid + 1;
                else hi = mid - 1;
            }
            idx = lo;

            // 与前一个区间相邻/重叠 → 从它开始合并
            if (idx > 0 && _ranges[idx - 1].End + 1 >= start)
            {
                idx--;
                if (_ranges[idx].Start < start) start = _ranges[idx].Start;
                if (_ranges[idx].End > end) end = _ranges[idx].End;
                _coveredBytes -= _ranges[idx].Length;
                _ranges.RemoveAt(idx);
            }

            // 合并所有与 [start, end] 相邻/重叠的后继区间
            while (idx < _ranges.Count && _ranges[idx].Start <= end + 1)
            {
                if (_ranges[idx].End > end) end = _ranges[idx].End;
                _coveredBytes -= _ranges[idx].Length;
                _ranges.RemoveAt(idx);
            }

            if (_ranges.Count >= _maxSegments)
            {
                _overflowed = true;
                return;
            }

            _ranges.Insert(idx, new ByteRange(start, end));
            _coveredBytes += end - start + 1;
        }
    }

    /// <summary>[from, to] 是否**整段**都已经被「交给过落盘层」的区间覆盖。</summary>
    public bool Covers(long from, long to)
    {
        if (to < from)
            return true;
        if (from < 0)
            from = 0;

        lock (_gate)
        {
            if (_overflowed)
                return false;

            int lo = 0;
            int hi = _ranges.Count - 1;
            int idx = -1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (_ranges[mid].Start <= from)
                {
                    idx = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return idx >= 0 && _ranges[idx].End >= to;
        }
    }

    /// <summary>取一份当前并集的快照（按起点升序、互不重叠、互不相邻）。</summary>
    public IReadOnlyList<ByteRange> Snapshot()
    {
        lock (_gate)
        {
            return _ranges.ToArray();
        }
    }

    /// <summary>清空账本（换目标文件 / 重开存储时用）。</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _ranges.Clear();
            _coveredBytes = 0;
            _recordedBytes = 0;
            _overflowed = false;
        }
    }
}
