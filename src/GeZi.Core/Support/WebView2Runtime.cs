// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Globalization;
using Microsoft.Win32;

namespace GeZi.Core.Support
{
    /// <summary>WebView2 运行时（Evergreen）检测。</summary>
    public static class WebView2Runtime
    {
        /// <summary>WebView2 Runtime 的固定产品 GUID（微软文档给定，不要改）。</summary>
        private const string ClientGuid = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

        /// <summary>官方在线安装器（Bootstrapper，约 2 MB）。</summary>
        public const string BootstrapperUrl =
            "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

        /// <summary>面向普通用户的下载页（安装器失效时给这个）。</summary>
        public const string ConsumerDownloadUrl =
            "https://developer.microsoft.com/microsoft-edge/webview2/consumer/";

        /// <summary>是否已安装可用的 WebView2 运行时。</summary>
        public static bool IsInstalled
        {
            get
            {
                string v = GetVersion();
                return !string.IsNullOrEmpty(v) && v != "0.0.0.0";
            }
        }

        /// <summary>取运行时版本号；未安装返回空串。</summary>
        public static string GetVersion()
        {
            // 64 位系统上 per-machine 安装写在 WOW6432Node 下
            string[] paths =
            {
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + ClientGuid,
                @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + ClientGuid,
            };

            RegistryHive[] hives = { RegistryHive.LocalMachine, RegistryHive.CurrentUser };

            foreach (var hive in hives)
            {
                foreach (var sub in paths)
                {
                    string v = TryReadPv(hive, sub);
                    if (!string.IsNullOrEmpty(v) && v != "0.0.0.0")
                        return v;
                }
            }
            return "";
        }

