// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.IO;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;

namespace GeZi.Services
{
    /// <summary>分片残留清扫器：删除各分片目录里「超过 N 天未被触碰」的孤儿分片。</summary>
    public static class PartsSweeper
    {
        /// <summary>默认「多久没被触碰就算孤儿」的天数。</summary>
        public const int DefaultMaxAgeDays = 1;

        /// <summary>清扫结果，用于写日志。</summary>
        public struct SweepResult
        {
            /// <summary>扫描到的分片文件总数（含未过期的）。</summary>
            public int Scanned;
            /// <summary>实际删除的文件数。</summary>
            public int Removed;
            /// <summary>因被占用/权限不足而跳过的文件数。</summary>
            public int Skipped;
            /// <summary>释放的字节数。</summary>
            public long FreedBytes;
            /// <summary>被扫描的分片根目录数。</summary>
            public int RootsScanned;

            public bool AnythingDone => Removed > 0;
        }

        /// <summary>清扫给定的全部分片根目录（含历史目录）。</summary>
        /// <param name="partsRoots">分片根目录集合；可为 null。</param>
        /// <param name="maxAgeDays">超过多少天没被触碰即视为孤儿；&lt;=0 时用默认值。</param>
        /// <param name="shouldStop">可选的取消回调：返回 true 表示外部要求中止（如程序正在退出）。</param>
        public static SweepResult Sweep(IEnumerable<string> partsRoots, int maxAgeDays,
            Func<bool> shouldStop = null)
        {
            if (maxAgeDays <= 0) maxAgeDays = DefaultMaxAgeDays;

            var result = new SweepResult();
            DateTime cutoff = DateTime.Now.AddDays(-maxAgeDays);

            foreach (string dir in EnumerateTargetDirs(partsRoots))
            {
                if (shouldStop != null && shouldStop())
                    break;

                result.RootsScanned++;
                SweepOneDir(dir, cutoff, ref result);
            }

            return result;
        }

        /// <summary>清扫默认落盘位置：下载目录下的 *.qparts（以及对应的 *.qmeta）。</summary>
        public static SweepResult SweepDefault(IEnumerable<string> downloadRoots, int maxAgeDays,
            Func<bool> shouldStop = null)
        {
            if (maxAgeDays <= 0) maxAgeDays = DefaultMaxAgeDays;
            var result = new SweepResult();
            DateTime cutoff = DateTime.Now.AddDays(-maxAgeDays);

            if (downloadRoots == null) return result;
            foreach (string raw in downloadRoots)
            {
                string root = (raw ?? "").Trim();
                if (root.Length == 0 || !SafeIsDir(root)) continue;
                result.RootsScanned++;

                string[] qpartsDirs;
                try
                {
                    qpartsDirs = Directory.GetDirectories(root, "*.qparts", SearchOption.AllDirectories);
                }
                catch
                {
                    continue;
                }

                foreach (string dir in qpartsDirs)
                {
                    if (shouldStop != null && shouldStop()) return result;
                    result.RootsScanned++;

                    // 有租约 → 整个目录（含旁边的 .qmeta）都保留。
                    if (PartsLease.IsProtected(dir, DateTime.UtcNow))
                    {
                        result.Skipped++;
                        continue;
                    }

                    SweepOneDir(dir, cutoff, ref result);

                    // 🚨 2026-10-28：先确认分片真的清干净了，再动 .qmeta。
                    if (StillHasParts(dir))
                    {
                        result.Skipped++;
                        continue;
                    }

                    string dest = dir.Substring(0, dir.Length - ".qparts".Length);
                    string meta = dest + ".qmeta";
                    try
                    {
                        if (File.Exists(meta) && File.GetLastWriteTime(meta) < cutoff)
                        {
                            long size = 0;
                            // 取不到 meta 文件大小按 0 计：大小只用于统计释放空间，清理动作照常执行
                            try { size = new FileInfo(meta).Length; } catch { }
                            File.Delete(meta);
                            result.Scanned++;
                            result.Removed++;
                            result.FreedBytes += size;
                        }

                        string metaBak = meta + ".bak";
                        if (File.Exists(metaBak) && File.GetLastWriteTime(metaBak) < cutoff)
                        {
                            long size = 0;
                            // 取不到 meta.bak 大小按 0 计：大小只用于统计释放空间，清理动作照常执行
                            try { size = new FileInfo(metaBak).Length; } catch { }
                            File.Delete(metaBak);
                            result.Scanned++;
                            result.Removed++;
                            result.FreedBytes += size;
                        }
                    }
                    catch (IOException) { result.Skipped++; }
                    catch (UnauthorizedAccessException) { result.Skipped++; }
                }
            }
            return result;
        }

