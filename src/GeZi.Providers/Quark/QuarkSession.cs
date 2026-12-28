// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;
using GeZi.Providers.Uc;

namespace GeZi.Providers.Quark
{
    /// <summary>出站请求的会话层：统一请求头指纹、Cookie 载体、节流节奏和连接复用。</summary>
    public sealed class QuarkSession : IDisposable
    {
        private readonly HttpClient _http;
        private readonly HttpClientHandler _handler;
        private readonly CookieContainer _jar;
        private readonly SemaphoreSlim _gate;

        // 令牌桶：容量 BurstCapacity，按 MinIntervalMs 的速率补充。
        private double _tokens;
        private DateTime _lastRefillAt = DateTime.MinValue;
        private readonly object _throttleLock = new object();
        private readonly Random _throttleRng = new Random(Guid.NewGuid().GetHashCode());

        /// <summary>两次请求之间的最小间隔（毫秒）。</summary>
        public int MinIntervalMs { get; set; } = 260;

        /// <summary>突发容量：桶满时最多允许多少个请求连发而不等待。</summary>
        public int BurstCapacity { get; set; } = 8;

        public HttpClient Http => _http;

        /// <summary>这个会话服务的网盘。</summary>
        public PanKind Kind { get; private set; }

        /// <summary>诊断出口：重试与长时间节流（由上层挂到日志面板，只进 GeZi.log 与诊断包）。</summary>
        public static Action<string> DiagSink { get; set; }

        private void Diag(string msg)
        {
            try
            {
                Action<string> sink = DiagSink;
                if (sink != null)
                    sink("[网络] " + (Kind == PanKind.Uc ? "UC " : "夸克 ") + msg);
            }
            catch
            {
                // 诊断通道坏了不能影响请求
            }
        }

        public QuarkSession(string cookie = null, DecompressionMethods decompression = DecompressionMethods.None)
            : this(cookie, decompression, PanKind.Quark)
        {
        }

        public QuarkSession(string cookie, DecompressionMethods decompression, PanKind kind)
        {
            Kind = kind;
            _jar = new CookieContainer { Capacity = 500, PerDomainCapacity = 200 };
            if (!string.IsNullOrEmpty(cookie))
                SeedCookies(cookie);

            _handler = new HttpClientHandler
            {
                UseCookies = true,
                CookieContainer = _jar,
                AllowAutoRedirect = true,
                AutomaticDecompression = decompression,
                // 复用连接：保持 TCP/TLS 会话，减少重复握手
                MaxConnectionsPerServer = 128,
            };
            // 2) 本机代理软件常把请求劫持到 127.0.0.1，导致夸克接口失败；
            NetworkOptions.ApplyTo(_handler);
            _http = new HttpClient(_handler) { Timeout = Timeout.InfiniteTimeSpan };
            _gate = new SemaphoreSlim(1, 1);
        }

        // ---------------- Cookie ----------------

        // 夸克与 UC 的 Cookie 域互不重叠：夸克登录态在 .quark.cn，
        // UC 登录态在 .uc.cn（两者用同一个 Cookie 名 __puus，但值不同、不能混用）。
        private static readonly string[] QuarkCookieDomains =
        {
            "https://pan.quark.cn", "https://drive-pc.quark.cn", "https://drive-m.quark.cn",
            "https://drive.quark.cn", "https://drive-h.quark.cn", "https://uop.quark.cn",
            "https://su.quark.cn", "https://quark.cn",
        };

        private static readonly string[] UcCookieDomains =
        {
            // 网页前端
            "https://drive.uc.cn", "https://fast.uc.cn", "https://pc.uc.cn",
            "https://uc.cn", "https://www.uc.cn",
            // API 主机（实测：UC 的业务接口在 pc-api.uc.cn 上）
            "https://pc-api.uc.cn",
        };

        /// <summary>当前网盘对应的 Cookie 域集合。</summary>
        private string[] CookieDomains
        {
            get { return Kind == PanKind.Uc ? UcCookieDomains : QuarkCookieDomains; }
        }

        /// <summary>写入 Cookie 时用的域后缀。</summary>
        private string CookieDomainSuffix
        {
            get { return Kind == PanKind.Uc ? ".uc.cn" : ".quark.cn"; }
        }

