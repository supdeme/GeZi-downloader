// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace GeZi
{
    /// <summary>把 Release 的 Markdown 正文渲染成 FlowDocument。</summary>
    internal static class ReleaseNotes
    {
        public static FlowDocument Render(string markdown, double fontSize,
            Brush text, Brush muted, Brush border)
        {
            var doc = new FlowDocument
            {
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = fontSize,
                PagePadding = new Thickness(0),
                // 单栏：默认会把长文档排成多栏，窗口里看着像报纸
                ColumnWidth = 2000,
            };
            doc.SetValue(TextElement.ForegroundProperty, text);

            if (string.IsNullOrEmpty(markdown)) return doc;

            string[] lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            Paragraph para = null;
            DocList list = null;
            bool ordered = false;
            bool inCode = false;
            var codeBuf = new StringBuilder();

            foreach (string raw in lines)
            {
                string line = raw ?? "";
                string trim = line.Trim();

                if (trim.StartsWith("```", StringComparison.Ordinal))
                {
                    if (inCode)
                    {
                        doc.Blocks.Add(CodeParagraph(codeBuf.ToString(), muted));
                        codeBuf.Clear();
                        inCode = false;
                    }
                    else
                    {
                        para = null;
                        list = null;
                        inCode = true;
                    }
                    continue;
                }
                if (inCode)
                {
                    codeBuf.AppendLine(line);
                    continue;
                }

                if (trim.Length == 0)
                {
                    para = null;
                    list = null;
                    continue;
                }

                if (trim == "---" || trim == "***" || trim == "___")
                {
                    para = null;
                    list = null;
                    doc.Blocks.Add(new Paragraph
                    {
                        Margin = new Thickness(0, 6, 0, 10),
                        BorderBrush = border,
                        BorderThickness = new Thickness(0, 0, 0, 1),
                    });
                    continue;
                }

                int level = 0;
                while (level < trim.Length && trim[level] == '#') level++;
                if (level > 0 && level <= 6 && level < trim.Length && trim[level] == ' ')
                {
                    para = null;
                    list = null;
                    double size = level == 1 ? fontSize + 5 : level == 2 ? fontSize + 2 : fontSize + 0.5;
                    var h = MakeParagraph(trim.Substring(level + 1), muted, border);
                    h.FontSize = size;
                    h.FontWeight = FontWeights.SemiBold;
                    h.Margin = new Thickness(0, level <= 2 ? 12 : 8, 0, 4);
                    doc.Blocks.Add(h);
                    continue;
                }

                if (trim.StartsWith(">", StringComparison.Ordinal))
                {
                    para = null;
                    list = null;
                    var q = MakeParagraph(trim.TrimStart('>').Trim(), muted, border);
                    q.Margin = new Thickness(0, 2, 0, 6);
                    q.Padding = new Thickness(8, 0, 0, 0);
                    q.BorderBrush = border;
                    q.BorderThickness = new Thickness(2, 0, 0, 0);
                    q.Foreground = muted;
                    doc.Blocks.Add(q);
                    continue;
                }

                if (trim.StartsWith("- ", StringComparison.Ordinal)
                    || trim.StartsWith("* ", StringComparison.Ordinal)
                    || trim.StartsWith("+ ", StringComparison.Ordinal))
                {
                    para = null;
                    AddToList(doc, ref list, ref ordered, trim.Substring(2), false, muted, border);
                    continue;
                }

                int digits = 0;
                while (digits < trim.Length && char.IsDigit(trim[digits])) digits++;
                if (digits > 0 && digits + 1 < trim.Length && trim[digits] == '.' && trim[digits + 1] == ' ')
                {
                    para = null;
                    AddToList(doc, ref list, ref ordered, trim.Substring(digits + 2), true, muted, border);
                    continue;
                }

                list = null;
                if (para == null)
                {
                    para = new Paragraph { Margin = new Thickness(0, 0, 0, 7) };
                    doc.Blocks.Add(para);
                }
                else
                {
                    para.Inlines.Add(new LineBreak());
                }
                foreach (var inline in BuildInline(line.Trim(), muted)) para.Inlines.Add(inline);
            }

            if (inCode && codeBuf.Length > 0) doc.Blocks.Add(CodeParagraph(codeBuf.ToString(), muted));
            return doc;
        }

        /// <summary>WPF 的 System.Windows.Documents.List 与泛型 List&lt;T&gt; 重名，用别名收口。</summary>
        private sealed class DocList : System.Windows.Documents.List
        {
        }

        private static void AddToList(FlowDocument doc, ref DocList list, ref bool ordered,
            string content, bool isOrdered, Brush muted, Brush border)
        {
            if (list == null || ordered != isOrdered)
            {
                list = new DocList
                {
                    MarkerStyle = isOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                    Margin = new Thickness(16, 0, 0, 6),
                    Padding = new Thickness(0),
                };
                ordered = isOrdered;
                doc.Blocks.Add(list);
            }

            var p = MakeParagraph(content, muted, border);
            p.Margin = new Thickness(0, 1, 0, 1);
            list.ListItems.Add(new ListItem(p));
        }

        private static Paragraph MakeParagraph(string content, Brush muted, Brush border)
        {
            var p = new Paragraph();
            foreach (var inline in BuildInline(content, muted)) p.Inlines.Add(inline);
            return p;
        }

        private static Paragraph CodeParagraph(string code, Brush muted)
        {
            return new Paragraph(new Run(code.TrimEnd()))
            {
                FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New"),
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 8),
                Padding = new Thickness(8, 6, 8, 6),
                Background = WithAlpha(muted, 0.10),
            };
        }

        /// <summary>行内格式：**粗体**、`代码`、[文字](地址) → 只留文字（窗口里不打开浏览器）。</summary>
        private static List<Inline> BuildInline(string text, Brush muted)
        {
            var outs = new List<Inline>();
            if (string.IsNullOrEmpty(text)) return outs;

            int i = 0;
            var plain = new StringBuilder();
            var mono = new FontFamily("Consolas, Cascadia Mono, Courier New");

            while (i < text.Length)
            {
                if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
                {
                    int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (end > i + 2)
                    {
                        if (plain.Length > 0) { outs.Add(new Run(plain.ToString())); plain.Clear(); }
                        outs.Add(new Bold(new Run(text.Substring(i + 2, end - i - 2))));
                        i = end + 2;
                        continue;
                    }
                }
                if (text[i] == '`')
                {
                    int end = text.IndexOf('`', i + 1);
                    if (end > i + 1)
                    {
                        if (plain.Length > 0) { outs.Add(new Run(plain.ToString())); plain.Clear(); }
                        outs.Add(new Run(text.Substring(i + 1, end - i - 1)) { FontFamily = mono });
                        i = end + 1;
                        continue;
                    }
                }
                if (text[i] == '[')
                {
                    int close = text.IndexOf(']', i + 1);
                    if (close > i + 1 && close + 1 < text.Length && text[close + 1] == '(')
                    {
                        int paren = text.IndexOf(')', close + 2);
                        if (paren > close + 1)
                        {
                            if (plain.Length > 0) { outs.Add(new Run(plain.ToString())); plain.Clear(); }
                            outs.Add(new Run("「" + text.Substring(i + 1, close - i - 1) + "」") { Foreground = muted });
                            i = paren + 1;
                            continue;
                        }
                    }
                }
                plain.Append(text[i]);
                i++;
            }
            if (plain.Length > 0) outs.Add(new Run(plain.ToString()));
            return outs;
        }

        private static SolidColorBrush WithAlpha(Brush brush, double alpha)
        {
            var solid = brush as SolidColorBrush;
            Color c = solid != null ? solid.Color : Colors.Gray;
            return new SolidColorBrush(Color.FromArgb((byte)Math.Round(alpha * 255), c.R, c.G, c.B));
        }
    }
}
