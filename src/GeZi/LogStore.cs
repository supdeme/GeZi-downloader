using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace GeZi
{
    /// <summary>运行日志的**落盘**部分。</summary>
    internal static class LogStore
    {
        /// <summary>日志文件上限 4MB（约 3~4 万行），够翻很久，又不会无限长。</summary>
        private const long MaxBytes = 4L * 1024 * 1024;

        /// <summary>启动时最多恢复的行数 —— 与界面上限一致，多了也是白读。</summary>
        public const int MaxRestoreLines = 2000;

        private static readonly object Gate = new object();

        private static string _path;
        private static bool _pathResolved;

        /// <summary>长期持有的写句柄（见 里 2026-12-04 的说明）。</summary>
        private static FileStream _writerStream;
        private static StreamWriter _writer;
        private static string _writerPath;

        /// <summary>最后一次写入的时刻（UTC），给空闲放句柄用。</summary>
        private static DateTime _lastWriteUtc;

        /// <summary>空闲多久就放下句柄。见 的说明。</summary>
        private static readonly TimeSpan IdleReleaseAfter = TimeSpan.FromSeconds(2);

        /// <summary>空闲放句柄的巡检定时器（首次打开句柄时创建）。</summary>
        private static System.Threading.Timer _idleTimer;

        /// <summary>关掉写句柄。滚动/归档/清空/删除之前**必须**先调，否则文件被自己占着。</summary>
        private static void CloseWriterLocked()
        {
            if (_writer == null && _writerStream == null) return;
            // 关句柄失败没有可做的事：文件可能已被外部删除、磁盘可能已掉线。
            // 也不能在这里写日志 —— Append 的失败分支会调回本方法，日志会自激。
            try { _writer?.Dispose(); } catch { /* 静默：见上 */ }
            try { _writerStream?.Dispose(); } catch { /* 静默：见上 */ }
            _writer = null;
            _writerStream = null;
            _writerPath = null;
        }

        /// <summary>巡检：闲下来就把句柄放掉，让别的程序能打开日志。</summary>
        private static void EnsureIdleTimerLocked()
        {
            if (_idleTimer != null) return;
            try
            {
                _idleTimer = new System.Threading.Timer(_ => ReleaseIfIdle(), null,
                    TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
            }
            catch { /* 创建不出来就算了：句柄一直攥着，功能不变，只是别人读不到 */ }
        }

        /// <summary>真正放句柄的地方（定时器回调）。</summary>
        private static void ReleaseIfIdle()
        {
            try
            {
                lock (Gate)
                {
                    if (_writer == null) return;
                    if (DateTime.UtcNow - _lastWriteUtc < IdleReleaseAfter) return;
                    CloseWriterLocked();
                }
            }
            catch { /* 定时器回调不能抛：放句柄失败下轮再试 */ }
        }

        /// <summary>确保写句柄指向 ；失败返回 false（这一行丢掉）。</summary>
        private static bool EnsureWriterLocked(string path)
        {
            if (_writer != null && string.Equals(_writerPath, path, StringComparison.OrdinalIgnoreCase))
                return true;

            CloseWriterLocked();
            try
            {
                // 2026-12-04 实测确认过这三种行为：共享读写读 OK、File.ReadAllText 失败、
                // 删除/改名失败。所以句柄不能一直攥着 —— 见下面的空闲释放：
                _writerStream = new FileStream(path, FileMode.Append, FileAccess.Write,
                                               FileShare.ReadWrite);
                _writer = new StreamWriter(_writerStream, new UTF8Encoding(false));
                _writerPath = path;
                _lastWriteUtc = DateTime.UtcNow;
                EnsureIdleTimerLocked();
                return true;
            }
            catch
            {
                CloseWriterLocked();
                return false;
            }
        }

        /// <summary>日志文件路径：优先与 config 同目录，取不到就退回 LocalAppData。</summary>
        public static string FilePath
        {
            get
            {
                if (_pathResolved) return _path;
                lock (Gate)
                {
                    if (_pathResolved) return _path;
                    try
                    {
                        string dir = Path.GetDirectoryName(SettingsStore.FilePath);
                        _path = Path.Combine(dir, "GeZi.log");
                    }
                    catch
                    {
                        try { _path = Path.Combine(Util.GetLocalAppDataDir(), "GeZi.log"); }
                        catch { _path = null; }
                    }
                    _pathResolved = true;
                    return _path;
                }
            }
        }

        /// <summary>追加一行（不含换行，内部补）。</summary>
        /// <summary>2026-12-26：日志改后台队列写盘 —— UI/下载线程只入队，不再被同步 Flush 拖慢。</summary>
        private static readonly ConcurrentQueue<string> _pending = new ConcurrentQueue<string>();
        private static readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private static readonly object _threadGate = new object();
        private static Thread _writerThread;

        /// <summary>追加一行（不含换行，内部补）。只入队，由后台线程批量写盘。</summary>
        public static void Append(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _pending.Enqueue(line);
            EnsureWriterThread();
            _wake.Set();
        }

        private static void EnsureWriterThread()
        {
            if (_writerThread != null) return;
            lock (_threadGate)
            {
                if (_writerThread != null) return;
                var t = new Thread(WriterLoop) { IsBackground = true, Name = "GeZi.LogWriter" };
                _writerThread = t;
                t.Start();
            }
        }

        private static void WriterLoop()
        {
            var batch = new List<string>(64);
            while (true)
            {
                try
                {
                    _wake.WaitOne(200);
                    batch.Clear();
                    string line;
                    while (batch.Count < 64 && _pending.TryDequeue(out line))
                        batch.Add(line);
                    if (batch.Count > 0)
                        WriteBatch(batch);
                }
                catch
                {
                    // 后台写线程不能死：任何异常都吞掉，下一轮继续。
                }
            }
        }

        private static void WriteBatch(List<string> lines)
        {
            string path = FilePath;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                lock (Gate)
                {
                    // 2026-12-04（针对「软件卡死」）：原来每写一行都 `new FileInfo().Length`
                    if (++_linesSinceRoll >= PerLineSizeCheckEveryLines)
                    {
                        _linesSinceRoll = 0;
                        RollIfTooBig(path);
                    }

                    // 2026-12-04：句柄长期持有，不再一行一次 open/close。
                    if (!EnsureWriterLocked(path)) return;
                    try
                    {
                        for (int i = 0; i < lines.Count; i++)
                        {
                            _writer.Write(lines[i]);
                            _writer.Write(Environment.NewLine);
                        }
                        // 批量写完再 Flush 一次（原来每行一次 Flush）。
                        _writer.Flush();
                        _lastWriteUtc = DateTime.UtcNow;
                    }
                    catch
                    {
                        // 磁盘满 / 文件被外部删掉 / 句柄失效：丢掉这一批，关掉句柄，
                        // 下一批重新打开（拿不到就继续丢，绝不影响下载）。
                        CloseWriterLocked();
                    }
                }
            }
            catch
            {
                // 日志是纯诊断副作用，任何失败都不能抛回调用方。
            }
        }

        /// <summary>退出前把队列里剩下的日志写完（最多等 2 秒）。</summary>
        public static void Flush()
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!_pending.IsEmpty && sw.ElapsedMilliseconds < 2000)
                {
                    _wake.Set();
                    Thread.Sleep(20);
                }
                lock (Gate)
                {
                    try { _writer?.Flush(); } catch { /* 退出路径：刷盘失败不影响退出 */ }
                }
            }
            catch
            {
                // 退出路径：刷盘失败不影响退出。
            }
        }

        /// <summary>日志保留时长（小时）—— 用户 2026-11-07 拍板：只保存 24 小时。</summary>
        private const int KeepHours = 24;

        /// <summary>磁盘上最多保留的日志文件份数（当前正在写的 + 归档）。</summary>
        private const int KeepFiles = 2;

        /// <summary>🚨 2026-11-07 落实「日志只保留一天」：跨零点归档当前文件。</summary>
        public static void ArchiveIfCrossedDay()
        {
            try
            {
                string cur = FilePath;
                if (string.IsNullOrEmpty(cur) || !File.Exists(cur)) return;
                lock (Gate)
                {
                    var fi = new FileInfo(cur);
                    if (!fi.Exists || fi.Length == 0) return;
                    if (fi.LastWriteTime.Date >= DateTime.Today) return;   // 今天写的，不动

                    // 改名之前必须放下写句柄：Windows 上被我们自己占着的文件 move 不掉
                    CloseWriterLocked();

                    string stamp = fi.LastWriteTime.ToString("yyyyMMdd");
                    string dir = Path.GetDirectoryName(cur);
                    string archive = Path.Combine(dir, "GeZi-" + stamp + ".log");
                    try
                    {
                        if (File.Exists(archive))
                        {
                            // 同名归档已存在（例如同一天里重装过）：内容并进去，不覆盖丢日志
                            File.AppendAllText(archive, Environment.NewLine + File.ReadAllText(cur));
                            File.Delete(cur);
                        }
                        else
                        {
                            File.Move(cur, archive);
                        }
                    }
                    catch
                    {
                        // 文件被记事本/诊断包占用 —— 静默跳过，下次启动再归档。
                        // 绝不因归档失败影响启动，更不删用户正在看的文件。
                    }
                }
            }
            catch
            {
                // 归档失败只影响历史日志整理，启动流程继续；下次启动 ArchiveIfCrossedDay 会再试
            }
        }


        /// <summary>清理过期日志 —— 两条判据**同时**生效，先删超龄的，再按份数配额兜底。</summary>
        public static void PurgeOldLogs()
        {
            // 🚨 2026-11-07：先按天归档当前 GeZi.log（否则它永远跳过、永远不超期），
            ArchiveIfCrossedDay();
            try
            {
                string cur = FilePath;
                if (string.IsNullOrEmpty(cur)) return;
                string dir = Path.GetDirectoryName(cur);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

                // 判据一：滚动窗口（不是日历天，见 KeepHours 说明）
                DateTime cutoff = DateTime.Now.AddHours(-KeepHours);
                string[] files;
                try { files = Directory.GetFiles(dir, "GeZi*.log"); }
                catch { return; }

                int removed = 0;
                var survivors = new List<FileInfo>();

                // 第一轮：删超龄的，同时收集活下来的（配额要用）
                foreach (string p in files)
                {
                    try
                    {
                        // 绝不删当前正在写的那个
                        if (string.Equals(p, cur, StringComparison.OrdinalIgnoreCase))
                            continue;
                        var fi = new FileInfo(p);
                        if (!fi.Exists) continue;
                        if (fi.LastWriteTime < cutoff)
                        {
                            fi.Delete();
                            removed++;
                            continue;
                        }
                        survivors.Add(fi);
                    }
                    catch
                    {
                        // 被占用 / 权限不足 —— 静默跳过，下次再试
                    }
                }

                // 判据二：时间判据兜不住的（同一天堆多份、重装、时间被改），
                //        按份数配额掐掉最旧的，给当前文件留出一个名额。
                try
                {
                    int keepArchived = KeepFiles - 1;   // 当前 GeZi.log 占 1 份
                    if (keepArchived < 0) keepArchived = 0;
                    if (survivors.Count > keepArchived)
                    {
                        survivors.Sort((a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
                        for (int i = keepArchived; i < survivors.Count; i++)
                        {
                            try
                            {
                                survivors[i].Delete();
                                removed++;
                            }
                            catch
                            {
                                // 文件被占用或权限不足时跳过这一个，余下的继续删；下次清理还会再试
                            }
                        }
                    }
                }
                catch
                {
                    // survivors 是内存列表，排序与删除都不会抛，这里只是不让份数配额兜底影响启动
                }

                if (removed > 0)
                {
                    try
                    {
                        Append("[日志] 已清理 " + removed + " 个过期日志文件（保留最近 "
                               + KeepHours + " 小时、最多 " + KeepFiles + " 份）");
                    }
                    catch
                    {
                        // 清理结果只是通知，写不进日志不影响已完成的删除
                    }
                }
            }
            catch
            {
                // 清理失败不影响运行；主窗口每 6 小时的定时器会再调一次
            }
        }


        /// <summary>超过上限就把文件读后半段重写（近似"截掉最早的一半"）。</summary>
        /// <summary>距上次检查文件大小的行数（见 的说明）。</summary>
        private static int _linesSinceRoll;

        /// <summary>每写这么多行才 stat 一次日志文件大小。</summary>
        private const int PerLineSizeCheckEveryLines = 200;

        private static void RollIfTooBig(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= MaxBytes) return;

                // 自己正拿着写句柄：先关掉，否则下面 FileMode.Create 会跟自己打架，
                // 而且旧的写位置在截断后已经失效。
                CloseWriterLocked();

                long keep = MaxBytes / 2;
                long start = fi.Length - keep;
                byte[] buf;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(start, SeekOrigin.Begin);
                    buf = new byte[keep];
                    int read = 0, n;
                    while (read < buf.Length && (n = fs.Read(buf, read, buf.Length - read)) > 0)
                        read += n;
                    if (read < buf.Length) Array.Resize(ref buf, read);
                }
                // 从下一个换行处开始，避免第一行是半截
                int skip = 0;
                while (skip < buf.Length && buf[skip] != (byte)'\n') skip++;
                if (skip < buf.Length) skip++;
                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    fs.Write(buf, skip, buf.Length - skip);
                }
            }
            catch
            {
                // 截断失败时文件继续增长，每 200 行再试一次；日志写入本身已在 Append 里兜底
            }
        }

        /// <summary>读文件尾部最多 行（启动时灌回界面用）。</summary>
        public static List<string> LoadTail(int maxLines)
        {
            var lines = new List<string>();
            string path = FilePath;
            if (string.IsNullOrEmpty(path)) return lines;
            try
            {
                if (!File.Exists(path)) return lines;
                if (maxLines <= 0) maxLines = MaxRestoreLines;

                // 最多只倒读 2MB，避免文件很大时启动变慢
                const int maxScan = 2 * 1024 * 1024;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    long start = Math.Max(0, len - maxScan);
                    fs.Seek(start, SeekOrigin.Begin);
                    byte[] buf = new byte[len - start];
                    int read = 0, n;
                    while (read < buf.Length && (n = fs.Read(buf, read, buf.Length - read)) > 0)
                        read += n;

                    string text = Encoding.UTF8.GetString(buf, 0, read);
                    // 若从中间切进来，第一行是半截 → 丢掉
                    if (start > 0)
                    {
                        int nl = text.IndexOf('\n');
                        text = nl >= 0 ? text.Substring(nl + 1) : string.Empty;
                    }
                    var all = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                    int from = Math.Max(0, all.Length - maxLines);
                    for (int i = from; i < all.Length; i++)
                    {
                        if (all[i].Length > 0) lines.Add(all[i]);
                    }
                }
            }
            catch
            {
                // 读不到就返回空列表，界面从空日志启动；下次启动会重新读
            }
            return lines;
        }

        /// <summary>清空日志文件（界面上「清空日志」用；目前没有入口，留给后续）。</summary>
        public static void Clear()
        {
            string path = FilePath;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                lock (Gate)
                {
                    // 句柄在自己手上时删不掉（Windows 语义），先放下
                    CloseWriterLocked();
                    if (File.Exists(path)) File.Delete(path);
                }
            }
            catch
            {
                // 文件被占用时删不掉，Append 下次打开会继续写同一个文件；写句柄已先放下
            }
        }
    }
}
