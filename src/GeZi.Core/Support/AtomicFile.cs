// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.IO;

namespace GeZi.Core.Storage
{
    /// <summary>原子落盘：唯一临时文件 → Flush(true) → 一次 Replace/Move。</summary>
    public static class AtomicFile
    {
        /// <summary>把 写出的内容原子地落到 。</summary>
        public static bool Write(string path, Action<FileStream> write, out Exception error)
        {
            error = null;
            string tmp = null;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    write(fs);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(tmp, path, null);
                else
                    File.Move(tmp, path);
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                // 失败已写进 error 交给调用方落日志；这里只剩删临时文件，删不掉无从补救。
                try { if (!string.IsNullOrEmpty(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }
    }
}
