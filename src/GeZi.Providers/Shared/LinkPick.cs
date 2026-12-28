// GeZi —— 多网盘下载器 (WPF/net48)

using System.Collections.Generic;
using GeZi.Core.Models;

namespace GeZi.Providers.Shared
{
    /// <summary>「从一批取链结果里挑一条能用的」。</summary>
    public static class LinkPick
    {
        /// <summary>取第一个带非空 download_url 的链；集合为空或全不可用返回 null。</summary>
        public static DownloadLink FirstUsable(IEnumerable<DownloadLink> links)
        {
            if (links == null) return null;
            foreach (var l in links)
            {
                if (l != null && !string.IsNullOrEmpty(l.DownloadUrl))
                    return l;
            }
            return null;
        }
    }
}
