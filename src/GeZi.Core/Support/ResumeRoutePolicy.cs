// GeZi —— 多网盘下载器 (WPF/net48)

using GeZi.Core.Api;

namespace GeZi.Core.Support
{
    /// <summary>续传时这条任务该走哪条取链路径。</summary>
    public enum ResumeRoute
    {
        /// <summary>阿里/迅雷分享：provider 内部自己转存再取链。</summary>
        ProviderShare = 0,

        /// <summary>阿里/迅雷自有网盘：provider 的自有网盘取链。</summary>
        ProviderOwn = 1,

        /// <summary>夸克/UC 分享：ShareClient + 重解析分享换凭证。</summary>
        QuarkShare = 2,

        /// <summary>夸克/UC 自有网盘：优先复用全局活客户端。</summary>
        QuarkOwn = 3,
    }

    /// <summary>「这条续传任务该怎么取链」的**唯一判据**（纯函数）。</summary>
    public static class ResumeRoutePolicy
    {
        public static ResumeRoute Decide(PendingSource source, PanKind kind)
        {
            switch (source)
            {
                case PendingSource.ShareProvider:
                    return ResumeRoute.ProviderShare;

                case PendingSource.ShareNoSave:
                case PendingSource.ShareSaved:
                    return ResumeRoute.QuarkShare;

                default:
                    // OwnDrive：夸克系走全局活客户端，阿里/迅雷走 provider。
                    return LinkRoutePolicy.IsProviderKind(kind)
                        ? ResumeRoute.ProviderOwn
                        : ResumeRoute.QuarkOwn;
            }
        }

        /// <summary>同上，网盘类型是记录里存的 int。</summary>
        public static ResumeRoute Decide(PendingSource source, int panKindValue)
        {
            return Decide(source, (PanKind)panKindValue);
        }
    }
}
