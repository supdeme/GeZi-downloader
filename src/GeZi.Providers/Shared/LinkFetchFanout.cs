// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GeZi.Core.Api;

namespace GeZi.Providers.Shared
{
    /// <summary>「一批文件逐个取直链」的有限并发执行器。</summary>
    internal static class LinkFetchFanout
    {
        /// <summary>默认并发路数（理由见类型注释，勿随意调大）。</summary>
        public const int DefaultConcurrency = 4;

        /// <summary>上限：无论调用方传多少，都不超过它。</summary>
        public const int MaxConcurrency = 8;

        /// <summary>逐个取，最多 路并行。 返回**按输入顺序**排列的成功结果（失败项跳过），一个失败不影响其余。</summary>
        public static async Task<List<T>> RunAsync<T>(
            IList<PanFileEntry> files,
            Func<PanFileEntry, Task<T>> fetch,
            Action<PanFileEntry, Exception> onError,
            CancellationToken cancel,
            int concurrency = DefaultConcurrency) where T : class
        {
            var items = new List<T>();
            if (files == null || files.Count == 0 || fetch == null)
                return items;

            int limit = concurrency < 1 ? 1 : (concurrency > MaxConcurrency ? MaxConcurrency : concurrency);

            var slots = new T[files.Count];
            var gate = new SemaphoreSlim(limit, limit);
            try
            {
                var tasks = new Task[files.Count];
                for (int i = 0; i < files.Count; i++)
                {
                    int index = i;
                    PanFileEntry file = files[i];
                    tasks[i] = FetchOneAsync(slots, index, file, fetch, onError, gate, cancel);
                }

                // 取消时这里会抛 TaskCanceledException，由调用方按「取消」处理；
                // 其余在飞的任务各自 finally 归还信号量，不会卡死。
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            finally
            {
                // 故意不 Dispose 信号量：取消/异常时可能还有任务在 finally 里 Release，
            }

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                    items.Add(slots[i]);
            }
            return items;
        }

        private static async Task FetchOneAsync<T>(T[] slots, int index, PanFileEntry file,
            Func<PanFileEntry, Task<T>> fetch, Action<PanFileEntry, Exception> onError,
            SemaphoreSlim gate, CancellationToken cancel) where T : class
        {
            await gate.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                slots[index] = await fetch(file).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                try
                {
                    if (onError != null)
                        onError(file, ex);
                }
                catch
                {
                    // 记错的回调自己出问题，不能连累其他文件
                }
            }
            finally
            {
                try { gate.Release(); } catch { /* 并发闸门：Release 失败（已满 / 已释放）不能盖住这一个文件的成功 / 失败结果。 */ }
            }
        }
    }
}
