// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using GeZi.Core.Support;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Providers.Shared;

namespace GeZi.Providers.Qr
{
    /// <summary>扫码登录轮询阶段。移植自 Python Flet 版的做法： 每轮把"当前处于哪一步"上报给界面，用户能看到扫码/确认的实时反馈， 而不是干等 300 秒然后突然成功或失败。</summary>
    public enum QrLoginStage
    {
        /// <summary>等待用户扫码（接口返回 50004001 "Query result is empty"）。</summary>
        WaitingScan,
        /// <summary>已扫码，等待手机上点确认（接口开始返回非空结果但尚无 ticket）。</summary>
        ScannedWaitConfirm,
        /// <summary>二维码已失效，本轮会立刻结束，不再空转到超时。</summary>
        Expired,
        /// <summary>拿到 service_ticket，可以换取登录态了。</summary>
        GotTicket,
    }

    /// <summary>一次轮询的结果：阶段 + 原始 status + 原始 message（未识别时可原样展示，不吞信息）。</summary>
    public struct QrPollResult
    {
        public QrLoginStage Stage;
        public long Status;
        public string Message;
        public string Ticket;
    }

    /// <summary>夸克扫码登录：轮询 uop 接口换取登录 Cookie，不呼出内置浏览器。</summary>
    public class LoginQrService : IDisposable
    {
        private readonly HttpClient _http;

        public LoginQrService()
        {
            var handler = new HttpClientHandler
            {
                UseCookies = false,
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.None,
            };
            NetworkOptions.ApplyTo(handler);
            _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        }

        /// <summary>获取二维码 token 和扫码 URL（把 qrUrl 展示给用户或打开浏览器即可）。</summary>
        public async Task<(bool ok, string token, string qrUrl, string error)> GetQrCodeAsync()
        {
            try
            {
                string url = QuarkConstants.QrLoginGetToken + "?client_id=532&v=1.2&request_id=" + Guid.NewGuid().ToString("N");
                var res = await GetJsonAsync(url).ConfigureAwait(false);
                var members = AsDict(Get(AsDict(Get(AsDict(res), "data")), "members"));
                string token = AsString(Get(members, "token")) ?? "";
                if (AsLong(Get(AsDict(res), "status")) != 2000000 || string.IsNullOrEmpty(token))
                {
                    string msg = AsString(Get(AsDict(res), "message")) ?? "无 token";
                    return (false, "", "", "获取扫码登录二维码失败: " + msg);
                }
                string qrUrl = QuarkConstants.QrLoginScanBase
                    + "?token=" + Uri.EscapeDataString(token)
                    + "&client_id=532&ssb=weblogin&uc_param_str="
                    + "&uc_biz_str=S:custom|OPT:SAREA@0|OPT:IMMERSIVE@1|OPT:BACK_BTN_STYLE@0";
                return (true, token, qrUrl, "");
            }
            catch (Exception ex)
            {
                return (false, "", "", "扫码登录接口连接失败: " + ex.Message);
            }
        }

