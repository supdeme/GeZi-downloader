// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace GeZi
{
    /// <summary>边下边看用的**本地流代理**（F 方案）。</summary>
    internal static class LocalPlaybackServer
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Entry> Routes =
            new Dictionary<string, Entry>(StringComparer.Ordinal);

        private static HttpListener _listener;
        private static int _port;

        /// <summary>一次响应里最长连续等待下载的秒数（读到数据就重置）。</summary>
        private const int WaitSeconds = 30;

        /// <summary>探测/索引请求（读尾部索引、小范围探测）的等待上限。</summary>
        private const int ProbeWaitSeconds = 90;

        /// <summary>单次响应最多吐这么多字节。</summary>
        private const int MaxResponseBytes = 8 * 1024 * 1024;

        /// <summary>等这么久还没数据，就给那一片换一条直链。</summary>
        private const int NudgeAfterMs = 5000;

        private sealed class Entry
        {
            public string FilePath;
            /// <summary>[start, endInclusive] 这段数据现在能不能读。</summary>
            public Func<long, long, bool> IsReadable;
            /// <summary>从 from 起连续可读到哪（含）；一个字节都没有返回 from-1。</summary>
            public Func<long, long> ReadableEndFrom;
            /// <summary>文件是否已经下完（下完了就不必再等）。</summary>
            public Func<bool> IsFinished;
            /// <summary>播放器要读这段但还没下完：请把那一片提到队首。</summary>
            public Action<long, long> OnNeed;
            /// <summary>等太久还没数据：给那一片换一条直链。</summary>
            public Action<long> Nudge;
            /// <summary>播放器在读索引/探测区：登记索引优先（**不挪播放锚点**，2026-12-20 起播优化）。</summary>
            public Action<long, long> OnIndexNeed;
            /// <summary>等待下载时顺手刷盘（参数=超时毫秒），让「可读」与「在盘」口径一致。</summary>
            public Action<int> Flush;
            /// <summary>索引/探测小区间等满 1 秒：请引擎并行补齐这一小段（2026-12-20 救援通道）。</summary>
            public Action<long, long> Rescue;
            /// <summary>播放器已经读走的一段（2026-12-21 播放消费账本）：回看时这些区间必须能直接命中。</summary>
            public Action<long, long> OnConsumed;
            /// <summary>日志出口（可为 null）。</summary>
            public Action<string> Log;
            /// <summary>上次调用 OnNeed 的时刻（TickCount），用来节流。</summary>
            public int NeedAtTicks;
            /// <summary>本路由累计请求数（观测日志节流用）。</summary>
            public int RequestCount;
        }

        /// <summary>注册一个文件并返回可供播放器打开的 URL。</summary>
        public static string Register(string filePath,
            Func<long, long, bool> isReadable,
            Func<long, long> readableEndFrom,
            Func<bool> isFinished,
            Action<long, long> onNeed,
            Action<long> nudge,
            Action<string> log,
            Action<long, long> onIndexNeed = null,
            Action<int> flush = null,
            Action<long, long> rescue = null,
            Action<long, long> onConsumed = null)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return null;

            try
            {
                EnsureStarted();
            }
            catch
            {
                return null;
            }

            string token = Guid.NewGuid().ToString("N");
            lock (Gate)
            {
                Routes[token] = new Entry
                {
                    FilePath = filePath,
                    IsReadable = isReadable,
                    ReadableEndFrom = readableEndFrom,
                    IsFinished = isFinished,
                    OnNeed = onNeed,
                    Nudge = nudge,
                    OnIndexNeed = onIndexNeed,
                    Flush = flush,
                    Rescue = rescue,
                    OnConsumed = onConsumed,
                    Log = log,
                };
            }
            return "http://127.0.0.1:" + _port + "/play/" + token;
        }

        private static void EnsureStarted()
        {
            lock (Gate)
            {
                if (_listener != null)
                    return;

                int port = FindFreePort();
                var listener = new HttpListener();
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.IgnoreWriteExceptions = true;
                listener.Start();

                _listener = listener;
                _port = port;

                var thread = new Thread(() => Loop(listener)) { IsBackground = true, Name = "GeZi-PlaybackProxy" };
                thread.Start();
            }
        }

        private static int FindFreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            try
            {
                return ((IPEndPoint)probe.LocalEndpoint).Port;
            }
            finally
            {
                probe.Stop();
            }
        }

        /// <summary>只负责「取连接」，处理交给线程池 —— 一个请求卡在等待上不能拖住别的请求。</summary>
        private static void Loop(HttpListener listener)
        {
            while (true)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = listener.GetContext();
                }
                catch
                {
                    return;   // 监听器已关闭：正常退出
                }

                // 每个请求一个独立线程：代理的响应可能长时间挂着等下载，
                // 放进线程池会把池子耗光，之后的请求根本没人接。后台线程不挡进程退出。
                HttpListenerContext captured = ctx;
                var worker = new Thread(delegate ()
                {
                    try
                    {
                        Handle(captured);
                    }
                    catch
                    {
                        try { captured.Response.Abort(); } catch { }
                    }
                });
                worker.IsBackground = true;
                worker.Name = "GeZi-PlaybackStream";
                worker.Start();
            }
        }

        private static string ContentTypeFor(string path)
        {
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext))
                return "application/octet-stream";
            switch (ext.ToLowerInvariant())
            {
                case ".mp4":
                case ".m4v": return "video/mp4";
                case ".mkv": return "video/x-matroska";
                case ".webm": return "video/webm";
                case ".mov": return "video/quicktime";
                case ".avi": return "video/x-msvideo";
                case ".wmv": return "video/x-ms-wmv";
                case ".flv": return "video/x-flv";
                case ".ts": return "video/mp2t";
                case ".mp3": return "audio/mpeg";
                case ".flac": return "audio/flac";
                case ".m4a": return "audio/mp4";
                case ".aac": return "audio/aac";
                default: return "application/octet-stream";
            }
        }

        private static void Handle(HttpListenerContext ctx)
        {
            string raw = ctx.Request.Url.AbsolutePath;
            const string prefix = "/play/";
            if (!raw.StartsWith(prefix, StringComparison.Ordinal))
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Close();
                return;
            }

            string token = raw.Substring(prefix.Length);
            Entry entry;
            lock (Gate)
            {
                Routes.TryGetValue(token, out entry);
            }
            if (entry == null)
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Close();
                return;
            }

            long total;
            try
            {
                total = new FileInfo(entry.FilePath).Length;
            }
            catch
            {
                ctx.Response.StatusCode = 500;
                ctx.Response.Close();
                return;
            }

            long start = 0;
            long end = total - 1;
            bool partial = false;
            bool suffix = false;
            string rangeHeader = ctx.Request.Headers["Range"];

            if (!string.IsNullOrEmpty(rangeHeader) && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            {
                string spec = rangeHeader.Substring(6).Trim();
                int dash = spec.IndexOf('-');
                if (dash >= 0)
                {
                    string a = spec.Substring(0, dash).Trim();
                    string b = spec.Substring(dash + 1).Trim();
                    if (a.Length == 0)
                    {
                        // bytes=-N：最后 N 字节
                        long n;
                        if (long.TryParse(b, out n) && n > 0)
                        {
                            start = Math.Max(0, total - n);
                            partial = true;
                            suffix = true;
                        }
                    }
                    else
                    {
                        long s;
                        if (long.TryParse(a, out s))
                        {
                            start = s;
                            partial = true;
                            long e;
                            if (b.Length > 0 && long.TryParse(b, out e) && e >= s)
                                end = e;
                        }
                    }
                }
            }

            if (start < 0) start = 0;
            if (end >= total) end = total - 1;
            // 单次响应封顶 8 MB：open-ended 的 bytes=X- 不能一直吐到文件末尾，
            // 否则一个响应就把线程占死，拖动进度条之后新请求全排不上。
            if (end - start + 1 > MaxResponseBytes)
                end = start + MaxResponseBytes - 1;

            // 2026-12-20（起播优化）：探测/索引请求走独立通道，不挪播放锚点；等待上限也更长。
            bool probe = GeZi.Core.Support.PlaybackRange.IsProbe(start, end, total, suffix);
            int waitSeconds = probe ? ProbeWaitSeconds : WaitSeconds;
            DateTime reqStart = DateTime.UtcNow;
            long waitMs = 0;
            DateTime? firstByteAt = null;
            int reqNo;
            lock (Gate) { reqNo = ++entry.RequestCount; }
            // 2026-12-20：日志收敛——只记首个请求、探测/索引请求与超时，其余不逐条记。
            if (entry.Log != null && reqNo == 1)
                entry.Log("边下边看代理：请求 #" + reqNo + " [" + start + ", " + end + "] 类型="
                    + (probe ? "探测/索引" : "数据流") + "，等待上限 " + waitSeconds + " 秒");

            // 原来只要请求范围里有一处还没下到，整个响应就挂住等（最多 10 秒），
            if (entry.ReadableEndFrom != null)
            {
                try
                {
                    long avail = entry.ReadableEndFrom(start);
                    if (avail >= start && avail < end)
                        end = avail;
                    // avail < start：引擎说「这段还没有」——交给下面的等待循环按原节奏等，
                    // 不在这里提前失败（判据可能还没建立起来，提前断开会让能播的文件打不开）。
                }
                catch
                {
                    // 查询失败就按原范围走（退回旧行为：能读就吐、读不了就等）。
                }
            }

            if (start > end || total <= 0)
            {
                ctx.Response.StatusCode = 416;
                try { ctx.Response.AddHeader("Content-Range", "bytes */" + total); } catch { }
                ctx.Response.Close();
                return;
            }

            var resp = ctx.Response;
            resp.StatusCode = partial ? 206 : 200;
            resp.ContentType = ContentTypeFor(entry.FilePath);
            try
            {
                resp.AddHeader("Accept-Ranges", "bytes");
                if (partial)
                    resp.AddHeader("Content-Range", "bytes " + start + "-" + end + "/" + total);
            }
            catch { }
            resp.ContentLength64 = end - start + 1;

            FileStream fs = null;
            try
            {
                fs = new FileStream(entry.FilePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.RandomAccess);

                long pos = start;
                var buffer = new byte[64 * 1024];
                var stream = resp.OutputStream;
                var deadline = DateTime.UtcNow.AddSeconds(waitSeconds);
                bool reportedWait = false;
                DateTime lastNudge = DateTime.UtcNow;
                DateTime lastFlush = DateTime.UtcNow;
                DateTime stallStart = DateTime.UtcNow;
                DateTime lastRescue = DateTime.MinValue;

                while (pos <= end)
                {
                    int want = (int)Math.Min(buffer.Length, end - pos + 1);

                    // 还没下载到这一段：等下载追上（播放器表现为「缓冲中」）。
                    while (!entry.IsReadable(pos, pos + want - 1))
                    {
                        if (entry.IsFinished != null && entry.IsFinished())
                            throw new IOException("文件已结束但数据缺失");

                        // 请引擎优先补这一片：数据流挪播放锚点，探测/索引走独立通道（2026-12-20）。
                        int now = Environment.TickCount;
                        if (now - entry.NeedAtTicks > 500 || now < entry.NeedAtTicks)
                        {
                            entry.NeedAtTicks = now;
                            if (probe)
                            {
                                if (entry.OnIndexNeed != null)
                                {
                                    try { entry.OnIndexNeed(pos, pos + want - 1); } catch { }
                                }
                            }
                            else if (entry.OnNeed != null)
                            {
                                entry.OnNeed(pos, pos + want - 1);
                            }
                            if (!reportedWait && entry.Log != null && probe)
                            {
                                reportedWait = true;
                                entry.Log("边下边看代理：等待下载到 " + pos + "，已请求优先补齐该片（索引区）");
                            }
                        }

                        // 每 2 秒可重复换链（原来每次卡顿只换一次；慢链按 Range 限速，多换几次才有快链）。
                        if (entry.Nudge != null
                            && (DateTime.UtcNow - lastNudge).TotalMilliseconds >= NudgeAfterMs)
                        {
                            lastNudge = DateTime.UtcNow;
                            try { entry.Nudge(pos); } catch { }
                        }

                        // 等待时顺手刷盘：可读判据是「已交给落盘层」，不刷盘可能读到预分配的全零。
                        if (entry.Flush != null
                            && (DateTime.UtcNow - lastFlush).TotalMilliseconds >= 500)
                        {
                            lastFlush = DateTime.UtcNow;
                            try { entry.Flush(200); } catch { }
                        }

                        // 🚨 2026-12-21 扩到数据流：夸克单连接约 51KB/s，头部洞钉在一条慢连接上，
                        int rescueAfterMs = probe ? 1000 : 2000;
                        if (entry.Rescue != null
                            && (DateTime.UtcNow - stallStart).TotalMilliseconds >= rescueAfterMs
                            && (DateTime.UtcNow - lastRescue).TotalMilliseconds >= rescueAfterMs)
                        {
                            lastRescue = DateTime.UtcNow;
                            try { entry.Rescue(pos, pos + want - 1); } catch { }
                        }

                        if (DateTime.UtcNow > deadline)
                        {
                            if (entry.Log != null)
                                entry.Log("边下边看代理：等待 " + waitSeconds + " 秒仍未下到 " + pos
                                    + "（" + (probe ? "探测/索引" : "数据流") + "），断开让播放器重试");
                            throw new IOException("等待下载超时");
                        }
                        Thread.Sleep(50);
                        waitMs += 50;
                    }

                    // 只要数据在流动就重置超时：慢速但不断流的场景不该被掐断。
                    deadline = DateTime.UtcNow.AddSeconds(waitSeconds);
                    lastNudge = DateTime.UtcNow;
                    stallStart = DateTime.UtcNow;
                    lastRescue = DateTime.MinValue;

                    fs.Seek(pos, SeekOrigin.Begin);
                    int read = fs.Read(buffer, 0, want);
                    if (read <= 0)
                        break;

                    stream.Write(buffer, 0, read);
                    stream.Flush();
                    long consumedFrom = pos;
                    pos += read;

                    // 2026-12-21：记下播放器读走的区间 —— 回看时下载器要优先补齐这些洞。
                    if (entry.OnConsumed != null)
                    {
                        try { entry.OnConsumed(consumedFrom, pos - 1); } catch { }
                    }

                    if (firstByteAt == null)
                    {
                        firstByteAt = DateTime.UtcNow;
                        if (entry.Log != null && (reqNo == 1 || probe))
                            entry.Log("边下边看代理：请求 #" + reqNo + " 首字节 "
                                + (int)(firstByteAt.Value - reqStart).TotalMilliseconds + " ms");
                    }
                }
            }
            catch
            {
                if (entry.Log != null && probe)
                    entry.Log("边下边看代理：请求 #" + reqNo + " 异常断开 [" + start + ", " + end
                        + "]，累计等待 " + waitMs + " ms");
                try { ctx.Response.Abort(); } catch { }
                return;
            }
            finally
            {
                if (fs != null)
                {
                    try { fs.Dispose(); } catch { }
                }
            }

            try { resp.Close(); } catch { }

            if (entry.Log != null && probe)
                entry.Log("边下边看代理：请求 #" + reqNo + " 完成 [" + start + ", " + end
                    + "]，累计等待 " + waitMs + " ms");
        }
    }
}
