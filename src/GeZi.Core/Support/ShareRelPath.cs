// GeZi —— 多网盘下载器 (WPF/net48)

using System.Collections.Generic;

namespace GeZi.Core.Support
{
    /// <summary>「文件在分享内的相对目录」切段。</summary>
    public static class ShareRelPath
    {
        /// <summary>切出相对目录的各段；空/null/纯斜杠返回空数组。</summary>
        public static string[] Segments(string shareRelDir)
        {
            string rel = (shareRelDir ?? "").Replace('/', '\\').Trim('\\');
            if (rel.Length == 0)
                return new string[0];

            var segs = new List<string>();
            foreach (string seg in rel.Split('\\'))
            {
                if (seg.Length == 0)
                    continue;
                segs.Add(seg);
            }
            return segs.ToArray();
        }
    }
}
