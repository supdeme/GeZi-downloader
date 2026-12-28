// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Threading;
using System.Threading.Tasks;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;

namespace GeZi.DownloadEngine
{
    /// <summary>暂停令牌：替代 Python 里轮询 pause() 回调的方式。</summary>
    public sealed class PauseToken
    {
        private readonly ManualResetEventSlim _resumed = new ManualResetEventSlim(true);

        public bool IsPaused => !_resumed.IsSet;

        public void Pause() => _resumed.Reset();

        public void Resume() => _resumed.Set();

        /// <summary>暂停期间阻塞；取消时抛 OperationCanceledException。</summary>
        public async Task WaitIfPausedAsync(CancellationToken ct)
        {
            while (!_resumed.IsSet)
            {
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
        }
    }
}
