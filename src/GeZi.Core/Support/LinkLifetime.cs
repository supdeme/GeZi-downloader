// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Core.Support
{
    /// <summary>直链寿命的唯一来源。</summary>
    public static class LinkLifetime
    {
        /// <summary>服务端直链有效期（秒）。</summary>
        public const int ServerSeconds = 300;

        /// <summary>自愈估算时，一次刷新实际「可用」的比例。</summary>
        public const double UsableRatio = 0.75;

        /// <summary>本地缓存可用时长（秒）。</summary>
        public const int CacheSeconds = 240;
    }
}