        /// <summary>带状态上报的轮询：每轮解析 status/message 并通过 回调， 让界面能显示"等待扫码 → 已扫码待确认 → 成功 / 已过期"的实时进度。</summary>
        public async Task<QrPollResult> PollForTicketWithStatusAsync(
            string token, int timeoutSeconds = 180,
            IProgress<QrPollResult> onState = null,
            CancellationToken cancel = default)
        {
            var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            long lastReported = long.MinValue;
            while (DateTime.UtcNow < deadline)
            {
                cancel.ThrowIfCancellationRequested();
                // 与官方网页版一致：2 秒一轮（官网 setInterval(..., 2e3)）。
                // 原来用 1200ms，比官网密 40%，除了多打请求没有任何收益。
                await Task.Delay(2000, cancel).ConfigureAwait(false);

                long status = -1;
                string message = null;
                string ticket = null;
                try
                {
                    // ⚠️ 必须带 client_id —— 2026-10-24 实测三轮 100% 复现：
                    string url = QuarkConstants.QrLoginGetTicket + "?token="
                        + Uri.EscapeDataString(token) + "&client_id=532&v=1.2";
                    var res = await GetJsonAsync(url).ConfigureAwait(false);
                    status = AsLong(Get(AsDict(res), "status"));
                    message = AsString(Get(AsDict(res), "message"));
                    var members = AsDict(Get(AsDict(Get(AsDict(res), "data")), "members"));
                    ticket = AsString(Get(members, "service_ticket")) ?? "";
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                    // 单次轮询失败继续，不打扰界面
                    continue;
                }

                // 1) 拿到 ticket → 扫码+确认都完成了
                if (!string.IsNullOrEmpty(ticket))
                {
                    var okRes = new QrPollResult
                    {
                        Stage = QrLoginStage.GotTicket, Status = status,
                        Message = message, Ticket = ticket,
                    };
                    Report(onState, okRes);
                    return okRes;
                }

                // 2) 明确失效 → 立即返回，让界面提示刷新
                if (status == QuarkConstants.QrStatusTokenNotFound
                    || status == QuarkConstants.QrStatusTokenExpired)
                {
                    var expRes = new QrPollResult
                    {
                        Stage = QrLoginStage.Expired, Status = status, Message = message,
                    };
                    Report(onState, expRes);
                    return expRes;
                }

                // 3) 未扫码 → 等待；4) 其它 status → 视作"已扫码待确认"（夸克会先返回一个非空 data
                //    但还没 ticket 的中间态），并把原始码带给界面，未识别也不隐瞒。
                var stage = status == QuarkConstants.QrStatusWaitingScan
                    ? QrLoginStage.WaitingScan
                    : QrLoginStage.ScannedWaitConfirm;

                // 同一状态不重复上报，避免界面闪烁刷新
                if (status != lastReported)
                {
                    lastReported = status;
                    Report(onState, new QrPollResult { Stage = stage, Status = status, Message = message });
                }
            }
            return new QrPollResult { Stage = QrLoginStage.Expired, Status = -1, Message = "超时" };
        }

        private static void Report(IProgress<QrPollResult> onState, QrPollResult r)
        {
            if (onState == null) return;
            try { onState.Report(r); } catch { /* 进度上报是旁路：UI 回调抛异常不能打断轮询；该状态的这次展示会丢，下一次状态变化仍会再报。 */ }
        }

