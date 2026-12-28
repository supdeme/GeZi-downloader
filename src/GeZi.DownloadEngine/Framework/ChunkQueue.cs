// GeZi 鸽子下载器 — 多网盘下载器

using System;
using System.Collections.Generic;

namespace GeZi.DownloadEngine.Framework
{
    /// <summary>两级分片队列：高优先级（播放窗口内）+ 普通（其余）。</summary>
    public sealed class ChunkQueue
    {
        private readonly List<Chunk> _normal = new List<Chunk>();
        private readonly List<Chunk> _priority = new List<Chunk>();
        private readonly object _gate = new object();

        /// <summary>队列里还剩多少分片（两级合计）。</summary>
        public int Count
        {
            get
            {
                lock (_gate)
                    return _normal.Count + _priority.Count;
            }
        }

        /// <summary>进普通队列（FIFO）。</summary>
        public void Enqueue(Chunk chunk)
        {
            if (chunk == null)
                return;
            lock (_gate)
                _normal.Add(chunk);
        }

        /// <summary>进高优先级队列。</summary>
        public void EnqueuePriority(Chunk chunk)
        {
            if (chunk == null)
                return;
            lock (_gate)
                _priority.Add(chunk);
        }

        /// <summary>取一个待下载分片：先取高优先级队列，空了再取普通队列。</summary>
        public bool TryTake(out Chunk chunk)
        {
            lock (_gate)
            {
                if (_priority.Count > 0)
                {
                    chunk = _priority[0];
                    _priority.RemoveAt(0);
                    return true;
                }
                if (_normal.Count > 0)
                {
                    chunk = _normal[0];
                    _normal.RemoveAt(0);
                    return true;
                }
            }
            chunk = null;
            return false;
        }

        /// <summary>把落在 [start, end] 区间内、**尚未开始下载**的分片从普通队列提升到高优先级队列。</summary>
        public int Reorder(long start, long end)
        {
            if (start < 0 || end < start)
                return 0;

            lock (_gate)
            {
                if (_normal.Count == 0)
                    return 0;

                int moved = 0;
                // 逆序删除，避免下标漂移
                for (int i = _normal.Count - 1; i >= 0; i--)
                {
                    Chunk c = _normal[i];
                    if (c == null)
                    {
                        _normal.RemoveAt(i);
                        continue;
                    }

                    // 与播放窗口无交集的分片跳过
                    if (c.End < start || c.Start > end)
                        continue;

                    // 已经开始下载的不搬（它已有连接）
                    if (c.Position > 0)
                        continue;

                    _normal.RemoveAt(i);
                    _priority.Add(c);
                    moved++;
                }

                if (moved > 1)
                {
                    // 优先队列内按起点排序，保证播放器读顺序 = 下载顺序
                    _priority.Sort((a, b) => a.Start.CompareTo(b.Start));
                }
                return moved;
            }
        }

        /// <summary>清空（取消/重新开始时用）。</summary>
        public int Clear()
        {
            lock (_gate)
            {
                int n = _normal.Count + _priority.Count;
                _normal.Clear();
                _priority.Clear();
                return n;
            }
        }
    }
}