        /// <summary>枚举需要清扫的目录 —— 先给每个根目录本身，再给它下面一层子目录 （分片根目录下的结构是 {root}\{slug}_{hash}\parts\，真正的分片在更深处）。</summary>
        private static IEnumerable<string> EnumerateTargetDirs(IEnumerable<string> partsRoots)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (partsRoots != null)
            {
                foreach (string raw in partsRoots)
                {
                    string root = (raw ?? "").Trim();
                    if (root.Length == 0) continue;

                    // 根目录本身（分片可能直接堆在这里）
                    if (seen.Add(root) && SafeIsDir(root))
                        yield return root;

                    // 一层子目录：{root}\{slug}_{hash}\parts 里的 parts，
                    // 以及 {root}\{slug}_{hash} 本身
                    foreach (string sub in SafeEnumerateDirs(root))
                    {
                        if (seen.Add(sub))
                            yield return sub;

                        string parts = Path.Combine(sub, "parts");
                        if (seen.Add(parts) && SafeIsDir(parts))
                            yield return parts;
                    }
                }
            }
        }

        /// <summary>目录里是否还留着分片文件（不含 .lease 租约与临时文件）。</summary>
        private static bool StillHasParts(string dir)
        {
            string[] names;
            try { names = Directory.GetFiles(dir); }
            catch { return true; }   // 读不到就当还有，宁可不删

            foreach (string full in names)
            {
                string name = Path.GetFileName(full);
                if (name.Length == 0) continue;
                if (name.Equals(".lease", StringComparison.OrdinalIgnoreCase)) continue;
                if (IsPartFile(full)) return true;
            }
            return false;
        }

        /// <summary>清扫单个目录里的过期分片文件。</summary>
        private static void SweepOneDir(string dir, DateTime cutoff, ref SweepResult result)
        {
            // 有未过期租约 → 整个目录跳过。暂停中的任务不写分片，mtime 会很快变旧；
            // 只看 mtime 会把“用户还想续传”的断点删掉。
            if (PartsLease.IsProtected(dir, DateTime.UtcNow))
            {
                result.Skipped++;
                return;
            }

            string[] names;
            try { names = Directory.GetFiles(dir); }
            catch { return; }   // 不存在/无权限 → 跳过

            foreach (string full in names)
            {
                if (!IsPartFile(full)) continue;
                result.Scanned++;

                try
                {
                    var fi = new FileInfo(full);
                    // mtime 比 cutoff 新 → 还在用（或刚用过），保留
                    if (fi.LastWriteTime >= cutoff) continue;

                    long size = 0;
                    // 取不到分片文件大小按 0 计：这次清扫照常删它，FreedBytes 少算这一份
                    try { size = fi.Length; } catch { }

                    // FileOptions.DeleteOnClose 的思路在这里不适用：我们需要"删不掉就跳过"。
                    try
                    {
                        File.Delete(full);
                        result.Removed++;
                        result.FreedBytes += size;
                    }
                    catch (IOException) { result.Skipped++; }
                    catch (UnauthorizedAccessException) { result.Skipped++; }
                }
                catch (IOException) { result.Skipped++; }
                catch (UnauthorizedAccessException) { result.Skipped++; }
            }
        }

        /// <summary>是不是分片文件。判据只认这四种：.partmeta、.qmeta（续传元数据）、 meta.json（自定义根目录下）、以及引擎真实的片名 p000000。</summary>
        private static bool IsPartFile(string fullPath)
        {
            string name = Path.GetFileName(fullPath);
            if (name.Length == 0) return false;

            if (name.EndsWith(".partmeta", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.EndsWith(".qmeta", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.Equals("meta.json", StringComparison.OrdinalIgnoreCase)) return true;

            // 🚨🚨 2026-11-14 修 issue #14：这里原本还有一句

            // 真实分片：p + 6 位数字（引擎按片序号命名，见 Split.cs 的 PartsPathOf）。
            if (IsPartSegmentName(name)) return true;
            return false;
        }

        /// <summary>是否是引擎的分片文件（p000000 形式：p + 6 位十进制）。</summary>
        private static bool IsPartSegmentName(string name)
        {
            if (name.Length != 7) return false;
            if (name[0] != 'p' && name[0] != 'P') return false;
            for (int i = 1; i < name.Length; i++)
            {
                char c = name[i];
                if (c < '0' || c > '9') return false;
            }
            return true;
        }

        private static bool SafeIsDir(string path)
        {
            try { return Directory.Exists(path); }
            catch { return false; }
        }

        private static IEnumerable<string> SafeEnumerateDirs(string root)
        {
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); }
            catch { yield break; }
            foreach (string d in dirs) yield return d;
        }
    }
}
