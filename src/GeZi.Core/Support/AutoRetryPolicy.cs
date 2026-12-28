// GeZi —— 多网盘下载器 (WPF/net48)

using System;

namespace GeZi.Core.Support
{
    /// <summary>「失败的任务要不要自动再试一次」的判据（纯函数，供界面与自检共用）。</summary>
    public static class AutoRetryPolicy
    {
        /// <summary>失败后等多久才自动重试（秒）。</summary>
        public const int DelaySeconds = 180;

        /// <summary>最多自动重试几轮（之后只保留手动入口）。</summary>
        public const int MaxRounds = 2;

        /// <summary>现在该不该自动重试这条失败任务。</summary>
        /// <param name="retryable">失败原因是否属于「换条连接/等一会儿就可能好」。</param>
        /// <param name="roundsDone">已经自动重试过几轮。</param>
        /// <param name="sinceFailure">距上次失败过了多久。</param>
        public static bool ShouldRetry(bool retryable, int roundsDone, TimeSpan sinceFailure)
        {
            if (!retryable) return false;
            if (roundsDone < 0) roundsDone = 0;
            if (roundsDone >= MaxRounds) return false;
            if (sinceFailure < TimeSpan.Zero) return false;
            return sinceFailure.TotalSeconds >= DelaySeconds;
        }

    }
}
