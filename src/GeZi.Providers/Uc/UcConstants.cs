// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Providers.Uc
{
    /// <summary>UC 网盘的端点与指纹。</summary>
    public static class UcConstants
    {
        /// <summary>API 主机。 ⚠️ 实测关键结论：UC 的 API 与网页前端是两台不同的主机。</summary>
        public const string ApiBase = "https://pc-api.uc.cn";

        /// <summary>网页前端主机（登录、取 ctoken 用）。</summary>
        public const string WebBase = "https://drive.uc.cn";

        public const string Referer = "https://drive.uc.cn/";
        public const string Origin = "https://drive.uc.cn";

        /// <summary>产品代号查询参数值。 夸克用 pr=ucpro，UC 用 pr=UCBrowser（依据 YunX 的 UCConstants 抓包值）。</summary>
        public const string Pr = "UCBrowser";

        /// <summary>登录态验证接口（未登录时 data 为空对象）。</summary>
        public const string AccountInfoUrl = "https://drive.uc.cn/account/info";

        /// <summary>会话刷新接口：去掉 __puus 后请求它，服务端会在 Set-Cookie 里重新下发一个新鲜的 __puus。</summary>
        public const string ConfigUrl = "https://pc-api.uc.cn/1/clouddrive/config?pr=UCBrowser&fr=pc";

        /// <summary>WebView 登录页。</summary>
        public const string LoginUrl = "https://drive.uc.cn/";

        /// <summary>关键 Cookie 字段：UC 与夸克共用这两个名字， 两个都齐才算拿到完整登录态（依据 YunX 的 isValidCookie）。</summary>
        public const string CookiePus = "__pus";
        public const string CookiePuus = "__puus";

        /// <summary>__puus 约 3 小时有效，提前到 90 分钟刷新。</summary>
        public const int PuusRefreshIntervalMs = 90 * 60 * 1000;

        /// <summary>API 调用 UA：伪装成 UC 网盘 PC 客户端。</summary>
        /// <summary>⚠️ Channel 必须是 ucpan_other_ch（UC 自己的渠道）， 原来写成夸克的 pckk_other_ch 会自证「不是 UC 客户端」。</summary>
        public static string ApiUa
        {
            get { return GeZi.Core.Support.PanClientProfile.For(GeZi.Core.Api.PanKind.Uc).ApiUserAgent; }
        }

        /// <summary>下载直链 UA，必须与 同族。</summary>
        public static string DlUa
        {
            get { return GeZi.Core.Support.PanClientProfile.For(GeZi.Core.Api.PanKind.Uc).DownloadUserAgent; }
        }

        /// <summary>UC 客户端的 Sec-CH-UA 值。</summary>
        public static string SecChUa
        {
            get
            {
                return GeZi.Core.Support.PanClientProfile.For(GeZi.Core.Api.PanKind.Uc)
                    .CommonHeaders["Sec-Ch-Ua"];
            }
        }

        /// <summary>取链 URL 用的客户端版本号（sys=win32&amp;ve=1.8.8）。</summary>
        public const string ClientVersion = "1.8.8";

        /// <summary>网页端 UA：只有 drive.uc.cn/account/info 认它。</summary>
        /// <remarks>
        /// 实测：同一个 <c>account/info</c>，用 <see cref="ApiUa"/> 请求稳定返回
        /// <c>{"success":false,"code":"AUTH_ERROR"}</c>，换成普通 Chrome UA 立刻
        /// 返回 <c>{"success":true,"data":{"nickname":…}}</c>。这条接口是网页域接口，
        /// 按 UA 分身份，与 API 会话的 <c>pc-api.uc.cn</c> 不是一套。
        /// </remarks>
        public const string WebUa =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        /// <summary>登录 Cookie 名。</summary>
        public const string LoginCookieKey = "__puus";

        /// <summary>CSRF token 的 Cookie 名（访问首页时下发）。</summary>
        public const string CsrfCookieName = "ctoken";

        /// <summary>CSRF token 请求头名（实测有效；csrf-token 无效）。</summary>
        public const string CsrfTokenHeader = "x-csrf-token";

        /// <summary>单次请求的默认页大小（与夸克保持一致，服务端接受 50）。</summary>
        public const int PageSize = 50;
    }
}