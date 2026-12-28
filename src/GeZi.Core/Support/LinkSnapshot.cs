// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Text;

namespace GeZi.Core.Support
{
    /// <summary>「上次下载用的那条直链 + 它需要的请求头」的快照，整体加密后随任务落盘。</summary>
    public static class LinkSnapshot
    {
        private const char Sep = '\n';

        /// <summary>打包并加密。URL 为空时返回空串（没有直链就没有快照的意义）。</summary>
        public static string Pack(string url, string cookie, string referer,
            string userAgent, string origin)
        {
            if (string.IsNullOrEmpty(url))
                return "";
            try
            {
                // 逐段 base64：段内不会出现分隔符，Cookie 里有分号换行都不怕。
                string plain = string.Join(Sep.ToString(), new[]
                {
                    Encode(url), Encode(cookie), Encode(referer), Encode(userAgent), Encode(origin),
                });
                return SecretProtector.Protect(plain) ?? "";
            }
            catch
            {
                // 打包失败绝不影响下载 —— 只是这一条没有兜底快照。
                return "";
            }
        }

        /// <summary>解密并解包。任何异常都返回 false（调用方当作「没有快照」）。</summary>
        public static bool TryUnpack(string stored, out string url, out string cookie,
            out string referer, out string userAgent, out string origin)
        {
            url = cookie = referer = userAgent = origin = "";
            if (string.IsNullOrEmpty(stored))
                return false;
            try
            {
                string plain = SecretProtector.Unprotect(stored);
                if (string.IsNullOrEmpty(plain))
                    return false;
                string[] parts = plain.Split(Sep);
                if (parts.Length < 5)
                    return false;
                url = Decode(parts[0]);
                cookie = Decode(parts[1]);
                referer = Decode(parts[2]);
                userAgent = Decode(parts[3]);
                origin = Decode(parts[4]);
                return !string.IsNullOrEmpty(url);
            }
            catch
            {
                return false;
            }
        }

        private static string Encode(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        }

        private static string Decode(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try
            {
                return Encoding.UTF8.GetString(Convert.FromBase64String(s));
            }
            catch
            {
                return "";
            }
        }
    }
}
