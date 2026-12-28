// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Globalization;
using GeZi.Core.Api;

namespace GeZi.Core.Accounts
{
    /// <summary>账号当前是否还能直接用。</summary>
    public enum AccountState
    {
        /// <summary>正常。</summary>
        Ok = 0,

        /// <summary>凭证过期或已失效，需要用户重新登录。</summary>
        NeedsRelogin = 1,

        /// <summary>记录还在，但密钥读不出来（换机器 / 被系统清空 / DPAPI 解不开）。</summary>
        Unreadable = 2,
    }

    /// <summary>一个账号的**元数据**。</summary>
    public sealed class AccountRecord
    {
        /// <summary>档案主键（沿用旧 accounts/*.xml 的文件名）。</summary>
        public string Key { get; set; }

        /// <summary>这家网盘。</summary>
        public PanKind Kind { get; set; }

        /// <summary>账号 id 原文（阿里 user_id / 迅雷 sub）；没有则为空。</summary>
        public string AccountId { get; set; }

        /// <summary>账号指纹（见类型注释）。</summary>
        public string Identity { get; set; }

        /// <summary>昵称。</summary>
        public string Nick { get; set; }

        /// <summary>头像 URL（可能带时效，每次登录会覆盖）。</summary>
        public string AvatarUrl { get; set; }

        /// <summary>用户备注。</summary>
        public string Remark { get; set; }

        /// <summary>是不是这家网盘的「主账号」（同一家最多一个）。</summary>
        public bool IsPrimary { get; set; }

        /// <summary>可用状态。</summary>
        public AccountState State { get; set; }

        /// <summary>保险箱里的引用（见 ）。</summary>
        public string SecretRef { get; set; }

        /// <summary>首次建档时刻（UTC）。</summary>
        public DateTime CreatedUtc { get; set; }

        /// <summary>最后一次被使用/校验的时刻（UTC）。</summary>
        public DateTime LastUsedUtc { get; set; }
    }

    /// <summary>保险箱引用名的唯一拼法。</summary>
    public static class AccountRefs
    {
        /// <summary>拼出一个账号的保险箱引用，例如 GeZi/0/abc123。</summary>
        public static string For(PanKind kind, string key)
        {
            return "GeZi/"
                + ((int)kind).ToString(CultureInfo.InvariantCulture)
                + "/"
                + Uri.EscapeDataString(key ?? "");
        }

        /// <summary>从引用里还原网盘与档案 Key（诊断/迁移用；认不出返回 false）。</summary>
        public static bool TryParse(string reference, out PanKind kind, out string key)
        {
            kind = PanKind.Quark;
            key = null;
            if (string.IsNullOrEmpty(reference))
                return false;
            if (!reference.StartsWith("GeZi/", StringComparison.Ordinal))
                return false;

            string rest = reference.Substring("GeZi/".Length);
            int slash = rest.IndexOf('/');
            if (slash <= 0)
                return false;

            int value;
            if (!int.TryParse(rest.Substring(0, slash), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value))
                return false;

            kind = (PanKind)value;
            try { key = Uri.UnescapeDataString(rest.Substring(slash + 1)); }
            catch { return false; }
            return true;
        }
    }
}
