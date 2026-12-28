// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Globalization;

namespace GeZi.Core.Support
{
    /// <summary>直链质量评估。 同一个文件从不同官方入口取回的直链，CDN 节点、签名有效期、限速策略都可能不同， 质量差的表现为：下载中途容易 403/断流、单连接速度低。</summary>
    public static class LinkQuality
    {
        /// <summary>低于这个剩余有效期（秒）的直链，长任务必然中途过期。</summary>
        public const int ShortLifetimeSeconds = 600;

        /// <summary>Expires 的合理区间：2000-01-01 ~ 2200-01-01，超出说明解析错了。</summary>
        private const long MinExpiresUnix = 946684800L;
        private const long MaxExpiresUnix = 7258118400L;

        /// <summary>过期时间的参数名，按命中优先级排列（OSS 风格在前）。</summary>
        private static readonly string[] ExpireKeys = { "Expires=", "expire=", "x-oss-expires=" };

        /// <summary>对一条直链打分。返回负值表示“不可用”。</summary>
        public static int Score(string url)
        {
            if (string.IsNullOrEmpty(url) || url.Length <= 20)
                return -1;

            int score = 0;

            // 1) 必须是 https：http 直链在多数网络下会被劫持或降速
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                score += 100;

            // 2) 签名参数完整度：官方直链通常带 auth_key / 时间戳等，缺了就容易过期
            if (url.IndexOf("auth_key=", StringComparison.OrdinalIgnoreCase) >= 0) score += 30;
            if (url.IndexOf("Expires=", StringComparison.OrdinalIgnoreCase) >= 0) score += 15;
            if (url.IndexOf("Signature=", StringComparison.OrdinalIgnoreCase) >= 0) score += 15;

            // 3) 域名倾向：直连 CDN 域名通常比走跳转域名少一跳
            if (Contains(url, ".quark.cn")) score += 10;
            if (Contains(url, ".uc.cn")) score += 6;
            if (Contains(url, "cdn")) score += 5;

            // 4) 剩余有效期：这是「下载中途 403/断流」的直接原因
            long? rem = RemainingSeconds(url);
            if (rem.HasValue)
            {
                long r = rem.Value;
                if (r <= 0) score -= 300;                                  // 已过期：直接判负
                else if (r < ShortLifetimeSeconds) score -= 60;            // 快过期：只剩换链窗口
                else if (r < 3600) { }                                     // 1 小时内：不加不减
                else if (r < 21600) score += 15;                           // 1~6 小时
                else score += 25;                                          // 6 小时以上
            }

            // 5) 明显是占位/错误页的，直接判负
            if (Contains(url, "error") || Contains(url, "denied") || Contains(url, "forbidden"))
                score -= 200;

            // 6) 极短 URL 多半是跳转壳而非真实直链
            if (url.Length < 60) score -= 20;

            return score;
        }

        /// <summary>解析直链里的过期时间（Unix 秒）。</summary>
        public static long? ExpiresUnix(string url)
        {
            if (string.IsNullOrEmpty(url))
                return null;

            foreach (var key in ExpireKeys)
            {
                int i = url.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                if (i < 0)
                    continue;

                int start = i + key.Length;
                int end = start;
                while (end < url.Length && url[end] != '&' && url[end] != '#')
                    end++;
                if (end - start < 6)
                    continue;

                string raw = url.Substring(start, end - start);
                long v;
                bool ok = long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out v);
                if (ok)
                {
                    if (v > 100000000000L)   // 13 位毫秒
                        v /= 1000;
                    ok = v >= MinExpiresUnix && v <= MaxExpiresUnix;
                }
                if (!ok)
                {
                    ok = long.TryParse(raw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)
                        && v >= MinExpiresUnix && v <= MaxExpiresUnix;
                }
                if (!ok)
                    continue;

                return v;
            }
            return null;
        }

        /// <summary>剩余有效秒数；URL 里没有过期时间返回 null（未知，按原逻辑处理）。</summary>
        public static long? RemainingSeconds(string url)
        {
            long? exp = ExpiresUnix(url);
            if (!exp.HasValue)
                return null;
            return exp.Value - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        /// <summary>有效期是否够用：没有声明过期时间视为够用（保持原行为，不因为服务端没给参数就弃链）； 声明了但剩余不足 则不够用。</summary>
        public static bool HasAdequateLifetime(string url)
        {
            long? rem = RemainingSeconds(url);
            return !rem.HasValue || rem.Value >= ShortLifetimeSeconds;
        }

        private static bool Contains(string haystack, string needle)
        {
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
