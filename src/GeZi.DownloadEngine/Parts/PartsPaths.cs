using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GeZi.DownloadEngine;

/// <summary>目标文件周边「附属文件」（分片目录、续传元数据、待删除标记、续传快照）的 路径推导与清理。</summary>
public static class PartsPaths
{
    /// <summary>待删除标记后缀。取消/失败时目标文件先改名为它，再尝试删除。</summary>
    public const string PendingDeleteSuffix = ".gezi-deleting";

    /// <summary>默认分片目录：与目标文件同级，便于整体清理。</summary>
    private static string DefaultPartsDir(string dest) => dest + ".qparts";

    /// <summary>解析某个目标文件对应的「分片目录」与「续传元数据」路径。</summary>
    /// <param name="dest">目标文件完整路径。</param>
    /// <param name="partsRoot">分片根目录；null/空白表示与目标同级。</param>
    public static void ResolvePaths(string dest, string partsRoot, out string partsDir, out string metaPath)
    {
        if (string.IsNullOrWhiteSpace(partsRoot))
        {
            partsDir = DefaultPartsDir(dest);
            metaPath = dest + ".qmeta";
            return;
        }

        string full;
        try { full = Path.GetFullPath(dest); }
        catch { full = dest; }

        string slug = SafeName(Path.GetFileName(dest));
        string key = slug + "_" + Fnv1a(full).ToString("x8");
        string baseDir = Path.Combine(partsRoot.Trim(), key);
        partsDir = Path.Combine(baseDir, "parts");
        metaPath = Path.Combine(baseDir, "meta.json");
    }

    /// <summary>计算"删除本地文件"时需要一并清理的分片目录与续传元数据路径。</summary>
    public static IEnumerable<string> EnumeratePartialPaths(string dest, string partsRoot)
        => EnumeratePartialPaths(dest, new[] { partsRoot });

    /// <summary>同上，但支持传入**多个**分片根目录（当前生效 + 历史用过的）。</summary>
    public static IEnumerable<string> EnumeratePartialPaths(string dest, IEnumerable<string> partsRoots)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1) 每个（当前 + 历史的）根目录对应的位置
        var roots = new List<string>();
        if (partsRoots != null)
            foreach (var r in partsRoots)
                if (!string.IsNullOrWhiteSpace(r)) roots.Add(r.Trim());
        if (roots.Count == 0) roots.Add(null);   // 无自定义根 → 只有默认位置

        foreach (var root in roots)
        {
            ResolvePaths(dest, root, out string partsDir, out string metaPath);
            if (seen.Add(partsDir)) yield return partsDir;
            if (seen.Add(metaPath)) yield return metaPath;
            if (seen.Add(metaPath + ".bak")) yield return metaPath + ".bak";

            // 指定了 partsRoot 时，hash 目录（分片目录的父目录）也是下载器建的，
            // 删完 parts/meta.json 后它就成了空壳，一并回收，避免堆积。
            if (!string.IsNullOrWhiteSpace(root))
            {
                string baseDir = Path.GetDirectoryName(partsDir);
                if (!string.IsNullOrEmpty(baseDir) && seen.Add(baseDir))
                    yield return baseDir;
            }
        }

        // 2) 历史默认位置：即便现在改用了 partsRoot，旧分片也可能留在这里
        string legacyParts = DefaultPartsDir(dest);
        string legacyMeta = dest + ".qmeta";
        if (seen.Add(legacyParts)) yield return legacyParts;
        if (seen.Add(legacyMeta)) yield return legacyMeta;
        if (seen.Add(legacyMeta + ".bak")) yield return legacyMeta + ".bak";

        // 3) 上次删除失败留下的“待删除”文件也属于残留，一起回收
        if (seen.Add(dest + PendingDeleteSuffix)) yield return dest + PendingDeleteSuffix;
        if (seen.Add(legacyMeta + PendingDeleteSuffix)) yield return legacyMeta + PendingDeleteSuffix;

        // 4) 🚨 2026-10-28 补：融合引擎的续传快照也属于「这个文件的残留」。
        if (seen.Add(dest + ".geziresume")) yield return dest + ".geziresume";
        if (seen.Add(dest + ".geziresume" + PendingDeleteSuffix)) yield return dest + ".geziresume" + PendingDeleteSuffix;
    }

    /// <summary>清理上次运行留下的 *.gezi-deleting 残留。</summary>
    public static int SweepPendingDeletes(IEnumerable<string> roots)
    {
        int removed = 0;
        if (roots == null)
            return 0;
        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                continue;

            // 在 try 内完成真实遍历（物化），单个不可读子目录只损失它自己。
            var files = new List<string>();
            try
            {
                foreach (string f in Directory.EnumerateFiles(root, "*" + PendingDeleteSuffix,
                             SearchOption.AllDirectories))
                {
                    files.Add(f);
                }
            }
            catch
            {
                // 遍历中途抛（某个子目录不可读）：已经收集到的照常处理，不整轮放弃。
            }

            foreach (string f in files)
            {
                try { File.Delete(f); removed++; }
                catch { /* 删不掉（被占用 / 权限）就留到下次启动再扫，本轮不因此中断。 */ }
            }
        }
        return removed;
    }

    /// <summary>把文件名里对路径非法的字符替换掉（分片根目录下要建同名子目录）。</summary>
    private static string SafeName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return "file";
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
            sb.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
        string s = sb.ToString();
        // 目录名过长会占满 MAX_PATH 预算，截断到 40 字符足够区分。
        return s.Length > 40 ? s.Substring(0, 40) : s;
    }

    /// <summary>FNV-1a 32 位哈希。</summary>
    private static uint Fnv1a(string s)
    {
        uint h = 2166136261;
        foreach (char c in s)
        {
            h ^= c;
            h *= 16777619;
        }
        return h;
    }
}
