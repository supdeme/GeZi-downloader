// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Globalization;

namespace GeZi.Core.Support
{
    /// <summary>源文件指纹：识别「同一个目标路径换成了另一个源文件」。</summary>
    public static class SourceKey
    {
        /// <summary>拼指纹：总长|网盘序号|源文件Fid。</summary>
        /// <param name="size">源文件字节数；&lt;=0 表示未知。</param>
        /// <param name="panKind">源文件所在网盘（PanKind 的整数值：夸克0 / UC1 / 阿里2 / 迅雷3）。</param>
        /// <param name="fid">源文件在网盘上的 fid，可为空。</param>
        public static string Build(long size, int panKind, string fid)
        {
            // 否则「先建记录时 Size=0、取链后拿到真实大小」会被误判成「换了文件」，
            string sizePart = size > 0
                ? size.ToString(CultureInfo.InvariantCulture)
                : "?";
            return sizePart + "|"
                + panKind.ToString(CultureInfo.InvariantCulture) + "|"
                + (fid ?? "");
        }
    }
}