        private static string TryReadPv(RegistryHive hive, string subKey)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default))
                using (var key = baseKey.OpenSubKey(subKey, writable: false))
                {
                    if (key == null)
                        return null;
                    var val = key.GetValue("pv") as string;
                    return val == null ? null : val.Trim();
                }
            }
            catch
            {
                // 注册表被策略限制、权限不足等：当作读不到
                return null;
            }
        }

        /// <summary>给用户看的一句话状态说明（设置页直接展示）。</summary>
        public static string DescribeStatus()
        {
            string v = GetVersion();
            if (string.IsNullOrEmpty(v) || v == "0.0.0.0")
            {
                return "未检测到 WebView2 运行时 —— 内嵌登录不可用，"
                     + "但仍可手动粘贴 Cookie（下方输入框）。";
            }
            return "WebView2 运行时已就绪（" + v + "），可使用内嵌登录。";
        }

        /// <summary>版本字符串是否可解析为有效版本（自测用；也用于判断异常返回值）。</summary>
        public static bool IsValidVersionString(string v)
        {
            if (string.IsNullOrWhiteSpace(v))
                return false;
            Version parsed;
            return Version.TryParse(v.Trim(), out parsed);
        }

        /// <summary>把版本串规范化成可比较的 Version；失败返回 null。</summary>
        public static Version ParseVersion(string v)
        {
            if (string.IsNullOrWhiteSpace(v))
                return null;
            Version parsed;
            if (!Version.TryParse(v.Trim(), out parsed))
                return null;
            return parsed;
        }

        /// <summary>格式化版本用于展示（解析失败时原样返回）。</summary>
        public static string FormatVersion(string v)
        {
            var parsed = ParseVersion(v);
            if (parsed == null)
                return string.IsNullOrWhiteSpace(v) ? "(未知)" : v.Trim();
            return parsed.ToString();
        }

        /// <summary>生成一份"临时、隔离"的 WebView2 用户数据目录路径。</summary>
        /// <param name="profileKey">固定 profile 名（如 "aliyun"）。</param>
        public static string CreateIsolatedDataFolder(string profileKey = null)
        {
            string suffix;
            if (string.IsNullOrWhiteSpace(profileKey))
            {
                suffix = "profile-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            }
            else
            {
                // 只保留字母数字：profileKey 来自枚举名，这里再收一次，
                // 防止有人传进来带路径分隔符把目录建到别处。
                var sb = new System.Text.StringBuilder();
                foreach (char c in profileKey)
                {
                    if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                        sb.Append(char.ToLowerInvariant(c));
                }
                suffix = "profile-" + (sb.Length == 0 ? "default" : sb.ToString());
            }

            var candidates = new System.Collections.Generic.List<string>();

            try
            {
                candidates.Add(System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GeZi", "webview2", suffix));
            }
            // 这个候选拼不出来就跳过：后面还有 temp 与 exe 目录两个候选，最终能回退默认目录。
            catch { }

            try
            {
                candidates.Add(System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(), "GeZi-webview2", suffix));
            }
            // 同上：单个候选构造失败不影响其余候选。
            catch { }

            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                    candidates.Add(System.IO.Path.Combine(baseDir, "webview2-data", suffix));
            }
            // 同上：exe 目录拿不到就少一个候选，不是失败路径。
            catch { }

            foreach (var dir in candidates)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(dir);
                    // 建得出来不代表写得进去（有些 ACL 只给"创建"不给"写入"），实测一次
                    string probe = System.IO.Path.Combine(dir, ".probe");
                    System.IO.File.WriteAllText(probe, "ok");
                    System.IO.File.Delete(probe);
                    return dir;
                }
                catch
                {
                    // 换下一个候选
                }
            }
            return null;      // 全失败：调用方回退到 WebView2 默认目录
        }


        /// <summary>账号专属 profile 的映射文件（每行 kind|accountId|profileKey）。</summary>
        private static string AccountProfileMapPath()
        {
            try
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GeZi", "webview2");
                System.IO.Directory.CreateDirectory(dir);
                return System.IO.Path.Combine(dir, "account-profiles.txt");
            }
            catch
            {
                return null;
            }
        }

        /// <summary>给账号生成专属 profile 键（只含字母数字，配合 CreateIsolatedDataFolder 用）。</summary>
        public static string ProfileKeyForAccount(string kindName, string accountId)
        {
            string raw = (kindName ?? "pan") + "-" + (accountId ?? "");
            string hash;
            try
            {
                using (var md5 = System.Security.Cryptography.MD5.Create())
                {
                    byte[] h = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(raw));
                    hash = BitConverter.ToString(h, 0, 6).Replace("-", "").ToLowerInvariant();
                }
            }
            catch
            {
                hash = Guid.NewGuid().ToString("N").Substring(0, 12);
            }
            return (kindName ?? "pan").ToLowerInvariant() + "-" + hash;
        }

        /// <summary>登记「账号 → 专属 profile 键」映射（登录成功后调用）。</summary>
        public static void RegisterAccountProfile(string kindName, string accountId, string profileKey)
        {
            if (string.IsNullOrEmpty(kindName) || string.IsNullOrEmpty(accountId) || string.IsNullOrEmpty(profileKey))
                return;
            try
            {
                string path = AccountProfileMapPath();
                if (string.IsNullOrEmpty(path))
                    return;
                var lines = new System.Collections.Generic.List<string>();
                if (System.IO.File.Exists(path))
                {
                    foreach (string line in System.IO.File.ReadAllLines(path))
                    {
                        if (string.IsNullOrWhiteSpace(line))
                            continue;
                        string[] parts = line.Split('|');
                        if (parts.Length >= 3
                            && string.Equals(parts[0], kindName, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(parts[1], accountId, StringComparison.Ordinal))
                            continue;
                        lines.Add(line);
                    }
                }
                lines.Add(kindName + "|" + accountId + "|" + profileKey);
                System.IO.File.WriteAllLines(path, lines.ToArray());
            }
            catch
            {
                // 映射写失败只影响下次续期能否找到专属 profile（会退回共享 profile + 归属校验），不影响登录本身。
            }
        }

        /// <summary>查账号的专属 profile 键；没有登记返回 false。</summary>
        public static bool TryGetAccountProfile(string kindName, string accountId, out string profileKey)
        {
            profileKey = null;
            if (string.IsNullOrEmpty(kindName) || string.IsNullOrEmpty(accountId))
                return false;
            try
            {
                string path = AccountProfileMapPath();
                if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
                    return false;
                foreach (string line in System.IO.File.ReadAllLines(path))
                {
                    if (string.IsNullOrWhiteSpace(line))
                        continue;
                    string[] parts = line.Split('|');
                    if (parts.Length >= 3
                        && string.Equals(parts[0], kindName, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(parts[1], accountId, StringComparison.Ordinal))
                    {
                        profileKey = parts[2];
                        return !string.IsNullOrEmpty(profileKey);
                    }
                }
            }
            catch
            {
                // 映射读失败按「没有专属 profile」处理，调用方会退回共享 profile 并做归属校验。
            }
            return false;
        }

        /// <summary>清理隔离数据目录（登录窗口关闭后调用，避免残留会话文件）。</summary>
        public static void TryCleanupFolder(string dir)
        {
            if (string.IsNullOrEmpty(dir))
                return;
            try
            {
                if (System.IO.Directory.Exists(dir))
                    System.IO.Directory.Delete(dir, true);
            }
            // 登录窗口已关，隔离目录是「清理更好」的残留物；删不掉只多占磁盘，不能让关闭流程失败。
            catch { }
        }
    }
}