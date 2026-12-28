// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;

namespace GeZi.Core.Support
{
    /// <summary>更新包附件名的识别规则（2026-11-15）。</summary>
    public static class UpdateAsset
    {
        /// <summary>附件名前缀（打包脚本固定生成 GeZi-vX.Y.Z-…）。</summary>
        public const string NamePrefix = "GeZi-v";

        /// <summary>Windows x64 安装包的后缀（当前打包脚本用的）。</summary>
        public const string SuffixWinX64 = "-win-x64.zip";

        /// <summary>Windows 64 位安装包的后缀（旧命名，保留兼容）。</summary>
        public const string SuffixWin64 = "-win64.zip";

        /// <summary>这个附件名是不是「Windows x64 安装包」。</summary>
        public static bool IsWindowsPackage(string assetName)
        {
            if (string.IsNullOrEmpty(assetName)) return false;
            if (!assetName.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)) return false;
            return assetName.EndsWith(SuffixWinX64, StringComparison.OrdinalIgnoreCase)
                || assetName.EndsWith(SuffixWin64, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>从附件名列表里挑出安装包（第一个命中的）。</summary>
        public static string PickPackageName(IEnumerable<string> assetNames)
        {
            if (assetNames == null) return null;
            foreach (var n in assetNames)
            {
                if (IsWindowsPackage(n)) return n;
            }
            return null;
        }
    }
}
