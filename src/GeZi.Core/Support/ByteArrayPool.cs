// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using System.Collections.Generic;

namespace GeZi.Core.Support
{
    /// <summary>按长度分桶的字节数组池（2026-11-21 新增）。</summary>
    public static class ByteArrayPool
    {
        /// <summary>每种长度最多缓存多少块，超出直接丢弃（避免池本身变成内存泄漏）。</summary>
        private const int MaxPerSize = 128;

        /// <summary>单块超过这个大小就不进池 —— 大数组留在池里占内存，收益不抵风险。</summary>
        private const int MaxPooledSize = 1024 * 1024;

        private static readonly object Sync = new object();
        private static readonly Dictionary<int, Stack<byte[]>> Pools = new Dictionary<int, Stack<byte[]>>();

        /// <summary>借一块至少 字节的数组。</summary>
        public static byte[] Rent(int size)
        {
            if (size <= 0) return new byte[0];
            if (size > MaxPooledSize) return new byte[size];

            lock (Sync)
            {
                Stack<byte[]> stack;
                if (Pools.TryGetValue(size, out stack) && stack.Count > 0)
                {
                    return stack.Pop();
                }
            }
            return new byte[size];
        }

        /// <summary>归还一块从 借出的数组。</summary>
        public static void Return(byte[] buffer)
        {
            if (buffer == null) return;
            if (buffer.Length == 0 || buffer.Length > MaxPooledSize) return;

            lock (Sync)
            {
                Stack<byte[]> stack;
                if (!Pools.TryGetValue(buffer.Length, out stack))
                {
                    stack = new Stack<byte[]>();
                    Pools[buffer.Length] = stack;
                }
                if (stack.Count < MaxPerSize)
                {
                    stack.Push(buffer);
                }
            }
        }

        /// <summary>清空池（自检用）。</summary>
        public static void Clear()
        {
            lock (Sync)
            {
                Pools.Clear();
            }
        }

        /// <summary>当前池里一共缓存了多少块（自检用）。</summary>
        public static int Count
        {
            get
            {
                lock (Sync)
                {
                    int total = 0;
                    foreach (var kv in Pools) total += kv.Value.Count;
                    return total;
                }
            }
        }
    }
}