        /// <summary>用 service_ticket 换取登录 Cookie（__pus / __puus）。</summary>
        public async Task<(bool ok, string cookie, string error)> ExchangeTicketAsync(string ticket)
        {
            // ---- 路径 1：OpenSSL 桥（正路） ----
            var viaBridge = await ExchangeViaBridgeAsync(ticket).ConfigureAwait(false);
            if (viaBridge.HasValue)
            {
                var r = viaBridge.Value;
                if (r.Ok) return (true, r.Cookie, "");
                // 桥可用但换失败 → 带上原因继续走回退，让错误信息更完整
                _bridgeFailure = r.Error + (string.IsNullOrEmpty(r.Detail) ? "" : "（" + r.Detail + "）");
            }
            else
            {
                // 2026-12-06（用户要求）：这里原来写「本机未找到可用的 Python」——
                _bridgeFailure = "OpenSSL 通道不可用（缺 libssl-3-x64.dll / libcrypto-3-x64.dll，"
                    + "或缺 VC++ 2015-2022 运行库）：" + OpenSslTls.ProbeError;
            }

            // ---- 路径 2：纯 .NET 回退 ----
            try
            {
                var jar = new CookieContainer { Capacity = 500, PerDomainCapacity = 200 };
                var handler = new HttpClientHandler
                {
                    CookieContainer = jar,
                    UseCookies = true,
                    AllowAutoRedirect = true,
                    AutomaticDecompression = DecompressionMethods.None,
                };
                NetworkOptions.ApplyTo(handler);
                using (handler)
                using (var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan })
                {
                    // 收集每一步的失败原因，最终拼进错误信息 —— 不再笼统报"发送请求时出错"。
                    var problems = new List<string>();
                    string stQ = Uri.EscapeDataString(ticket);

                    // 把它放第一位，是因为下面 1b 的 pan.quark.cn 在 .NET 栈**必然失败**。
                    try
                    {
                        await GetRawAsync(http, QuarkConstants.CasLoginUrl + "?st=" + stQ + "&lw=scan",
                            new Dictionary<string, string>
                            {
                                { "Origin", "https://pan.quark.cn" },
                                { "Accept", "text/html,application/xhtml+xml,*/*;q=0.8" },
                            }, 20).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        problems.Add("uop.quark.cn/cas/login 失败: " + RootMessage(ex));
                    }

                    // 1b) 官方主入口。.NET 下会因 TLS 指纹被 RST，失败**不算错**。
                    try
                    {
                        await GetRawAsync(http, QuarkConstants.AccountUrl + "?st=" + stQ + "&lw=scan",
                            new Dictionary<string, string>
                            {
                                { "Origin", "https://pan.quark.cn" },
                                { "Accept", "text/html,application/xhtml+xml,*/*;q=0.8" },
                            }, 20).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        // 只记录，不返回 —— 关键 Cookie 可能已由 1a 那步拿到，
                        // 且后续 enrich 仍有机会补全。
                        problems.Add("pan.quark.cn 激活登录态失败（该域在本机 .NET 栈不可达，属已知限制）: " + RootMessage(ex));
                    }

                    // 2) 补全网盘/下载接口所需 Cookie（__puus 等）
                    string[] enrich =
                    {
                        "https://pan.quark.cn/list",
                        "https://drive-pc.quark.cn/1/clouddrive/file/sort?pr=ucpro&fr=pc&uc_param_str=&pdir_fid=0&_page=1&_size=50&_fetch_total=1&_sort=file_type:asc,updated_at:desc",
                        "https://drive.quark.cn/1/clouddrive/member?pr=ucpro&fr=pc&uc_param_str=&fetch_subscribe=true",
                    };
                    foreach (var u in enrich)
                    {
                        try
                        {
                            await GetRawAsync(http, u, new Dictionary<string, string>
                            {
                                { "User-Agent", QuarkConstants.DlUa },
                                { "Origin", "https://pan.quark.cn" },
                            }, 20).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            problems.Add(new Uri(u).Host + " 失败: " + RootMessage(ex));
                        }
                    }

                    // 3) 汇总所有 *.quark.cn 域的 Cookie
                    var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    string[] domains =
                    {
                        "https://pan.quark.cn", "https://drive-pc.quark.cn", "https://drive.quark.cn",
                        "https://uop.quark.cn", "https://su.quark.cn",
                    };
                    foreach (var d in domains)
                    {
                        try
                        {
                            foreach (Cookie c in jar.GetCookies(new Uri(d)))
                                dict[c.Name] = c.Value;
                        }
                        catch { /* 这几个域名是写死的，GetCookies 正常只返回子集；这里兜 URI/容器异常，跳过该域不影响 __puus 判据。 */ }
                    }
                    string cookie = JoinCookies(dict);

                    // 4) 判定是否拿到了关键登录 Cookie（`__puus`）。
                    // 的信号**，所以不能靠猜 —— 判据必须保守，否则会把失败伪装成成功。
                    if (dict.ContainsKey(QuarkConstants.LoginCookieKey))
                        return (true, cookie, "");

                    // 纯 .NET 回退也失败。把"为什么正路没走通"讲清楚 —— 用户最需要知道的是
                    // "缺什么、怎么办"，而不是一句笼统的"未取回关键登录态"。
                    string detail = problems.Count > 0 ? ("；明细: " + string.Join(" | ", problems)) : "";
                    return (false, cookie, BuildExchangeFailureMessage(detail));
                }
            }
            catch (Exception ex)
            {
                return (false, "", BuildExchangeFailureMessage("；异常: " + RootMessage(ex)));
            }
        }

