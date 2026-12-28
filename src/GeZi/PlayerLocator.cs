// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.IO;
using Microsoft.Win32;
using GeZi.Providers;
using GeZi.Providers.Quark;
using GeZi.Providers.Uc;
using GeZi.Providers.Aliyun;
using GeZi.Providers.Xunlei;
using GeZi.Providers.Shared;
using GeZi.Providers.Qr;

using GeZi.Services;
namespace GeZi
{
    /// <summary>本机播放器探测（**只管 VLC**）。</summary>
    internal static class PlayerLocator
    {
        internal sealed class Player
        {
            public string Name;      // 显示名
            public string ExePath;   // 可执行文件完整路径
            public bool Recommended; // 保留字段（现在恒为 true，只探测 VLC）
        }

        // 2026-12-20：CanPlay 每任务问 VLC，FindVlc 扫注册表+各盘，上百行卡 UI；缓存首查，重装/重检→Invalidate 清。
        private static readonly object CacheGate = new object();
        private static bool _cached;
        private static Player _value;

        /// <summary>探测 VLC（结果缓存）。</summary>
        public static Player Find()
        {
            lock (CacheGate)
            {
                if (!_cached)
                {
                    _value = FindVlc();
                    _cached = true;
                }
                return _value;
            }
        }

        /// <summary>清掉缓存，下次 Find 重新探测（用户装了 VLC 之后点「重新检测」用）。</summary>
        public static void Invalidate()
        {
            lock (CacheGate)
            {
                _cached = false;
                _value = null;
            }
        }

        /// <summary>VLC —— 唯一支持的播放器：格式全，且以 FileShare.ReadWrite 打开文件。</summary>
        public static Player FindVlc()
        {
            string p = Probe("vlc.exe", "VideoLAN\\VLC\\vlc.exe",
                             "VideoLAN\\VLC\\vlc.exe");
            return p == null ? null : new Player { Name = "VLC", ExePath = p, Recommended = true };
        }

        /// <summary>三路探测：注册表 App Paths → 常见安装目录（含 32 位重定向）→ PATH。</summary>
        private static string Probe(string exeName, string relX64, string relX86)
        {
            // App Paths：安装登记，最可靠
            foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exeName,
                                         @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\" + exeName })
            {
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(root))
                    {
                        if (k == null) continue;
                        var v = k.GetValue(null) as string;
                        if (!string.IsNullOrEmpty(v) && File.Exists(v)) return v;
                    }
                }
                catch
                {
                    // 读不到（权限/缺键）试下一根；三路败→null，回退系统默认
                }
            }

            // 安装目录
            foreach (var baseDir in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     })
            {
                if (string.IsNullOrEmpty(baseDir)) continue;
                foreach (var rel in new[] { relX64, relX86 })
                {
                    if (string.IsNullOrEmpty(rel)) continue;
                    try
                    {
                        string p = Path.Combine(baseDir, rel);
                        if (File.Exists(p)) return p;
                    }
                    catch
                    {
                        // 不可访问则跳过，PATH 兜底
                    }
                }
            }

            // PATH：便携/解压版
            try
            {
                string pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var dir in pathVar.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    try
                    {
                        string p = Path.Combine(dir.Trim(), exeName);
                        if (File.Exists(p)) return p;
                    }
                    catch
                    {
                        // 失败则跳过，试下一目录
                    }
                }
            }
            catch
            {
                // 读不到→null，回退系统
            }

            return null;
        }
    }
}
