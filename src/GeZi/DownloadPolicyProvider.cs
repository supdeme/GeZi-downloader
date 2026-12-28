// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using System.Threading;
using GeZi.DownloadEngine.Planning;

namespace GeZi
{
    /// <summary>「当前配置快照」的唯一持有者（2026-12-05 从 MainWindow.Policy.cs 收口出来）。</summary>
    internal sealed class DownloadPolicyProvider
    {
        private DownloadPolicy _policy;
        private int _policyRevision;

        /// <summary>取当前快照；没建过就现建一次（启动早期某些路径会先于捕获点调用）。</summary>
        /// <param name="capture">按版本号生成快照的工厂（由 MainWindow 提供，它才知道 _settings）。</param>
        public DownloadPolicy Current(Func<int, DownloadPolicy> capture)
        {
            var p = Volatile.Read(ref _policy);
            if (p != null) return p;

            Rebuild(capture);
            return Volatile.Read(ref _policy);
        }

        /// <summary>重建并发布快照，返回新建的那一份（调用方拿它打日志）。</summary>
        public DownloadPolicy Rebuild(Func<int, DownloadPolicy> capture)
        {
            int revision = Interlocked.Increment(ref _policyRevision);
            var p = capture(revision);
            Volatile.Write(ref _policy, p);
            return p;
        }
    }
}
