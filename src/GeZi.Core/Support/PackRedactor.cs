// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Text.RegularExpressions;

namespace GeZi.Core.Support
{
    /// <summary>诊断包的**深度脱敏**（T48，2026-12-04）。</summary>
    public static class PackRedactor
    {
        /// <summary>盘符路径：保留盘符，中间目录整体打码，只留文件名。</summary>
        private static readonly Regex WindowsPath = new Regex(
            @"(?<![A-Za-z0-9])(?<drive>[A-Za-z]):\\(?:[^\\/:*?""<>|\r\n]+\\)+(?<file>[^\\/:*?""<>|\r\n]+)",
            RegexOptions.Compiled);

        /// <summary>UNC 路径：\\server\share\dir\file → \\***。</summary>
        private static readonly Regex UncPath = new Regex(
            @"\\\\[^\\/:*?""<>|\r\n]+(?:\\[^\\/:*?""<>|\r\n]+)+",
            RegexOptions.Compiled);

        /// <summary>邮箱：保留域名，本地部分打码。</summary>
        private static readonly Regex Email = new Regex(
            @"(?<![A-Za-z0-9._%+-])[A-Za-z0-9._%+-]{1,64}@(?<domain>[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+)",
            RegexOptions.Compiled);

        /// <summary>中国大陆手机号（11 位，1 开头）。</summary>
        private static readonly Regex Phone = new Regex(
            @"(?<!\d)1[3-9]\d{9}(?!\d)",
            RegexOptions.Compiled);

        /// <summary>IPv4。⚠️ 首段必须 ≥ 11：版本号（4.4.5.0）与常见内网段（10.x）不会被误伤。</summary>
        private static readonly Regex Ipv4 = new Regex(
            @"(?<![\d.])(?:1[1-9]|[2-9]\d|1\d{2}|2[0-4]\d|25[0-5])\.\d{1,3}\.\d{1,3}\.\d{1,3}(?![\d.])",
            RegexOptions.Compiled);

        /// <summary>深度脱敏：先走通用脱敏，再抹路径中间层、邮箱、手机号、IPv4。</summary>
        public static string Redact(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            string s = LogRedactor.Redact(text);

            s = WindowsPath.Replace(s, m =>
                m.Groups["drive"].Value + @":\***\" + m.Groups["file"].Value);

            s = UncPath.Replace(s, @"\\***");

            s = Email.Replace(s, m => "***@" + m.Groups["domain"].Value);

            s = Phone.Replace(s, "1**********");

            s = Ipv4.Replace(s, "***.***.***.***");

            return s;
        }
    }
}
