// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Text;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;

namespace GeZi.Providers.Xunlei
{
    /// <summary>迅雷云盘端点与指纹。 这是三个网盘里最难的一个，原因不是接口复杂，而是风控： 取链接口要求 x-captcha-token —— 那是极验滑块验证码的产物， 必须由真人拖动滑块生成。</summary>
    public static class XunleiConstants
    {
        /// <summary>业务 API 主机。</summary>
        public const string ApiBase = "https://api-pan.xunlei.com";

        public const string Referer = "https://pan.xunlei.com/";
        public const string Origin = "https://pan.xunlei.com";

        /// <summary>网页版 UA。</summary>
        public const string ApiUa =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

        public const string DlUa = ApiUa;

        /// <summary>客户端版本号，作为 X-Client-Version 请求头发给 pan 接口。</summary>
        public const string ClientVersion = "8.31.0.9726";

        /// <summary>验证码 token 请求头（极验滑块产物，必须由用户提供）。</summary>
        public const string CaptchaTokenHeader = "x-captcha-token";

        /// <summary>登录态请求头（迅雷网页版用 Authorization: Bearer &lt;pan_token&gt;）。</summary>
        public const string AuthorizationHeader = "Authorization";

        /// <summary>列目录默认页大小。</summary>
        public const int PageSize = 100;

        /// <summary>分享根目录：GET /drive/v1/share。</summary>
        public const string ShareRootPath = "/drive/v1/share";

        /// <summary>分享子目录：GET /drive/v1/share/detail。</summary>
        public const string ShareDetailPath = "/drive/v1/share/detail";

        /// <summary>分享转存：POST /drive/v1/share/restore。</summary>
        public const string ShareRestorePath = "/drive/v1/share/restore";

        /// <summary>自己网盘的文件接口：POST /drive/v1/files（建目录）。</summary>
        public const string FilesPath = "/drive/v1/files";

        /// <summary>批量删除：POST /drive/v1/files:batchDelete（转存后清理用）。</summary>
        public const string BatchDeletePath = "/drive/v1/files:batchDelete";

        /// <summary>列目录的过滤条件：**只要没进回收站的文件**。</summary>
        public const string NotTrashedFilter = "{\"trashed\":{\"eq\":false}}";

        /// <summary>转存用的临时文件夹名。</summary>
        public const string TempFolderName = "GeZi";

        /// <summary>设备标识参数名。 实测确认必需：不带它请求 /drive/v1/share，服务端返回 {"error":"invalid_argument","detail":"device_id is empty"}。</summary>
        public const string DeviceIdParam = "device_id";

        /// <summary>客户端 ID（迅雷 API 常与 device_id 一起出现）。</summary>
        public const string ClientIdParam = "client_id";

        /// <summary>网页版（pan.xunlei.com）当前使用的 client_id。</summary>
        public const string ClientId = "Xqp0kJBXWhwaTpB6";

        // 账号登录走的是安卓客户端协议，client_id / secret / 版本号必须换成下面这套，

        /// <summary>迅雷账号服务主机（登录、短信、令牌刷新都在这里）。</summary>
        public const string AuthBase = "https://xluser-ssl.xunlei.com";

        /// <summary>安卓客户端 client_id（账号登录专用）。</summary>
        public const string AppClientId = "Xp6vsxz_7IYVw2BB";

        /// <summary>安卓客户端 client_secret（账号登录专用）。</summary>
        public const string AppClientSecret = "Xp6vsy4tN9toTVdMSpomVdXpRmES";

        /// <summary>安卓客户端版本号，参与 captcha_sign 计算，不能随意改。</summary>
        public const string AppVersion = "8.31.0.9726";

        /// <summary>安卓客户端包名，参与设备签名与 captcha_sign 计算。</summary>
        public const string AppPackageName = "com.xunlei.downloadprovider";

        /// <summary>设备签名里固定的盐（与包名一起参与 sha1）。</summary>
        public const string DeviceSignSalt = "4034a062aaa22f906fca4fefe9fb3a3021";

        /// <summary>账号登录请求的 UA（与 sdkVersion 一起构成客户端指纹）。</summary>
        public const string AppUa =
            "ANDROID-com.xunlei.downloadprovider/8.31.0.9726 netWorkType/5G appid/40 " +
            "deviceName/Xiaomi_M2004j7ac deviceModel/M2004J7AC OSVersion/12 " +
            "protocolVersion/301 platformVersion/10 sdkVersion/512000 " +
            "Oauth2Client/0.9 (Linux 4_14_186-perf-gddfs8vbb238b) (JAVA 0)";

        /// <summary>短信验证码登录用的 sdkVersion。</summary>
        public const string SmsSdkVersion = "231500";

        /// <summary>密码登录用的 sdkVersion。</summary>
        public const string PasswordSdkVersion = "513006";

        // ---------------- 网页令牌刷新（扫码 / 网页登录那套） ----------------

        /// <summary>网页版 client_id（与上面的 同值，语义上单列出来）。</summary>
        public const string WebClientId = ClientId;

        /// <summary>网页令牌刷新用的桌面 UA（必须是桌面浏览器，不能是安卓客户端）。</summary>
        public const string DesktopUa =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        /// <summary>与 配套的 client hints。</summary>
        public const string DesktopSecChUa =
            "\"Google Chrome\";v=\"131\", \"Chromium\";v=\"131\", \"Not_A Brand\";v=\"24\"";

        /// <summary>桌面浏览器固定为 ?0（不是移动端）。</summary>
        public const string DesktopSecChUaMobile = "?0";

        /// <summary>桌面平台标识。</summary>
        public const string DesktopSecChUaPlatform = "\"Windows\"";

        /// <summary>把字符串转义成可以安全嵌进 JSON 字面量的形式。</summary>
        public static string EscapeJson(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            var sb = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>captcha_sign 的 10 个盐，**顺序不能变** —— 它是逐轮链式 md5， 换序结果完全不同。</summary>
        public static readonly string[] CaptchaSalts =
        {
            "9uJNVj/wLmdwKrJaVj/omlQ",
            "Oz64Lp0GigmChHMf/6TNfxx7O9PyopcczMsnf",
            "Eb+L7Ce+Ej48u",
            "jKY0",
            "ASr0zCl6v8W4aidjPK5KHd1Lq3t+vBFf41dqv5+fnOd",
            "wQlozdg6r1qxh0eRmt3QgNXOvSZO6q/GXK",
            "gmirk+ciAvIgA/cxUUCema47jr/YToixTT+Q6O",
            "5IiCoM9B1/788ntB",
            "P07JH0h6qoM6TSUAK2aL9T5s2QBVeY9JWvalf",
            "+oK0AN",
        };
    }
}