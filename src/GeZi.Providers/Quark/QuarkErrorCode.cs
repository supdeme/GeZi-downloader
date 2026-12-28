// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Providers.Quark
{
    /// <summary>夸克接口的业务错误码常量（2026-10-11 新增，由「检查更新」功能引入）。</summary>
    public static class QuarkErrorCode
    {
        /// <summary>网盘容量不足：转存任务**异步轮询结果**里返回的容量类错误码。</summary>
        public const long CapacityInsufficient = 32003;

        /// <summary>转存接口（sharepage/save）**同步响应**里的「空间不足」业务码。</summary>
        public const long ShareSaveCapacityInsufficient = 23017;

        /// <summary>同上，夸克偶发返回的另一个取值。</summary>
        public const long ShareSaveCapacityInsufficientAlt = 23018;

        /// <summary>转存任务「成功」的终态值（/1/clouddrive/task 返回的 data.status）。</summary>
        public const long TaskStatusSuccess = 2;

        /// <summary>分享需要提取码（2026-11-21 实测确认）：sharepage/token 带空 passcode 请求时返回 status=404, code=41008, message="需要提取码"。</summary>
        public const long PasscodeRequired = 41008;
    }
}
