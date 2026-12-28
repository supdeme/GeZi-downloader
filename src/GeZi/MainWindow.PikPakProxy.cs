// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeZi.Core.Support;
using GeZi.Providers.PikPak;

namespace GeZi
{
    public partial class MainWindow
    {
        private static int _pikPakProxyProbeBusy;
        private static DateTime _pikPakProxyHintUtc = DateTime.MinValue;

        /// <summary>2026-12-26：PikPak 请求网络异常时探测一次并提示——代理规则把 mypikpak 走了直连，或代理未开启。</summary>
        private void AttachPikPakNetworkDiagnostics()
        {
            PikPakClient.NetworkFailed = msg => { _ = DiagnosePikPakNetworkAsync(msg); };
            PikPakClient.Diag = msg => LogDetail("[PikPak] " + msg);
        }

        /// <summary>打开 PikPak 登录入口时主动检测代理规则，检测到被直连就提示切全局模式。</summary>
        private void CheckPikPakProxyRuleOnLogin()
        {
            _ = CheckPikPakProxyRuleAsync();
        }

        private async Task CheckPikPakProxyRuleAsync()
        {
            try
            {
                if (DateTime.UtcNow - _pikPakProxyHintUtc < TimeSpan.FromSeconds(30))
                    return;
                if (Interlocked.Exchange(ref _pikPakProxyProbeBusy, 1) == 1)
                    return;
                try
                {
                    string rule = DetectClashPikPakRule();
                    if (rule == "proxy")
                        return;
                    bool proxyConfigured = IsSystemProxyConfigured();
                    if (!proxyConfigured)
                    {
                        _pikPakProxyHintUtc = DateTime.UtcNow;
                        string text = "未检测到系统代理。请打开代理软件（系统代理或 TUN），并把模式切到「全局」。";
                        LogDetail("PikPak 代理检测：" + text);
                        RunOnUi(() =>
                        {
                            try { ShowIslandNotice("PikPak：" + text); } catch { /* 灵动岛提示失败不影响检测 */ }
                            try { NotifyToast.Show("PikPak 代理提示", text, null); } catch { /* 软弹窗提示失败不影响检测 */ }
                        });
                        return;
                    }
                    if (rule == "direct")
                    {
                        _pikPakProxyHintUtc = DateTime.UtcNow;
                        string text = "检测到代理规则把 mypikpak.com 走了直连。请在代理软件里把模式切到「全局」，或在规则里让 mypikpak.com 走代理。";
                        LogDetail("PikPak 代理检测：" + text);
                        RunOnUi(() =>
                        {
                            try { ShowIslandNotice("PikPak：" + text); } catch { /* 灵动岛提示失败不影响检测 */ }
                            try { NotifyToast.Show("PikPak 代理提示", text, null); } catch { /* 软弹窗提示失败不影响检测 */ }
                        });
                        return;
                    }
                    // 规则未知（非 Clash 系）：检测代理出口 IP 是否在中国。
                    string country = await GetProxyExitCountryAsync().ConfigureAwait(false);
                    if (country == "CN")
                    {
                        _pikPakProxyHintUtc = DateTime.UtcNow;
                        string text = "代理出口在中国，PikPak 会认为在中国。请切换节点或把模式切到「全局」。";
                        LogDetail("PikPak 代理检测：" + text);
                        RunOnUi(() =>
                        {
                            try { ShowIslandNotice("PikPak：" + text); } catch { /* 灵动岛提示失败不影响检测 */ }
                            try { NotifyToast.Show("PikPak 代理提示", text, null); } catch { /* 软弹窗提示失败不影响检测 */ }
                        });
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _pikPakProxyProbeBusy, 0);
                }
            }
            catch
            {
                // 诊断失败不影响业务
            }
        }

        private async Task DiagnosePikPakNetworkAsync(string error)
        {
            // 节流：2 分钟内只提示一次，避免列表/校验连续失败刷屏。
            if (DateTime.UtcNow - _pikPakProxyHintUtc < TimeSpan.FromMinutes(2))
                return;
            if (Interlocked.Exchange(ref _pikPakProxyProbeBusy, 1) == 1)
                return;
            try
            {
                string rule = DetectClashPikPakRule();
                bool proxyConfigured = IsSystemProxyConfigured();
                string country = null;
                if (proxyConfigured)
                    country = await GetProxyExitCountryAsync().ConfigureAwait(false);
                string text;
                if (!proxyConfigured)
                    text = "未检测到可用的系统代理。请打开代理软件（系统代理或 TUN），并把模式切到「全局」。";
                else if (rule == "direct")
                    text = "检测到代理规则把 mypikpak.com 走了直连。请在代理软件里把模式切到「全局」，或在规则里让 mypikpak.com 走代理。";
                else if (country == "CN")
                    text = "代理出口在中国，PikPak 会认为在中国。请切换节点或把模式切到「全局」。";
                else
                    text = "可能是代理规则把 mypikpak.com 走了直连，或代理节点不可用。请在代理软件里把模式切到「全局」，或在规则里让 mypikpak.com 走代理。";
                _pikPakProxyHintUtc = DateTime.UtcNow;
                LogDetail("PikPak 网络诊断：" + text + "（原始错误：" + (error ?? "") + "）");
                RunOnUi(() =>
                {
                    try { ShowIslandNotice("PikPak 连接失败：" + text); } catch { /* 灵动岛提示失败不影响诊断 */ }
                    try { NotifyToast.Show("PikPak 连接失败", text, null); } catch { /* 软弹窗提示失败不影响诊断 */ }
                });
            }
            catch
            {
                // 诊断失败不影响业务
            }
            finally
            {
                Interlocked.Exchange(ref _pikPakProxyProbeBusy, 0);
            }
        }

