// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Text.RegularExpressions;

namespace GeZi.Core.Support
{
    /// <summary>运行日志脱敏 —— 把凭证类字符串从日志里抹掉再落盘。</summary>
    public static class LogRedactor
    {
        /// <summary>打码后的占位符。</summary>
        public const string Mask = "***";

        /// <summary>短于这个长度的值不打码（本来就不是凭证，打码反而丢信息）。</summary>
        private const int MinSecretLength = 8;

        // ---- 查询串签名参数 name=value（名后须紧跟 =） ----
        // ⚠️ 用 @"(?<name>...)=..." 非裸词：signature/design/signed 含 sign，裸匹配误打 ***；须前非字母数字+名后紧跟 =。
        private static readonly Regex QuerySecret = new Regex(
            @"(?<![A-Za-z0-9])" +
            @"(?<name>Signature|sign|st|auth_key|authkey|token|access_token|refresh_token|" +
            @"pan_token|__puus|__pus|ckey|expires_key|" +
            // 2026-12-07：设备号与验证码 token 按凭证处理（留前 4 位）。
            // 诊断包带落盘详细日志，含 deviceid=、captcha_token=；设备号跨会话关联机器，captcha 有效期内可冒用，勿原样进包；前 4 位够判两份是否同一。
            @"deviceid|device_id|x-captcha-token|captcha_token|captcha-token" +
            // 冒号后允许一空格：请求头写作 `x-captcha-token: xxxx`
            @")[=:]\s*(?<value>[^&\s""'<>]{4,})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // ---- 单字母参数 e：仅查询串语境（前须 ? 或 &） ----
        private static readonly Regex QueryExpirySecret = new Regex(
            @"(?<=[?&])e=(?<value>[^&\s""'<>]{4,})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // ---- 请求头/Cookie：Key: value 或 Key=value ----
        private static readonly Regex HeaderSecret = new Regex(
            @"(?<![A-Za-z0-9])(?<name>Authorization|Cookie|Set-Cookie|Bearer)\s*[:=]\s*(?<value>[^\r\n，。]{8,})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // ---- 令牌独立串（长、像 base64/jwt） ----
        // jwt 三段 eyJ...；或 ≥32 位十六进制/字母数字。仅打码「不像正常句子」：整串无空格且够长。
        private static readonly Regex JwtSecret = new Regex(
            @"\beyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{4,}",
            RegexOptions.Compiled);

        /// <summary>脱敏一条日志。null / 空串原样返回。</summary>
        public static string Redact(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string s = text;

            s = QuerySecret.Replace(s, m =>
            {
                string v = m.Groups["value"].Value;
                return m.Groups["name"].Value + "=" + MaskValue(v);
            });

            s = QueryExpirySecret.Replace(s, m => "e=" + MaskValue(m.Groups["value"].Value));

            s = HeaderSecret.Replace(s, m =>
            {
                return m.Groups["name"].Value + "=" + Mask;
            });

            s = JwtSecret.Replace(s, Mask);

            return s;
        }

        /// <summary>保留前 4 位便于分辨是同一个令牌，其余打码。</summary>
        private static string MaskValue(string v)
        {
            if (string.IsNullOrEmpty(v)) return v;

            // 已打码一律原样返回，保幂等。
            // 勿只看 StartsWith("***")：打码后 `abcd***` 二次被 MaskValue 当新值（长 7<8）再打 → 前 4 位丢。
            if (v.IndexOf(Mask, StringComparison.Ordinal) >= 0) return v;

            if (v.Length < MinSecretLength) return Mask;
            return v.Substring(0, 4) + Mask;
        }
    }
}
