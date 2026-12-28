// GeZi —— 多网盘下载器 (WPF/net48)

using System.Collections.Generic;
using System.Text;

namespace GeZi.Core.Support
{
    /// <summary>「续传一条」里那三个纯判据（2026-12-05 从 MainWindow.ResumePendingBatchAsync 挖出来）。</summary>
    public static class ResumeBatchRules
    {
        /// <summary>续传完这批之后要不要按真实大小重排线程。</summary>
        public static bool ShouldReallocateThreads(int jobCount, int taskCount, int knownSizeCount)
        {
            return jobCount > 0 && (jobCount != taskCount || knownSizeCount > 0);
        }

        /// <summary>取链失败时给用户看的跳过原因：默认文案 + 可选的账号提示。</summary>
        public static string SkipReasonForFetchFailure(string failWhy, string accountHint)
        {
            string head = failWhy ?? "没重新取到直链（分享可能已失效或链接过期）";
            if (string.IsNullOrEmpty(accountHint))
                return head;
            return head + "（另外：" + accountHint + "）";
        }

        /// <summary>把多条跳过原因拼成一句话：保序、去重、丢空、最多 条，用中文分号连接。</summary>
        public static string JoinDistinctReasons(IEnumerable<string> reasons, int max)
        {
            if (reasons == null) return "";
            var seen = new HashSet<string>();
            var picked = new List<string>();
            foreach (var r in reasons)
            {
                if (string.IsNullOrEmpty(r)) continue;
                if (!seen.Add(r)) continue;
                picked.Add(r);
                if (max > 0 && picked.Count >= max) break;
            }
            var sb = new StringBuilder();
            for (int i = 0; i < picked.Count; i++)
            {
                if (i > 0) sb.Append("；");
                sb.Append(picked[i]);
            }
            return sb.ToString();
        }
    }
}
