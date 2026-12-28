// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Text;

namespace GeZi.Core.Support
{
    /// <summary>从"用户手上能拿到的东西"里解析出可用的 Cookie 串。</summary>
    public static class CookieText
    {
        /// <summary>把文件/粘贴板内容解析成 Cookie 串。</summary>
        public static string Parse(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return "";

            string s = raw.Trim().TrimStart('\uFEFF').Trim();
            if (s.Length == 0)
                return "";

            // JSON 形态：交给 JSON 分支
            if (s[0] == '[' || s[0] == '{')
            {
                string fromJson = TryParseJson(s);
                if (!string.IsNullOrEmpty(fromJson))
                    return fromJson;
                // JSON 解析失败就往下当纯文本再试一次（容错）
            }

            return NormalizeRaw(s);
        }

        /// <summary>把原始 Cookie 串规整成 "k=v; k2=v2"。</summary>
        private static string NormalizeRaw(string s)
        {
            // 去掉可能的 "Cookie: " / "cookie:" 前缀
            string t = s.Trim();
            if (t.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
                t = t.Substring("Cookie:".Length);

            // 跨行的直接拼成一行 —— 按 ';' 切时换行会残留在键值里
            t = t.Replace("\r", " ").Replace("\n", " ");

            return Join(ParsePairs(t));
        }

        /// <summary>解析 "a=1; b=2" 形式的键值对。</summary>
        private static Dictionary<string, string> ParsePairs(string s)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(s))
                return d;
            foreach (var part in s.Split(';'))
            {
                var p = part.Trim();
                if (p.Length == 0) continue;
                int eq = p.IndexOf('=');
                if (eq <= 0) continue;                 // 没有 '=' 或 '=' 在最前 → 不是有效键值对
                var k = p.Substring(0, eq).Trim();
                var v = p.Substring(eq + 1).Trim();
                if (k.Length > 0) d[k] = v;
            }
            return d;
        }

        /// <summary>已知网盘域名的关键字白名单。</summary>
        private static readonly string[] KnownPanDomains =
        {
            "quark",        // 夸克：pan.quark.cn / drive-pc.quark.cn
            "uc.cn",        // UC：pc-api.uc.cn / drive.uc.cn
            "ucweb",        // UC：老的 ucweb.com
            "alipan",       // 阿里（新主体）：www.alipan.com / passport.alipan.com
            "aliyundrive",  // 阿里（旧主体）：www.aliyundrive.com
            "aliyun",       // 阿里：*.aliyun.com
            "xunlei",       // 迅雷：pan.xunlei.com / xluser-ssl.xunlei.com
            "139.com",      // 移动：yun.139.com / caiyun.139.com / *-kd-njs.yun.139.com
            "115.com",      // 115网盘：webapi.115.com / my.115.com
            "115cdn",       // 115网盘分享：115cdn.com
            "115rc",        // 115网盘分享：115rc.com
            "anxia",        // 115网盘短链：anxia.com
            "189.cn",       // 天翼：cloud.189.cn / api.cloud.189.cn / open.e.189.cn
            "mypikpak",     // PikPak：api-drive/user.mypikpak.com
        };

        /// <summary>域名是否属于已知网盘（大小写不敏感，子串匹配）。</summary>
        private static bool IsKnownPanDomain(string domain)
        {
            if (string.IsNullOrEmpty(domain))
                return false;
            foreach (var d in KnownPanDomains)
            {
                if (domain.IndexOf(d, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string TryParseJson(string json)
        {
            object parsed;
            try
            {
                int i = 0;
                parsed = ParseValue(json, ref i);
            }
            catch
            {
                return "";
            }

            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // ① 数组：每个元素形如 {name, value, domain}
            var arr = parsed as List<object>;
            if (arr != null)
            {
                // ⚠️ 必须按域过滤：用户可能导出**整个浏览器**的 Cookie，
                var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var it in arr)
                {
                    var o = it as Dictionary<string, object>;
                    if (o == null) continue;
                    string name = Str(o, "name", "Name", "key", "Key");
                    string value = Str(o, "value", "Value");
                    if (name.Length == 0 || value.Length == 0) continue;

                    all[name] = value;

                    string domain = Str(o, "domain", "Domain");
                    // 没有 domain 字段（手搓的 JSON）→ 当作可信，直接收
                    if (domain.Length == 0 || IsKnownPanDomain(domain))
                        dict[name] = value;
                }

                // 🚨 兜底：白名单一条都没命中时**不要**返回空串。
                // 比不过滤更糟。宁可多收几条无关 Cookie，也不能把 JSON 当 Cookie。
                if (dict.Count == 0)
                    return Join(all);
                return Join(dict);
            }

            // ② 对象
            var obj = parsed as Dictionary<string, object>;
            if (obj != null)
            {
                // ②a 单个 cookie 对象：{name, value}
                string n1 = Str(obj, "name", "Name");
                string v1 = Str(obj, "value", "Value");
                if (n1.Length > 0 && v1.Length > 0)
                {
                    dict[n1] = v1;
                    return Join(dict);
                }

                // ②b 里面直接放了整串 cookie：{cookie: "a=1; b=2"}
                foreach (var key in new[] { "cookie", "cookieString", "cookie_string", "raw" })
                {
                    if (obj.TryGetValue(key, out var cv))
                    {
                        string cs = cv as string;
                        if (!string.IsNullOrEmpty(cs))
                            return NormalizeRaw(cs);
                    }
                }

                // ②c 退化成 name → value 映射
                foreach (var kv in obj)
                {
                    string v = kv.Value as string;
                    if (v == null) continue;
                    if (kv.Key.Length == 0) continue;
                    dict[kv.Key] = v;
                }
                return Join(dict);
            }

            return "";
        }

        // ────────────────────────────────────────────────────────────

        private static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            // 数字 / true / false / null：cookie 场景用不到具体值，原样取 token 即可
            int start = i;
            while (i < s.Length && s[i] != ',' && s[i] != '}' && s[i] != ']'
                   && !char.IsWhiteSpace(s[i]))
                i++;
            return s.Substring(start, i - start);
        }

        private static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++;                                  // 跳过 '{'
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '}') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                if (s[i] != '"') { i++; continue; }   // 容错：跳过意外字符

                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                object val = ParseValue(s, ref i);
                d[key] = val;
            }
            return d;
        }

        private static List<object> ParseArray(string s, ref int i)
        {
            var list = new List<object>();
            i++;                                  // 跳过 '['
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == ']') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                list.Add(ParseValue(s, ref i));
            }
            return list;
        }

        private static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;                                  // 跳过起始引号
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(i, 4),
                                    System.Globalization.NumberStyles.HexNumber,
                                    System.Globalization.CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: sb.Append(e); break;   // \" \\ \/ 等
                }
            }
            return sb.ToString();
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static string Str(Dictionary<string, object> o, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (o.TryGetValue(k, out var v))
                {
                    var s = v as string;
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            return "";
        }

        private static string Join(Dictionary<string, string> dict)
        {
            if (dict == null || dict.Count == 0)
                return "";
            var sb = new StringBuilder();
            foreach (var kv in dict)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(kv.Key).Append('=').Append(kv.Value);
            }
            return sb.ToString();
        }
    }
}
