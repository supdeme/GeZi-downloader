// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Core.Support
{
    /// <summary>夸克网页端公开接口的常量，全部来自原 Python 核心里已验证的取值。</summary>
    public static class QuarkConstants
    {
        public const string ApiBase = "https://drive-pc.quark.cn";
        public const string AccountUrl = "https://pan.quark.cn/account/info";

        /// <summary>会话刷新接口：去掉 __puus 请求它，服务端会在 Set-Cookie 里重新下发新鲜的 __puus。</summary>
        public const string ConfigUrl = "https://drive-pc.quark.cn/1/clouddrive/config?pr=ucpro&fr=pc";
        public const string Referer = "https://pan.quark.cn/";
        public const string Origin = "https://pan.quark.cn";

        /// <summary>API 调用用的 UA：伪装成夸克网盘 PC 客户端（Electron）。</summary>
        public const string ApiUa =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) quark-cloud-drive/3.14.2 Chrome/112.0.5615.165 " +
            "Electron/24.1.3.8 Safari/537.36 Channel/pckk_other_ch";

        /// <summary>下载直链用的 UA。 **必须与 ApiUa 保持同族（客户端伪装）**，不要改回普通浏览器 UA。</summary>
        public const string DlUa =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) quark-cloud-drive/3.14.2 Chrome/112.0.5615.165 " +
            "Electron/24.1.3.8 Safari/537.36 Channel/pckk_other_ch";

        public const string DefaultFolder = "GeZi";
        public const string LoginCookieKey = "__puus";

        public const string QrLoginGetToken = "https://uop.quark.cn/cas/ajax/getTokenForQrcodeLogin";
        public const string QrLoginGetTicket = "https://uop.quark.cn/cas/ajax/getServiceTicketByQrcodeToken";
        public const string QrLoginScanBase = "https://su.quark.cn/4_eMHBJ";

        /// <summary>用 service_ticket 激活登录态的**备用入口**（位于可达的 uop 域）。</summary>
        public const string CasLoginUrl = "https://uop.quark.cn/cas/login";

        // 三种状态全被吞掉，界面一直卡着不动 —— 这才是"扫码好像有问题"的根因。
        /// <summary>未扫码：'Query result is empty' —— 二维码还没被扫。</summary>
        public const long QrStatusWaitingScan = 50004001;
        /// <summary>token 无效或已过期：'Token Not Found' —— 需刷新二维码。</summary>
        public const long QrStatusTokenNotFound = 50004002;
        /// <summary>token 已失效/被替换：'Token Expired' 类 —— 需刷新二维码。</summary>
        public const long QrStatusTokenExpired = 50004003;

        public const int DownloadThreads = 64;

        /// <summary>单次读取字节数（下载缓冲区大小）。</summary>
        public const int DownloadChunk = 256 * 1024;
    }
}
