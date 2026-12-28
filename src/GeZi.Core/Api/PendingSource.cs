// GeZi —— 多网盘下载器 (WPF/net48)

namespace GeZi.Core.Api
{
    /// <summary>一条未完成任务的**来源类型** —— 决定续传时该怎么重新取直链。</summary>
    public enum PendingSource
    {
        /// <summary>我的网盘里的自有文件：按 Fid 走 OwnDownloadLinks，不需要任何分享凭证。</summary>
        OwnDrive = 0,

        /// <summary>分享免转存（不写入网盘，直接从分享取链）。</summary>
        ShareNoSave = 1,

        /// <summary>分享已转存到自己网盘（夸克/UC 的「转存→取直链」）。</summary>
        ShareSaved = 2,

        /// <summary>阿里/迅雷分享：provider 内部自己完成「转存→取直链」。</summary>
        ShareProvider = 3,
    }
}
