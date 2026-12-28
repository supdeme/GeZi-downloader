// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.Core.Support
{
    /// <summary>从**凭证串**里解析「这个账号是谁」。</summary>
    public static class AccountIdentity
    {
        private const string XunleiRecordPrefix = "xlrec:";

        /// <summary>这个凭证串里的**账号 id**（真正的账号身份，换设备、换登录方式都不变）。</summary>
        public static string AccountIdFrom(string credential)
        {
            if (string.IsNullOrEmpty(credential))
                return null;
            try
            {
                if (credential.StartsWith(XunleiRecordPrefix, StringComparison.Ordinal))
                {
                    string body = credential.Substring(XunleiRecordPrefix.Length);
                    // 两种形态：{json}（账号登录）与 at|rt|sub|dev|cap（网页登录）
                    string fromJson = JsonField(body, "user_id") ?? JsonField(body, "sub");
                    if (!string.IsNullOrEmpty(fromJson))
                        return fromJson;
                    string[] parts = body.Split('|');
                    if (parts.Length > 2 && !string.IsNullOrEmpty(parts[2]))
                        return parts[2].Trim();
                    return null;
                }

                foreach (var seg in credential.Split(';'))
                {
                    var s = seg.Trim();
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = s.Substring(0, eq).Trim();
                    string v = s.Substring(eq + 1).Trim();
                    if (string.IsNullOrEmpty(v)) continue;
                    if (k.Equals("user_id", StringComparison.OrdinalIgnoreCase)
                        || k.Equals("userId", StringComparison.OrdinalIgnoreCase)
                        || k.Equals("domain_id", StringComparison.OrdinalIgnoreCase))
                        return v;
                }
            }
            catch
            {
                // 解析绝不能抛 —— 抛了会让整个存档流程失败。
            }
            return null;
        }

        /// <summary>这个凭证串里的**设备号**。</summary>
        public static string DeviceIdFrom(string credential)
        {
            if (string.IsNullOrEmpty(credential))
                return null;
            try
            {
                if (credential.StartsWith(XunleiRecordPrefix, StringComparison.Ordinal))
                {
                    string body = credential.Substring(XunleiRecordPrefix.Length);
                    string fromJson = JsonField(body, "device_id");
                    if (!string.IsNullOrEmpty(fromJson))
                        return fromJson;
                    // 🚨 网页登录形态：at|rt|sub|dev|cap —— 第 4 段才是设备号。
                    string[] parts = body.Split('|');
                    if (parts.Length > 3 && !string.IsNullOrEmpty(parts[3]))
                        return parts[3].Trim();
                    return null;
                }

                foreach (var seg in credential.Split(';'))
                {
                    var s = seg.Trim();
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = s.Substring(0, eq).Trim();
                    string v = s.Substring(eq + 1).Trim();
                    if (string.IsNullOrEmpty(v)) continue;
                    if (k.Equals("device_id", StringComparison.OrdinalIgnoreCase)
                        || k.Equals("deviceId", StringComparison.OrdinalIgnoreCase)
                        || k.Equals("aliyun_device_id", StringComparison.OrdinalIgnoreCase))
                        return v;
                }
            }
            catch
            {
                // 纯字符串解析：取不到设备号就返回 null 让指纹走兜底，
                // 抛出去会连累整个存档流程。
            }
            return null;
        }

        /// <summary>账号指纹：用来判断「这两份凭证是不是同一个账号」。</summary>
        /// <param name="credential">凭证串（Cookie / xlrec 记录 / token）。</param>
        /// <param name="accountId">调用方**已经从接口拿到**的账号 id（例如阿里 /v2/user/get 的 user_id）—— 这种 id 不在凭证串里，但比任何解析都可靠，优先使用。</param>
        public static string Fingerprint(string credential, string accountId = null)
        {
            if (!string.IsNullOrEmpty(accountId))
                return "aid:" + accountId;
            if (string.IsNullOrEmpty(credential))
                return "";

            string parsed = AccountIdFrom(credential);
            if (!string.IsNullOrEmpty(parsed))
                return "aid:" + parsed;

            string pus = null, uid = null, ctoken = null;
            foreach (var seg in credential.Split(';'))
            {
                var s = seg.Trim();
                int eq = s.IndexOf('=');
                if (eq <= 0) continue;
                string k = s.Substring(0, eq).Trim();
                string v = s.Substring(eq + 1).Trim();
                if (k == "__pus") pus = v;
                else if (k == "__uid") uid = v;
                else if (k == "ctoken") ctoken = v;
            }
            // 🚨 2026-12-06：**__uid 优先于 __pus**。
            if (!string.IsNullOrEmpty(uid)) return "uid:" + uid;
            if (!string.IsNullOrEmpty(pus)) return "pus:" + pus;
            if (!string.IsNullOrEmpty(ctoken)) return "ctk:" + ctoken;

            string deviceId = DeviceIdFrom(credential);
            if (!string.IsNullOrEmpty(deviceId))
                return "dev:" + deviceId;

            return "raw:" + credential;
        }

        /// <summary>两枚指纹**够不够格互相比较**（不比内容，只看它们是不是同一类可靠身份）。</summary>
        public static bool Comparable(string a, string b)
        {
            string pa = PrefixOf(a);
            string pb = PrefixOf(b);
            if (string.IsNullOrEmpty(pa) || !string.Equals(pa, pb, StringComparison.Ordinal))
                return false;
            return pa == "aid:" || pa == "pus:" || pa == "uid:" || pa == "ctk:";
        }

        /// <summary>指纹的前缀（含冒号）；没有前缀返回空串。</summary>
        private static string PrefixOf(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "";
            int colon = tag.IndexOf(':');
            if (colon <= 0) return "";
            return tag.Substring(0, colon + 1);
        }

        /// <summary>在 JSON 文本里取一个字符串字段（不引入序列化依赖）。</summary>
        private static string JsonField(string json, string field)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(field))
                return null;
            string needle = "\"" + field + "\"";
            int i = json.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            int colon = json.IndexOf(':', i + needle.Length);
            if (colon < 0) return null;
            int q1 = json.IndexOf('"', colon + 1);
            if (q1 < 0) return null;
            int q2 = json.IndexOf('"', q1 + 1);
            if (q2 <= q1) return null;
            string val = json.Substring(q1 + 1, q2 - q1 - 1);
            return string.IsNullOrEmpty(val) ? null : val;
        }
    }
}