        // 上一次 OpenSSL 桥的失败原因（通道不可用时也会填）。用于拼装最终错误文案。
        private string _bridgeFailure;

        /// <summary>调用 OpenSSL 桥换 Cookie。</summary>
        private static Task<PanAccountBridge.ExchangeOutcome?> ExchangeViaBridgeAsync(string ticket)
        {
            // 探测 + 进程调用都是阻塞式的，放到线程池跑，避免卡住 UI。
            return Task.Run<PanAccountBridge.ExchangeOutcome?>(() =>
            {
                try
                {
                    return PanAccountBridge.Exchange(ticket);
                }
                catch (Exception ex)
                {
                    return new PanAccountBridge.ExchangeOutcome
                    {
                        Ok = false,
                        Error = "OpenSSL 桥调用异常: " + ex.Message,
                    };
                }
            });
        }

        /// <summary>拼装"两条路都失败"时的用户可读错误信息。</summary>
        private string BuildExchangeFailureMessage(string netDetail)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("扫码登录未能取回登录态");
            if (!string.IsNullOrEmpty(_bridgeFailure))
                sb.Append("；OpenSSL 通道: ").Append(_bridgeFailure);
            sb.Append("；.NET 通道: 未取回 ")
              .Append(QuarkConstants.LoginCookieKey).Append(netDetail)
              .Append("。可到「登录」页用「导入并登录」手动粘贴 Cookie。");
            return sb.ToString();
        }

        /// <summary>取最内层异常的消息 —— 外层往往只是"发送请求时出错"，真正原因在里面。</summary>
        private static string RootMessage(Exception ex)
        {
            var e = ex;
            int guard = 0;
            while (e.InnerException != null && guard++ < 8)
                e = e.InnerException;
            return e.GetType().Name + ": " + e.Message;
        }

        // ---------------- 工具 ----------------

        private async Task<object> GetJsonAsync(string url)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", QuarkConstants.ApiUa);
                req.Headers.TryAddWithoutValidation("Referer", QuarkConstants.Referer);
                req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                req.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                using (var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false))
                {
                    string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Deserialize(raw);
                }
            }
        }

        private static async Task GetRawAsync(HttpClient http, string url, Dictionary<string, string> headers, int timeoutSeconds)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                if (!headers.ContainsKey("User-Agent")) headers["User-Agent"] = QuarkConstants.ApiUa;
                if (!headers.ContainsKey("Referer")) headers["Referer"] = QuarkConstants.Referer;
                if (!headers.ContainsKey("Accept")) headers["Accept"] = "application/json, text/plain, */*";
                if (!headers.ContainsKey("Accept-Language")) headers["Accept-Language"] = "zh-CN,zh;q=0.9";
                foreach (var kv in headers)
                    req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds)))
                using (var resp = await http.SendAsync(req, cts.Token).ConfigureAwait(false))
                {
                    await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }
            }
        }

        private static object Deserialize(string json)
            => new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);

        private static Dictionary<string, object> AsDict(object o) => o as Dictionary<string, object>;

        private static object Get(Dictionary<string, object> d, string key)
        {
            if (d != null && d.TryGetValue(key, out var v))
                return v;
            return null;
        }

        private static string AsString(object o) => o as string;

        private static long AsLong(object o)
        {
            if (o is long) return (long)o;
            if (o is int) return (int)o;
            if (o is double) return (long)(double)o;
            if (o is decimal) return (long)(decimal)o;
            if (o is string s) { long v; return long.TryParse(s, out v) ? v : 0; }
            return 0;
        }

        private static string JoinCookies(Dictionary<string, string> d)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in d)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(kv.Key).Append('=').Append(kv.Value);
            }
            return sb.ToString();
        }

        public void Dispose() => _http.Dispose();
    }
}
