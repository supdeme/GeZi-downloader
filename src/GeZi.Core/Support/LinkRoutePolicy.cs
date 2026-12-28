// GeZi —— 多网盘下载器 (WPF/net48)

using GeZi.Core.Api;

namespace GeZi.Core.Support
{
    /// <summary>文件属于哪一条取链通道。</summary>
    public enum LinkChannel
    {
        /// <summary>夸克 / UC —— 同一套 ucpro 后端，走 QuarkClient。</summary>
        QuarkLike = 0,
        /// <summary>阿里 / 迅雷 —— 协议完全不同，走 IPanProvider。</summary>
        Provider = 1,
    }

    /// <summary>一次取链请求该走哪条路。</summary>
    public enum LinkFetchRoute
    {
        /// <summary>转存到中转目录后的取链：文件属于**分享那一家**的账号。</summary>
        Transit = 0,
        /// <summary>阿里/迅雷分享，免转存取直链。</summary>
        PanProviderShare = 1,
        /// <summary>夸克/UC 分享，走 ShareClient。</summary>
        QuarkShare = 2,
        /// <summary>阿里/迅雷自有网盘。</summary>
        ProviderOwn = 3,
        /// <summary>夸克/UC 自有网盘，走全局活客户端。</summary>
        QuarkOwn = 4,
    }

    /// <summary>续传时给某个文件换链该走哪条路。</summary>
    public enum LinkRefreshRoute
    {
        /// <summary>阿里/迅雷自有网盘——按网盘类型重建 provider。</summary>
        ProviderOwn = 0,
        /// <summary>阿里/迅雷分享——按网盘类型重建 provider 取分享链。</summary>
        PanProviderShare = 1,
        /// <summary>夸克/UC 分享——GetShareLinkWithReResolveAsync（会自动换 stoken）。</summary>
        QuarkShare = 2,
        /// <summary>夸克/UC 自有网盘——优先复用全局活客户端。</summary>
        QuarkOwn = 3,
    }

    /// <summary>「这条文件该用哪个客户端取链」的**唯一判据**。</summary>
    public static class LinkRoutePolicy
    {
        /// <summary>这条网盘是不是「其他网盘」（协议独立、要走 provider）。</summary>
        public static bool IsProviderKind(PanKind kind)
        {
            return kind == PanKind.Aliyun || kind == PanKind.Xunlei
                || kind == PanKind.C139 || kind == PanKind.Pan115
                || kind == PanKind.Tianyi || kind == PanKind.PikPak;
        }

        /// <summary>同上，入参是任务里存的整数形态（PendingTask.PanKind）。</summary>
        public static bool IsProviderKind(int panKindValue)
        {
            return IsProviderKind((PanKind)panKindValue);
        }

        /// <summary>这条网盘支不支持「免转存直链」（游客额度那条路）。</summary>
        public static bool SupportsNoSaveDirectLink(PanKind kind)
        {
            return kind == PanKind.Quark || kind == PanKind.Uc
                || kind == PanKind.C139 || kind == PanKind.Pan115;
        }

        /// <summary>这条网盘属于哪条通道。</summary>
        public static LinkChannel ChannelOf(PanKind kind)
        {
            return IsProviderKind(kind) ? LinkChannel.Provider : LinkChannel.QuarkLike;
        }

        /// <summary>同上，整数形态。</summary>
        public static LinkChannel ChannelOf(int panKindValue)
        {
            return ChannelOf((PanKind)panKindValue);
        }

        /// <summary>一次取链该走哪条路。 是界面上「分享 / 我的网盘」的模式开关： 它和 不是同一个东西 —— 解析完分享再切回 「我的网盘」， 仍是 true（指这批文件当初从分享来的）， 但此时不该再走分享取链。</summary>
        public static LinkFetchRoute Decide(bool transit, bool fromShare, bool shareMode,
            PanKind shareKind, PanKind ownKind)
        {
            // 转存到中转目录的文件属于**分享那一家**的账号：哪怕当前登录的是别家，
            // 也必须用 TransitClient，否则拿错客户端的 Cookie 去请求 CDN 会是 401/403。
            if (transit) return LinkFetchRoute.Transit;

            if (fromShare && shareMode && IsProviderKind(shareKind))
                return LinkFetchRoute.PanProviderShare;
            if (fromShare)
                return LinkFetchRoute.QuarkShare;

            return IsProviderKind(ownKind) ? LinkFetchRoute.ProviderOwn : LinkFetchRoute.QuarkOwn;
        }

        /// <summary>续传/下载中换链该走哪条路。</summary>
        public static LinkRefreshRoute DecideRefresh(bool fromShare, PanKind jobKind)
        {
            if (!fromShare)
                return IsProviderKind(jobKind) ? LinkRefreshRoute.ProviderOwn : LinkRefreshRoute.QuarkOwn;

            return IsProviderKind(jobKind)
                ? LinkRefreshRoute.PanProviderShare
                : LinkRefreshRoute.QuarkShare;
        }

        /// <summary>同上，整数形态（PendingTask.PanKind 就是 int）。</summary>
        public static LinkRefreshRoute DecideRefresh(bool fromShare, int jobKindValue)
        {
            return DecideRefresh(fromShare, (PanKind)jobKindValue);
        }
    }
}
