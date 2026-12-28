using System;

namespace GeZi.Core.Support
{
    /// <summary>分片切分时的「Position 记账对账」纯函数（无 I/O、无状态、可自检）。</summary>
    public static class ChunkSplitAccounting
    {
        /// <summary>切分一个分片时，把「原片已写但越过新 End」的字节转记到尾片。</summary>
        /// <param name="start">原片的 Start（区间起点，闭）。</param>
        /// <param name="position">锁内重新读到的原片已写字节数（Position）。</param>
        /// <param name="newEnd">切分后原片的新 End（闭）。</param>
        /// <param name="newPosition">原片应夹回的真实 Position（不会超过新 Length）。</param>
        /// <param name="carriedBytes">应转记到尾片的「超额已写」字节数（这些字节实际写在了尾片区间）。</param>
        public static void Reconcile(long start, long position, long newEnd,
            out long newPosition, out long carriedBytes)
        {
            long newLength = newEnd - start + 1;
            if (newLength < 0)
                newLength = 0;

            if (position > newLength)
            {
                newPosition = newLength;
                carriedBytes = position - newLength;
            }
            else
            {
                newPosition = position < 0 ? 0 : position;
                carriedBytes = 0;
            }
        }
    }
}
