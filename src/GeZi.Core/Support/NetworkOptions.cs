// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Net;

namespace GeZi.Core.Support
{
    /// <summary>出站连接的网络开关（进程级，静态）。</summary>
    public static class NetworkOptions
    {
        private static volatile bool _useSystemProxy;

        /// <summary>是否跟随 Windows 系统代理（WinINET 设置，含 PAC 脚本）。默认关 = 直连。</summary>
        public static bool UseSystemProxy
        {
            get { return _useSystemProxy; }
            set
            {
                _useSystemProxy = value;
                ApplyGlobal();
            }
        }

        /// <summary>2026-12-26：PikPak 服务器在境外，直连不通——PikPak 域名始终走系统代理，不受「跟随 Windows 系统代理」开关影响。</summary>
        public static bool IsPikPakHost(Uri uri)
        {
            if (uri == null)
                return false;
            string h = (uri.Host ?? "").ToLowerInvariant();
            return h == "mypikpak.com" || h.EndsWith(".mypikpak.com", StringComparison.Ordinal)
                || h == "pikpak.com" || h.EndsWith(".pikpak.com", StringComparison.Ordinal);
        }

        /// <summary>显式直连用的代理对象： 恒 true，等价于"不走代理"。</summary>
        private sealed class DirectProxy : IWebProxy
        {
            public static readonly DirectProxy Instance = new DirectProxy();

            public ICredentials Credentials { get; set; }

            public Uri GetProxy(Uri destination)
            {
                return destination;
            }

            public bool IsBypassed(Uri host)
            {
                return true;
            }
        }

        /// <summary>按目标域名决定路由：PikPak 域名始终走系统代理；其他域名跟随 UseSystemProxy 开关（默认直连）。</summary>
        private sealed class RouteProxy : IWebProxy
        {
            private readonly IWebProxy _system;

            public RouteProxy(IWebProxy system)
            {
                _system = system;
            }

            public ICredentials Credentials { get; set; }

            public Uri GetProxy(Uri destination)
            {
                if (_system == null)
                    return destination;
                if (IsPikPakHost(destination) || _useSystemProxy)
                    return _system.GetProxy(destination);
                return destination;
            }

            public bool IsBypassed(Uri host)
            {
                if (_system == null)
                    return true;
                if (IsPikPakHost(host) || _useSystemProxy)
                    return _system.IsBypassed(host);
                return true;
            }
        }

        /// <summary>取 Windows 系统代理（含 PAC）；取不到返回 null（直连）。</summary>
        private static IWebProxy GetSystemProxy()
        {
            try
            {
                var proxy = WebRequest.GetSystemWebProxy();
                if (proxy == null)
                    return null;

                // 系统代理可能要身份验证（企业环境常见）。DefaultCredentials 会在
                // 需要时带上当前 Windows 凭据，不需要时也不会有副作用。
                try { proxy.Credentials = CredentialCache.DefaultCredentials; }
                catch { /* 某些代理实现不允许设置，忽略即可 */ }

                return proxy;
            }
            catch
            {
                // 取系统代理失败 → 退回直连，绝不让设置项把程序变成不可用。
                return null;
            }
        }

        /// <summary>按当前开关解析出应使用的代理对象（PikPak 域名始终走系统代理）。</summary>
        private static IWebProxy ResolveProxy()
        {
            return new RouteProxy(GetSystemProxy());
        }

        /// <summary>把当前开关应用到**进程级**默认代理（）。</summary>
        public static void ApplyGlobal()
        {
            try
            {
                WebRequest.DefaultWebProxy = ResolveProxy();
            }
            catch
            {
                // 绝不让代理配置把程序变成不可用。
                try { WebRequest.DefaultWebProxy = DirectProxy.Instance; } catch { }
            }
        }

        /// <summary>按当前开关给 配置代理。</summary>
        public static void ApplyTo(HttpWebRequest request)
        {
            if (request == null)
                return;

            try
            {
                request.Proxy = ResolveProxy();
            }
            catch
            {
                // 绝不让代理配置把下载变成不可用。
                try { request.Proxy = DirectProxy.Instance; } catch { }
            }
        }

        /// <summary>2026-12-26：天翼 COOKIE_LOGIN_USER 绑定登录出口 IP；内嵌登录窗口禁了 IPv6（--disable-ipv6），
        /// API 直连若走 IPv6 会 check ip error。给该主机的 ServicePoint 绑 IPv4 本地地址，让 .NET 只连 IPv4。</summary>
        public static void ForceIPv4For(string host)
        {
            if (string.IsNullOrEmpty(host))
                return;
            try
            {
                ServicePoint sp = ServicePointManager.FindServicePoint(new Uri("https://" + host));
                sp.BindIPEndPointDelegate = (servicePoint, remoteEndPoint, retryCount) =>
                {
                    if (remoteEndPoint != null
                        && remoteEndPoint.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        return new IPEndPoint(IPAddress.Any, 0);
                    throw new System.Net.Sockets.SocketException(
                        (int)System.Net.Sockets.SocketError.AddressFamilyNotSupported);
                };
            }
            catch
            {
                // 绑定失败退回系统默认解析，不影响请求本身。
            }
        }

        /// <summary>按当前开关给 handler 配置代理（PikPak 域名始终走系统代理，其他域名跟随开关）。</summary>
        public static void ApplyTo(System.Net.Http.HttpClientHandler handler)
        {
            if (handler == null)
                return;

            try
            {
                var system = GetSystemProxy();
                if (system == null)
                {
                    handler.Proxy = null;
                    handler.UseProxy = false;
                    return;
                }

                handler.Proxy = new RouteProxy(system);
                handler.UseProxy = true;
            }
            catch
            {
                // 取系统代理失败 → 退回直连，绝不让设置项把程序变成不可用。
                handler.Proxy = null;
                handler.UseProxy = false;
            }
        }
    }
}
