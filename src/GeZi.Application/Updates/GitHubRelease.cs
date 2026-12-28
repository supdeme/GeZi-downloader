// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;

namespace GeZi.Services
{
    /// <summary>GitHub Releases 里的一个发布版本（2026-10-18「新一代检查更新」）。</summary>
    public sealed class GitHubRelease
    {
        /// <summary>从 tag_name（如 v2.2.0）解析出的三段版本号。</summary>
        public UpdateVersion Version { get; set; }

        /// <summary>原始 tag（如 v2.2.0），展示用。</summary>
        public string TagName { get; set; }

        /// <summary>Release 标题（GitHub 的 name 字段，如「鸽子下载 v2.2.0 —— …」）。</summary>
        public string Title { get; set; }

        /// <summary>更新说明（Markdown 原文）。</summary>
        public string Body { get; set; }

        /// <summary>Release 详情页地址（「前往下载」就打开它）。</summary>
        public string HtmlUrl { get; set; }

        /// <summary>安装包字节数（从 assets 里挑 GeZi-*-win64.zip）；取不到为 0。</summary>
        public long AssetSize { get; set; }

        /// <summary>安装包的直链（GitHub 的 browser_download_url）；取不到为空串。</summary>
        public string AssetUrl { get; set; }

        /// <summary>发布时间（UTC）；取不到为 null。</summary>
        public DateTime? PublishedAt { get; set; }

        /// <summary>是否可用（至少要有版本号和详情页地址）。</summary>
        public bool IsValid
        {
            get { return Version != null && !string.IsNullOrEmpty(HtmlUrl); }
        }
    }
}