        public static Dictionary<string, string> ParseCookies(string s)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(s))
                return d;
            foreach (var part in s.Split(';'))
            {
                var p = part.Trim();
                if (p.Length == 0)
                    continue;
                int eq = p.IndexOf('=');
                if (eq <= 0)
                    continue;
                var k = p.Substring(0, eq).Trim();
                var v = p.Substring(eq + 1).Trim();
                if (k.Length > 0)
                    d[k] = v;
            }
            return d;
        }

        public void SeedCookies(string cookie)
        {
            foreach (var kv in ParseCookies(cookie))
            {
                try
                {
                    _jar.Add(new Cookie(kv.Key, kv.Value, "/", CookieDomainSuffix));
                }
                catch
                {
                    // 单个 Cookie 格式异常不影响整体
                }
            }
        }

        /// <summary>读取指定名字的 Cookie 值（在当前网盘的 Cookie 域里找）。</summary>
        public string GetCookieValue(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            foreach (var d in CookieDomains)
            {
                CookieCollection cookies;
                try
                {
                    cookies = _jar.GetCookies(new Uri(d));
                }
                catch
                {
                    continue;
                }
                foreach (Cookie c in cookies)
                {
                    if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                        return c.Value;
                }
            }
            return null;
        }


        /// <summary>覆盖写入单个 Cookie（同名同域直接替换，没有则新增）。</summary>
        public void SetCookie(string name, string value)
        {
            if (string.IsNullOrEmpty(name))
                return;
            try
            {
                _jar.Add(new Cookie(name, value ?? "", "/", CookieDomainSuffix));
            }
            catch
            {
                // 值里含非法字符时忽略，不影响已有会话
            }
        }

        /// <summary>按域汇总 Cookie，后者覆盖前者，得到可下发给接口的整串。</summary>
        public string BuildCookieString()
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in CookieDomains)
            {
                CookieCollection cookies;
                try
                {
                    cookies = _jar.GetCookies(new Uri(d));
                }
                catch
                {
                    continue;
                }
                foreach (Cookie c in cookies)
                    dict[c.Name] = c.Value;
            }
            var sb = new StringBuilder();
            foreach (var kv in dict)
            {
                if (sb.Length > 0)
                    sb.Append("; ");
                sb.Append(kv.Key).Append('=').Append(kv.Value);
            }
            return sb.ToString();
        }

        // ---------------- 请求头指纹 ----------------

        /// <summary>构造一套完整、自洽的浏览器标准请求头。</summary>
        public static void ApplyHeaders(HttpRequestMessage req, string url, bool api = true)
        {
            var ua = api ? QuarkConstants.ApiUa : QuarkConstants.DlUa;
            Set(req, "User-Agent", ua);
            Set(req, "Accept", api
                ? "application/json, text/plain, */*"
                : "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
            Set(req, "Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");
            Set(req, "Referer", QuarkConstants.Referer);
            Set(req, "Origin", "https://pan.quark.cn");
            Set(req, "Cache-Control", "no-cache");
            Set(req, "Pragma", "no-cache");
            Set(req, "DNT", "1");
            Set(req, "Connection", "keep-alive");

            // Sec-Fetch-* 是现代浏览器必发的一组头，缺失是明显的非浏览器特征
            bool sameOrigin = url != null && url.IndexOf("pan.quark.cn", StringComparison.OrdinalIgnoreCase) >= 0;
            Set(req, "Sec-Fetch-Dest", api ? "empty" : "document");
            Set(req, "Sec-Fetch-Mode", api ? "cors" : "navigate");
            Set(req, "Sec-Fetch-Site", sameOrigin ? "same-origin" : "same-site");
        }

        /// <summary>按 注入对应网盘的请求头。</summary>
        public void ApplyHeadersForKind(HttpRequestMessage req, string url, bool api = true)
        {
            var p = PanClientProfile.For(Kind);
            bool webDomain = IsUcWebDomain(url);
            Set(req, "User-Agent", UcUa(url, api, p));
            Set(req, "Accept", api
                ? "application/json, text/plain, */*"
                : "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
            Set(req, "Referer", p.Referer);
            Set(req, "Origin", p.Origin);
            Set(req, "DNT", "1");
            Set(req, "Connection", "keep-alive");

            foreach (var kv in p.CommonHeaders)
            {
                if (p.ForbiddenHeaders.Contains(kv.Key)) continue;
                // 网页域账号接口用普通 Chrome UA，不能同时带 UC 客户端的 Sec-Ch-Ua：
                // 两者对不上反而更像伪造。这条接口按 UA 分身份（见 WebUa 的注释）。
                if (webDomain && kv.Key.Equals("Sec-Ch-Ua", StringComparison.OrdinalIgnoreCase)) continue;
                Set(req, kv.Key, kv.Value);
            }
        }

        /// <summary>UC 的网页域（drive.uc.cn）账号接口，走的是另一套网页身份。</summary>
        private static bool IsUcWebDomain(string url)
        {
            return url != null && url.IndexOf("drive.uc.cn", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>UC 的两个域认不同的 UA：pc-api.uc.cn 只认客户端 UA， drive.uc.cn 的 account/info 只认网页 UA（见 ）。</summary>
        private string UcUa(string url, bool api, PanClientProfile.Profile p)
        {
            if (Kind != PanKind.Uc)
                return api ? p.ApiUserAgent : p.DownloadUserAgent;
            if (!api)
                return p.DownloadUserAgent;
            if (url != null && url.IndexOf("drive.uc.cn", StringComparison.OrdinalIgnoreCase) >= 0)
                return UcConstants.WebUa;   // 网页域的 account/info 按 UA 分身份，单独处理
            return p.ApiUserAgent;
        }

        /// <summary>按 生成字典形式的完整请求头，供自建 OpenSSL 通道使用。</summary>
        /// <remarks>
        /// 必须与 <see cref="ApplyHeadersForKind"/> 取同一套值：UC 的 <c>pc-api.uc.cn</c>
        /// 与 <c>pan.quark.cn</c> 一样按 TLS ClientHello 指纹过滤，只能走 OpenSSL 通道；
        /// 两条通道的头不一致，就等于给 WAF 送了两个不同的指纹。
        /// </remarks>
        public Dictionary<string, string> BuildHeadersForKind(string url, bool api = true)
        {
            var p = PanClientProfile.For(Kind);
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "User-Agent", UcUa(url, api, p) },
                { "Accept", api
                    ? "application/json, text/plain, */*"
                    : "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8" },
                { "Referer", p.Referer },
                { "Origin", p.Origin },
                { "DNT", "1" },
                // 每条请求各开一条 TLS 连接，必须显式 close，否则对端会等 Content-Length。
                { "Connection", "close" },
                { "Cookie", BuildCookieString() },
            };
            PanClientProfile.ApplyHeaders(Kind, d);
            // 网页域账号接口用普通 Chrome UA，不能同时带 UC 客户端的 Sec-Ch-Ua。
            if (IsUcWebDomain(url)) d.Remove("Sec-Ch-Ua");
            return d;
        }

        private static void Set(HttpRequestMessage req, string name, string value)
        {
            if (string.IsNullOrEmpty(value))
                return;
            req.Headers.TryAddWithoutValidation(name, value);
        }

        // ---------------- 节流 ----------------

        /// <summary>请求前的节流等待：令牌桶。</summary>
        public async Task ThrottleAsync(CancellationToken cancel = default)
        {
            int wait;
            lock (_throttleLock)
            {
                var now = DateTime.UtcNow;
                int interval = MinIntervalMs > 0 ? MinIntervalMs : 1;

                if (_lastRefillAt == DateTime.MinValue)
                {
                    // 首次调用：桶直接给满，避免启动时先白等一个间隔
                    _tokens = BurstCapacity;
                    _lastRefillAt = now;
                }
                else
                {
                    var elapsed = (now - _lastRefillAt).TotalMilliseconds;
                    if (elapsed > 0)
                    {
                        // 每秒补充 1000/interval 个令牌
                        _tokens = Math.Min(BurstCapacity, _tokens + elapsed / interval);
                        _lastRefillAt = now;
                    }
                }

                // 允许透支为负：负数代表「已预约但还没轮到」，绝对值就是排队位次
                _tokens -= 1.0;
                if (_tokens >= 0)
                {
                    wait = 0;
                }
                else
                {
                    // 1 个令牌 = interval 毫秒；再乘抖动，避免固定节奏
                    var jitter = 0.85 + 0.3 * _throttleRng.NextDouble();
                    wait = (int)Math.Ceiling(-_tokens * interval * jitter);
                }
            }
            if (wait > 1000)
            {
                // 只有「明显排队」才记：正常 paced 请求是几十毫秒，记下来只会淹掉日志。
                Diag("请求排队 " + wait + "ms（本地节流，说明并发已把令牌桶打空）");
            }

            if (wait > 0)
                await Task.Delay(wait, cancel).ConfigureAwait(false);
        }

        /// <summary>带指数退避的请求执行。遇到可重试状态码（5xx / 408 / 429）时退避重试， 退避时间带随机抖动，避免所有分片同一时刻重试形成尖峰。</summary>
        public async Task<HttpResponseMessage> SendWithRetryAsync(
            Func<HttpRequestMessage> requestFactory, int maxAttempts = 3,
            CancellationToken cancel = default, Action<int> onRetry = null)
        {
            Exception last = null;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                await ThrottleAsync(cancel).ConfigureAwait(false);

                HttpRequestMessage req = null;
                HttpResponseMessage resp = null;
                try
                {
                    req = requestFactory();
                    resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancel)
                                    .ConfigureAwait(false);

                    if (IsRetryableStatus((int)resp.StatusCode) && attempt < maxAttempts - 1)
                    {
                        onRetry?.Invoke((int)resp.StatusCode);
                        Diag("HTTP " + (int)resp.StatusCode + "，第 " + (attempt + 1) + "/"
                            + maxAttempts + " 次失败，退避后重试 " + SafeHostOf(req));
                        resp.Dispose();
                        req.Dispose();
                        await BackoffAsync(attempt, cancel).ConfigureAwait(false);
                        continue;
                    }
                    return resp;
                }
                catch (OperationCanceledException)
                {
                    resp?.Dispose();
                    req?.Dispose();
                    throw;
                }
                catch (Exception ex)
                {
                    last = ex;
                    resp?.Dispose();
                    req?.Dispose();
                    if (attempt < maxAttempts - 1)
                    {
                        await BackoffAsync(attempt, cancel).ConfigureAwait(false);
                        continue;
                    }
                }
            }
            throw new HttpRequestException("请求失败(已重试 " + maxAttempts + " 次): " + (last?.Message ?? "未知错误"), last);
        }

        /// <summary>非 HttpClient 通道（UC 的自建 OpenSSL 桥）的等价重试。</summary>
        public async Task<T> SendWithRetryAsync<T>(Func<CancellationToken, Task<T>> send,
            Func<T, int> statusOf, int maxAttempts = 3, CancellationToken cancel = default,
            Action<int> onRetry = null)
        {
            Exception last = null;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                await ThrottleAsync(cancel).ConfigureAwait(false);

                try
                {
                    T result = await send(cancel).ConfigureAwait(false);
                    int status = statusOf(result);
                    if ((status <= 0 || IsRetryableStatus(status)) && attempt < maxAttempts - 1)
                    {
                        onRetry?.Invoke(status);
                        Diag((status <= 0 ? "连接层没拿到响应" : ("HTTP " + status))
                            + "，第 " + (attempt + 1) + "/" + maxAttempts + " 次失败，退避后重试");
                        await BackoffAsync(attempt, cancel).ConfigureAwait(false);
                        continue;
                    }
                    return result;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    last = ex;
                    if (attempt < maxAttempts - 1)
                    {
                        await BackoffAsync(attempt, cancel).ConfigureAwait(false);
                        continue;
                    }
                }
            }
            throw new HttpRequestException("请求失败(已重试 " + maxAttempts + " 次): " + (last?.Message ?? "未知错误"), last);
        }

        /// <summary>只保留 host+path：查询串里可能有 stoken/pwd_id，不能进日志。</summary>
        private static string SafeHostOf(HttpRequestMessage req)
        {
            try
            {
                Uri uri = req != null ? req.RequestUri : null;
                return uri == null ? "" : (uri.Host + uri.AbsolutePath);
            }
            catch
            {
                return "";
            }
        }

        private static bool IsRetryableStatus(int code)
            => code == 408 || code == 429 || (code >= 500 && code < 600);

        /// <summary>指数退避 + 随机抖动：0.6s, 1.4s, 3.0s ...（带 ±40% 抖动）</summary>
        private static async Task BackoffAsync(int attempt, CancellationToken cancel)
        {
            double baseMs = 600 * Math.Pow(2.2, attempt);
            double jitter = 0.6 + 0.8 * new Random(Guid.NewGuid().GetHashCode()).NextDouble();
            int ms = (int)Math.Min(baseMs * jitter, 15000);
            await Task.Delay(ms, cancel).ConfigureAwait(false);
        }

        public void Dispose()
        {
            _http?.Dispose();
            _handler?.Dispose();
            _gate?.Dispose();
        }
    }
}
