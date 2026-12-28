// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using GeZi.Core.Accounts;

namespace GeZi.Services.Accounts
{
    /// <summary>链式保险箱：按顺序尝试多个后端。</summary>
    public sealed class ChainedSecretVault : ISecretVault
    {
        private readonly ISecretVault[] _vaults;
        private readonly Action<string> _log;

        public ChainedSecretVault(ISecretVault[] vaults, Action<string> log = null)
        {
            if (vaults == null || vaults.Length == 0)
                throw new ArgumentException("至少需要一个保险箱后端", "vaults");

            _vaults = vaults;
            _log = log;
        }

        public string Name
        {
            get { return "chained"; }
        }

        public bool TryGet(string reference, out string secret)
        {
            for (int i = 0; i < _vaults.Length; i++)
            {
                try
                {
                    if (_vaults[i].TryGet(reference, out secret) && !string.IsNullOrEmpty(secret))
                        return true;
                }
                catch (Exception ex)
                {
                    Report(_vaults[i], reference, "读", ex);
                }
            }

            secret = null;
            return false;
        }

        public bool Set(string reference, string secret)
        {
            bool any = false;
            for (int i = 0; i < _vaults.Length; i++)
            {
                try
                {
                    if (_vaults[i].Set(reference, secret))
                        any = true;
                }
                catch (Exception ex)
                {
                    Report(_vaults[i], reference, "写", ex);
                }
            }
            return any;
        }

        public void Delete(string reference)
        {
            for (int i = 0; i < _vaults.Length; i++)
            {
                try { _vaults[i].Delete(reference); }
                catch (Exception ex) { Report(_vaults[i], reference, "删", ex); }
            }
        }

        private void Report(ISecretVault vault, string reference, string action, Exception ex)
        {
            if (_log == null)
                return;
            try { _log("密钥保险箱 " + vault.Name + " " + action + "失败：" + reference + " " + ex.Message); }
            catch { /* 日志出口自己失败：再抛会把「保险箱失败」变成「日志失败」，没有意义 */ }
        }
    }
}
