// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using GeZi.Core.Accounts;
using GeZi.Core.Support;

namespace GeZi.Services.Accounts
{
    /// <summary>DPAPI 文件保险箱：密钥用当前用户的 DPAPI 加密后落盘。</summary>
    public sealed class DpapiSecretVault : ISecretVault
    {
        private readonly string _dir;

        public DpapiSecretVault(string rootDir)
        {
            _dir = Path.Combine(rootDir, "secrets");
        }

        public string Name
        {
            get { return "dpapi-file"; }
        }

        public bool TryGet(string reference, out string secret)
        {
            secret = null;
            try
            {
                string path = PathOf(reference);
                if (!File.Exists(path))
                    return false;

                string stored = File.ReadAllText(path, Encoding.UTF8);
                secret = SecretProtector.Unprotect(stored);
                return !string.IsNullOrEmpty(secret);
            }
            catch
            {
                // 读不出来按「没有」处理：调用方会把账号标成 Unreadable，而不是崩掉。
                return false;
            }
        }

        public bool Set(string reference, string secret)
        {
            if (string.IsNullOrEmpty(reference) || string.IsNullOrEmpty(secret))
                return false;

            try
            {
                Directory.CreateDirectory(_dir);

                string stored = SecretProtector.Protect(secret);
                if (string.IsNullOrEmpty(stored))
                    return false;

                string path = PathOf(reference);
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(tmp, stored, new UTF8Encoding(false));

                if (File.Exists(path))
                    File.Replace(tmp, path, null);
                else
                    File.Move(tmp, path);

                return true;
            }
            catch
            {
                // 加密失败 / 磁盘满 / 权限不足：交给链式保险箱的下一层。
                return false;
            }
        }

        public void Delete(string reference)
        {
            try
            {
                string path = PathOf(reference);
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // 删不掉只影响「残留一个加密文件」，不影响账号本身。
            }
        }

        private string PathOf(string reference)
        {
            return Path.Combine(_dir, HashOf(reference) + ".bin");
        }

        private static string HashOf(string reference)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(reference ?? ""));
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
