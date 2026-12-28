using System;

namespace GeZi.DownloadEngine.Resume
{
    /// <summary>「源文件指纹」的判定规则。</summary>
    public static class SourceKeyRule
    {
        /// <summary>两枚指纹是不是同一个源文件。</summary>
        public static bool Same(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
                return false;
            if (string.Equals(a, b, StringComparison.Ordinal))
                return true;

            string[] pa = a.Split('|');
            string[] pb = b.Split('|');
            if (pa.Length != 3 || pb.Length != 3)
                return false;

            // 总长两侧都已知时它必须一致；有一侧是 "?" 就只比「网盘 + Fid」。
            if (IsKnownLength(pa[0]) && IsKnownLength(pb[0])
                && !string.Equals(pa[0], pb[0], StringComparison.Ordinal))
                return false;

            return string.Equals(pa[1], pb[1], StringComparison.Ordinal)
                && string.Equals(pa[2], pb[2], StringComparison.Ordinal);
        }

        private static bool IsKnownLength(string s)
        {
            return !string.IsNullOrEmpty(s) && s != "?";
        }
    }
}
