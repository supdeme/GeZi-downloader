// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace GeZi.Core.Support
{
    /// <summary>给「必须同步阻塞的原生调用」用的专用线程池。</summary>
    /// <remarks>
    /// BoringSSL 的 <c>SSL_read</c> 是阻塞的。原来这些调用直接扔进 .NET 线程池，
    /// 开几百条连接就会把全局池占满 —— 线程池每秒只补 1~2 个线程，补不上时
    /// UI 的 await 回调排在后面，界面跟着卡。
    /// 这里用固定 256 个后台线程隔离，全局线程池永远不受影响；
    /// 256 等于 UC 的最高档位，2048 上限下不会成为瓶颈。
    /// </remarks>
    public static class BlockingIoPool
    {
        /// <summary>工作线程数。</summary>
        public const int ThreadCount = 256;

        /// <summary>线程栈大小：这些线程只做网络读写，512 KiB 绰绰有余，还能省虚拟内存。</summary>
        private const int StackBytes = 512 * 1024;

        private static readonly BlockingCollection<Action> Queue = new BlockingCollection<Action>();

        static BlockingIoPool()
        {
            for (int i = 0; i < ThreadCount; i++)
            {
                var t = new Thread(Loop, StackBytes)
                {
                    IsBackground = true,
                    Name = "gezi-blocking-io-" + i,
                };
                t.Start();
            }
        }

        /// <summary>把一段阻塞工作交给专用线程执行。</summary>
        public static Task<T> RunAsync<T>(Func<T> work, CancellationToken cancel)
        {
            if (work == null) throw new ArgumentNullException("work");

            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (cancel.IsCancellationRequested)
            {
                tcs.TrySetCanceled();
                return tcs.Task;
            }

            Queue.Add(() =>
            {
                if (cancel.IsCancellationRequested)
                {
                    tcs.TrySetCanceled();
                    return;
                }

                try
                {
                    tcs.TrySetResult(work());
                }
                catch (OperationCanceledException)
                {
                    tcs.TrySetCanceled();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });

            return tcs.Task;
        }

        private static void Loop()
        {
            foreach (Action work in Queue.GetConsumingEnumerable())
            {
                try
                {
                    work();
                }
                catch
                {
                    // work 自己把异常写进 TaskCompletionSource；这里兜住「投递动作本身」抛出的意外。
                }
            }
        }
    }
}
