using System;
using System.Collections.Generic;

namespace GeZi.Core.Support
{
    /// <summary>按**物理磁盘**聚合连接预算的纯计算部分（无 I/O、无状态、可自检）。</summary>
    public static class DiskConnBudget
    {
        /// <summary>机械盘默认并发上限（与 DownloadScheduler.HddMaxConcurrency 默认值一致）。</summary>
        public const int DefaultHddCap = 128;

        /// <summary>盘符识别失败时的聚合键（所有识别不出的路径共用一个桶，宁可保守）。</summary>
        public const string UnknownDrive = "?";

        /// <summary>从目标路径取出**磁盘聚合键**。</summary>
        /// <param name="path">目标文件路径（可以为目录）。</param>
        /// <returns>大写盘符（如 "C:"）；UNC 路径返回 "\\server\share" 形式；失败返回 。</returns>
        public static string DriveKey(string path)
        {
            if (string.IsNullOrEmpty(path))
                return UnknownDrive;

            try
            {
                string root = System.IO.Path.GetPathRoot(path);
                if (string.IsNullOrEmpty(root))
                    return UnknownDrive;

                // UNC：\\server\share\... → 取 \\server\share 作为聚合键
                if (root.StartsWith("\\\\", StringComparison.Ordinal))
                {
                    string[] parts = root.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                        return "\\\\" + parts[0] + "\\" + parts[1];
                    return root.TrimEnd('\\');
                }

                // 本地盘：C:\ → "C:"
                string key = root.TrimEnd('\\', '/');
                if (key.Length == 0)
                    return UnknownDrive;
                return key.ToUpperInvariant();
            }
            catch
            {
                return UnknownDrive;
            }
        }

        /// <summary>同一块盘上 N 个任务时，单个任务的软上限。</summary>
        /// <param name="diskCap">该盘的总配额（HDD 时 = 用户设的机械盘连接上限；≤0 表示不限制）。</param>
        /// <param name="tasksOnDisk">该盘上同时在跑的任务数（≤0 按 1 处理）。</param>
        /// <returns>单任务软上限； ≤ 0 时返回 0 表示不限制。</returns>
        public static int SoftCap(int diskCap, int tasksOnDisk)
        {
            if (diskCap <= 0)
                return 0;

            int n = tasksOnDisk < 1 ? 1 : tasksOnDisk;
            int share = diskCap / n;
            if (share < 1) share = 1;

            long soft = (long)share * 2;
            if (soft > diskCap) soft = diskCap;
            return (int)soft;
        }

        /// <summary>应用磁盘软上限。 ≤ 0 表示不限制，原值返回。</summary>
        /// <param name="want">当前想要开的并发数。</param>
        /// <param name="softCap">磁盘层算出的软上限（0 = 不限）。</param>
        /// <returns>夹取后的并发数。</returns>
        public static int Apply(int want, int softCap)
        {
            if (want < 1) return want;
            if (softCap <= 0) return want;
            return want > softCap ? softCap : want;
        }

        /// <summary>从「任务目标路径 + 是否机械盘」算出该任务所属的磁盘配额。</summary>
        /// <param name="isHdd">目标盘是否为机械盘。</param>
        /// <param name="hddCap">用户设置的机械盘连接上限（≤0 时用 ）。</param>
        public static int DiskCapFor(bool isHdd, int hddCap)
        {
            if (!isHdd) return 0;
            return hddCap > 0 ? hddCap : DefaultHddCap;
        }

        /// <summary>把「路径 → 任务数」的统计表按盘符累加。</summary>
        public static Dictionary<string, int> CountByDrive(IEnumerable<string> driveKeys)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (driveKeys == null)
                return result;

            foreach (string raw in driveKeys)
            {
                string key = string.IsNullOrEmpty(raw) ? UnknownDrive : raw;
                int n;
                result.TryGetValue(key, out n);
                result[key] = n + 1;
            }
            return result;
        }
    }
}
