// GeZi —— 多网盘下载器 (WPF/net48)

namespace GeZi.Core.Models
{
    /// <summary>取链目标：一个待取直链的文件。</summary>
    public sealed class LinkTarget
    {
        public string Fid;

        /// <summary>仅「分享免转存」路径需要（share_fid_token）。</summary>
        public string Token;

        /// <summary>仅用于日志（用户看得懂的名字）。</summary>
        public string Name;

        /// <summary>2026-12-22：文件大小（迅雷转存复用按「同名同大小」匹配，0 = 未知）。</summary>
        public long Size;
    }
}