        private static bool IsSystemProxyConfigured()
        {
            try
            {
                var sys = WebRequest.GetSystemWebProxy();
                if (sys == null)
                    return false;
                var probe = new Uri("https://user.mypikpak.com/v1/user/me");
                Uri p = sys.GetProxy(probe);
                return p != null && !string.Equals(p.Host, probe.Host, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>读 Clash/FlClash 运行时配置的 rules 段，判断 mypikpak 是否被直连：direct / proxy / unknown。</summary>
        private static string DetectClashPikPakRule()
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string[] candidates =
                {
                    Path.Combine(appData, @"com.follow\clash\config.yaml"),
                    Path.Combine(appData, @"io.github.clash-verge-rev.clash-verge-rev\clash-verge.yaml"),
                    Path.Combine(appData, @"clash-verge\clash-verge.yaml"),
                };
                string path = null;
                foreach (string c in candidates)
                {
                    if (File.Exists(c))
                    {
                        path = c;
                        break;
                    }
                }
                if (path == null)
                    return "unknown";
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                string mode = "";
                bool inRules = false;
                bool sawCnDirect = false;
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.StartsWith("mode:", StringComparison.OrdinalIgnoreCase))
                    {
                        mode = line.Substring(5).Trim().Trim('"', '\'').ToLowerInvariant();
                        continue;
                    }
                    if (line.StartsWith("rules:", StringComparison.OrdinalIgnoreCase))
                    {
                        inRules = true;
                        continue;
                    }
                    if (!inRules)
                        continue;
                    if (!line.StartsWith("- ", StringComparison.Ordinal))
                    {
                        if (line.Length == 0)
                            continue;
                        break;
                    }
                    string rule = line.Substring(2).Trim().Trim('"', '\'');
                    string[] parts = rule.Split(',');
                    if (parts.Length < 2)
                        continue;
                    string type = parts[0].Trim().ToUpperInvariant();
                    if (type == "MATCH")
                        break;
                    if (parts.Length < 3)
                        continue;
                    string target = parts[2].Trim();
                    if (type == "DOMAIN" || type == "DOMAIN-SUFFIX" || type == "DOMAIN-KEYWORD")
                    {
                        string host = parts[1].Trim().ToLowerInvariant();
                        if (host.Contains("mypikpak") || host.Contains("pikpak"))
                        {
                            bool direct = string.Equals(target, "DIRECT", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(target, "REJECT", StringComparison.OrdinalIgnoreCase);
                            return direct ? "direct" : "proxy";
                        }
                    }
                    if (type == "RULE-SET" || type == "GEOSITE")
                    {
                        string set = parts[1].Trim().ToLowerInvariant();
                        bool direct = string.Equals(target, "DIRECT", StringComparison.OrdinalIgnoreCase);
                        if (direct && (set == "cn" || set == "cn-ip" || set == "geosite-cn" || set == "cn-domain"))
                            sawCnDirect = true;
                    }
                }
                if (mode == "global")
                    return "proxy";
                if (mode == "direct")
                    return "direct";
                if (sawCnDirect)
                    return "direct";
                return "unknown";
            }
            catch
            {
                return "unknown";
            }
        }

        /// <summary>通过系统代理（强制走系统代理，不用 RouteProxy 开关）查出口 IP 国家；失败返回 null。</summary>
        private static async Task<string> GetProxyExitCountryAsync()
        {
            try
            {
                var sys = WebRequest.GetSystemWebProxy();
                if (sys == null)
                    return null;
                try { sys.Credentials = CredentialCache.DefaultCredentials; }
                catch { /* 某些代理实现不允许设置，忽略即可 */ }
                var handler = new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false };
                handler.Proxy = sys;
                handler.UseProxy = true;
                using (handler)
                using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) })
                {
                    var req = new HttpRequestMessage(HttpMethod.Get, "https://api.ipify.org?format=json");
                    req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
                    using (HttpResponseMessage resp = await http.SendAsync(req).ConfigureAwait(false))
                    {
                        if (!resp.IsSuccessStatusCode)
                            return null;
                        string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        string ip = ExtractJsonString(text, "ip");
                        if (string.IsNullOrEmpty(ip))
                            return null;
                        string[] geoUrls =
                        {
                            "https://api.ip.sb/geoip/" + Uri.EscapeDataString(ip),
                            "https://ipwho.is/" + Uri.EscapeDataString(ip),
                        };
                        foreach (string geoUrl in geoUrls)
                        {
                            try
                            {
                                var req2 = new HttpRequestMessage(HttpMethod.Get, geoUrl);
                                req2.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
                                using (HttpResponseMessage resp2 = await http.SendAsync(req2).ConfigureAwait(false))
                                {
                                    if (!resp2.IsSuccessStatusCode)
                                        continue;
                                    string text2 = await resp2.Content.ReadAsStringAsync().ConfigureAwait(false);
                                    string cc = ExtractJsonString(text2, "country_code");
                                    if (!string.IsNullOrEmpty(cc))
                                        return cc;
                                }
                            }
                            catch
                            {
                                // 换下一个国家查询接口
                            }
                        }
                        return null;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static string ExtractJsonString(string json, string key)
        {
            if (string.IsNullOrEmpty(json))
                return null;
            string pat = "\"" + key + "\"";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0)
                return null;
            int colon = json.IndexOf(':', i + pat.Length);
            if (colon < 0)
                return null;
            int q1 = json.IndexOf('"', colon + 1);
            if (q1 < 0)
                return null;
            int q2 = json.IndexOf('"', q1 + 1);
            if (q2 < 0)
                return null;
            return json.Substring(q1 + 1, q2 - q1 - 1);
        }
    }
}
