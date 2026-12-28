// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Text;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;

namespace GeZi.Services
{
    /// <summary>直链导出：把已取到的直链生成可直接粘贴到外部下载器的文本。</summary>
    public static class LinkExporter
    {
        /// <summary>导出格式。</summary>
        public enum Format
        {
            /// <summary>aria2c 命令行（每行一条）。</summary>
            Aria2,
            /// <summary>curl 命令行（每行一条）。</summary>
            Curl,
            /// <summary>**Motrix 图形界面用**：把各字段**分段列好**，每段前面标注「粘到哪个框」。</summary>
            MotrixGui,
            /// <summary>纯直链，每行一条（不含 UA/Cookie）。</summary>
            PlainUrls,
            /// <summary>带文件名的直链列表：每行「文件名 + 制表符 + 直链」。</summary>
            Labeled,
        }

        /// <summary>单条导出项。 是相对目录的相对路径（含子目录）， 用于让外部下载器保持目录结构 —— 对应 QuarkDownloader 的 fullPath 字段。</summary>
        public class Item
        {
            public string Url { get; set; }
            public string OutputPath { get; set; }
        }

        /// <summary>curl 与 aria2 的并发参数。</summary>
        private const int ExportConcurrency = 16;

        /// <summary>生成导出文本。</summary>
        /// <param name="items">待导出的条目（URL + 相对输出路径）。</param>
        /// <param name="ua">下载用 User-Agent，必须是取链时同族的客户端 UA。</param>
        /// <param name="cookie">完整 Cookie 串。</param>
        /// <param name="referer">Referer，通常为 https://pan.quark.cn/。</param>
        /// <param name="format">输出格式。</param>
        /// <param name="absoluteSaveDir">**仅 Motrix 格式使用**：保存目录的绝对路径（如 `C:\Users\me\Downloads`）。</param>
        public static string Build(IList<Item> items, string ua, string cookie,
            string referer, Format format, string absoluteSaveDir = null)
        {
            var sb = new StringBuilder();
            if (items == null || items.Count == 0)
                return sb.ToString();

            foreach (var it in items)
            {
                if (it == null || string.IsNullOrEmpty(it.Url))
                    continue;

                // 反斜杠会被当成转义符而不是分隔符。mkdir 与 -o 必须用同一套分隔符，
                // 否则会「在 A 目录建好、往 B\C 写文件」，白白建出错目录。
                string outPath = string.IsNullOrEmpty(it.OutputPath)
                    ? ""
                    : it.OutputPath.Replace('\\', '/');

                switch (format)
                {
                    case Format.PlainUrls:
                        sb.AppendLine(it.Url);
                        break;

                    case Format.Labeled:
                        // 带文件名的纯直链：文件名（含相对目录）+ 制表符 + 直链。
                        // 制表符对齐方便肉眼对照；用原始 OutputPath（含子目录）更贴近用户看到的路径。
                        sb.Append(string.IsNullOrEmpty(it.OutputPath) ? "(未知文件)" : it.OutputPath)
                          .Append('\t').Append(it.Url).AppendLine();
                        break;

                    case Format.Aria2:
                        // 目录保持：aria2 不会自动建目录，需先 mkdir。
                        AppendMkdir(sb, outPath);
                        sb.Append("aria2c -c -x ").Append(ExportConcurrency)
                          .Append(" -s ").Append(ExportConcurrency)
                          .Append(" \"").Append(it.Url).Append('"');
                        if (!string.IsNullOrEmpty(outPath))
                            sb.Append(" -o \"").Append(outPath).Append('"');
                        if (!string.IsNullOrEmpty(ua))
                            sb.Append(" -U \"").Append(ua).Append('"');
                        // aria2 的自定义 header 需要逐条给出；Cookie 与 Referer
                        if (!string.IsNullOrEmpty(cookie))
                            sb.Append(" --header=\"Cookie: ").Append(cookie).Append('"');
                        if (!string.IsNullOrEmpty(referer))
                            sb.Append(" --header=\"Referer: ").Append(referer).Append('"');
                        sb.AppendLine();
                        sb.AppendLine();
                        break;

                    case Format.Curl:
                        AppendMkdir(sb, outPath);
                        sb.Append("curl -L -C - \"").Append(it.Url).Append('"');
                        if (!string.IsNullOrEmpty(outPath))
                            sb.Append(" -o \"").Append(outPath).Append('"');
                        if (!string.IsNullOrEmpty(ua))
                            sb.Append(" -A \"").Append(ua).Append('"');
                        if (!string.IsNullOrEmpty(cookie))
                            sb.Append(" -b \"").Append(cookie).Append('"');
                        if (!string.IsNullOrEmpty(referer))
                            sb.Append(" -e \"").Append(referer).Append('"');
                        sb.AppendLine();
                        sb.AppendLine();
                        break;

                    case Format.MotrixGui:
                        // Motrix 图形界面：每个值单独一段，段首标注「粘到哪个框」。
                        if (sb.Length > 0)
                        {
                            sb.AppendLine("──────────────────────────────");
                            sb.AppendLine();
                        }
                        sb.AppendLine("【文件名】→ 粘到「高级 → 文件名」（留空则自动识别）");
                        sb.AppendLine(System.IO.Path.GetFileName(outPath));
                        sb.AppendLine();
                        sb.AppendLine("【链接】→ 粘到「新建任务」最上面的输入框");
                        sb.AppendLine(it.Url);
                        sb.AppendLine();
                        sb.AppendLine("【Referer】→ 粘到「高级 → Referer」");
                        sb.AppendLine(referer ?? "");
                        sb.AppendLine();
                        sb.AppendLine("【Cookie】→ 粘到「高级 → Cookie」   ★必填，不填会 412");
                        sb.AppendLine(cookie ?? "");
                        sb.AppendLine();
                        sb.AppendLine("【User-Agent】→ 粘到「高级 → User-Agent」（可留空，实测不影响）");
                        sb.AppendLine(ua ?? "");
                        sb.AppendLine();
                        break;
                }
            }

            return sb.ToString().TrimEnd();
        }

        /// <summary>若输出路径含子目录，前置一条 mkdir -p，保证外部下载器能写入。</summary>
        private static void AppendMkdir(StringBuilder sb, string posix)
        {
            if (string.IsNullOrEmpty(posix))
                return;
            int slash = posix.LastIndexOf('/');
            if (slash <= 0)
                return;
            string dir = posix.Substring(0, slash);
            sb.Append("mkdir -p \"").Append(dir).Append("\" && ");
        }
    }
}
