// GeZi —— 多网盘下载器 (WPF/net48)

using GeZi.Core.Api;

namespace GeZi.Core.Support
{
    /// <summary>「这条续传记录来自哪儿」的唯一判据（2026-12-05 从两份实现合一）。</summary>
    public static class PendingSourceRules
    {
        /// <summary>按「是否来自分享 / 网盘类型 / 转存后的 fid」推导来源。</summary>
        public static PendingSource From(bool fromShare, int panKindValue, string savedFid)
        {
            if (!fromShare)
                return PendingSource.OwnDrive;

            if (LinkRoutePolicy.IsProviderKind(panKindValue))
                return PendingSource.ShareProvider;

            return string.IsNullOrEmpty(savedFid)
                ? PendingSource.ShareNoSave
                : PendingSource.ShareSaved;
        }
    }
}
