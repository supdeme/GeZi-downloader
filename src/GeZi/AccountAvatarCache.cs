// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace GeZi
{
    /// <summary>账号头像的本地缓存。 直接把外链交给 WPF 的 时， 它用 .NET 的默认 UA 去拉图，图床按 UA/Referer 可能返回占位图（实测解码出来只有 1×1）， 列表于是永远看不到头像；而且每次重建列表都会重新…</summary>
    internal static class AccountAvatarCache
    {
        /// <summary>缓存目录（与配置同根，便携/回退策略一致）。</summary>
        public static string CacheDir
        {
            get
            {
                string root = Path.GetDirectoryName(SettingsStore.FilePath);
                if (string.IsNullOrEmpty(root))
                    root = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(root ?? ".", "avatars");
            }
        }

        /// <summary>某个头像 URL 对应的缓存文件路径；URL 为空返回 null。</summary>
        public static string PathFor(string url)
        {
            if (string.IsNullOrEmpty(url))
                return null;
            try
            {
                using (var md5 = MD5.Create())
                {
                    byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(url));
                    var sb = new StringBuilder(hash.Length * 2);
                    foreach (byte b in hash)
                        sb.Append(b.ToString("x2"));
                    return Path.Combine(CacheDir, sb + ".img");
                }
            }
            catch
            {
                // 算不出文件名就当没有缓存：调用方回退色块，不影响列表。
                return null;
            }
        }

        /// <summary>缓存已存在返回 true；没有则后台下载一次，完成后回调 （参数是缓存文件路径，失败为 null；回调在后台线程，调用方自己切 UI）。</summary>
        public static bool EnsureAsync(string url, Action<string> done)
        {
            string path = PathFor(url);
            if (string.IsNullOrEmpty(path))
                return false;
            if (File.Exists(path))
                return true;

            Task.Run(() =>
            {
                string result = null;
                try
                {
                    Directory.CreateDirectory(CacheDir);
                    string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] =
                            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 "
                            + "(KHTML, like Gecko) Chrome/126.0 Safari/537.36";
                        wc.Headers[HttpRequestHeader.Referer] = "https://pan.quark.cn/";
                        wc.Headers[HttpRequestHeader.Accept] =
                            "image/avif,image/webp,image/apng,image/*,*/*;q=0.8";
                        wc.DownloadFile(url, tmp);
                    }
                    // 太小的多半是错误页/占位图，不写缓存，下次还能重试。
                    if (new FileInfo(tmp).Length < 64)
                    {
                        File.Delete(tmp);
                    }
                    else
                    {
                        if (File.Exists(path))
                            File.Delete(path);
                        File.Move(tmp, path);
                        result = path;
                    }
                }
                catch
                {
                    // 下载失败保持无缓存：调用方回退色块，下次重建列表会再试一次。
                }
                if (done != null)
                {
                    try { done(result); }
                    catch
                    {
                        // 回调只负责把图贴到控件上；它抛异常也不该影响账号列表本身。
                    }
                }
            });
            return false;
        }
    }
}
