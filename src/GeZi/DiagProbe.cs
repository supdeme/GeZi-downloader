// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace GeZi
{
    /// <summary>现场诊断探针：把「用户报卡了」翻译成「谁卡了、卡多久、当时内存多少」。</summary>
    internal static class DiagProbe
    {
        /// <summary>界面多久没响应才算「卡」。</summary>
        private const int LagThresholdMs = 1500;

        /// <summary>往 UI 线程扔空操作时最多等多久；超时即视为「当前没在泵消息」。</summary>
        private const int ProbeTimeoutMs = 400;

        /// <summary>单个 UI 操作超过多久值得记一条。</summary>
        private const int SlowOpThresholdMs = 150;

        /// <summary>资源采样间隔。</summary>
        private const int SampleIntervalMs = 60 * 1000;

        /// <summary>最近慢操作的保留条数（卡顿报告里带出来）。</summary>
        private const int SlowOpHistory = 8;

        /// <summary>日志出口（由 MainWindow 挂到 LogDetail）。</summary>
        public static Action<string> Sink { get; set; }

        private static long _baseWorkingSetMb;
        private static long _peakWorkingSetMb;
        private static int _peakHandles;
        private static int _peakThreads;
        private static int _leakWarned;

        private static Dispatcher _dispatcher;
        private static int _started;
        private static Timer _resourceTimer;

        private static readonly object SlowLock = new object();
        private static readonly Queue<string> _slowOps = new Queue<string>(SlowOpHistory);

        /// <summary>启动探针。 必须是 UI 线程的调度器； 重复调用只生效一次（多窗口/重复初始化都安全）。</summary>
        public static void Start(Dispatcher dispatcher)
        {
            if (dispatcher == null) return;
            if (Interlocked.Exchange(ref _started, 1) != 0) return;

            _dispatcher = dispatcher;

            // 「累计分配」只有开了这个开关才有值。它回答的是「内存为什么涨」：
            try { AppDomain.MonitoringIsEnabled = true; } catch { }

            try
            {
                var lagThread = new Thread(LagWatch)
                {
                    IsBackground = true,
                    Name = "GeZi-DiagLag",
                };
                lagThread.Start();
            }
            catch
            {
                // 诊断线程起不来只是少一路卡顿采样，探针整体可选，主程序照常运行
            }

            try
            {
                // 先等 10 秒：启动阶段本身就有一次集中分配，先让它过去再取基线。
                _resourceTimer = new Timer(
                    _ => Report(DescribeResources()),
                    null, 10 * 1000, SampleIntervalMs);
            }
            catch
            {
                // 资源采样定时器建不起来只是少一路内存与句柄报告，不影响任何业务逻辑
            }
        }

        /// <summary>包住一个 UI 操作计时：超过阈值记一条，并把名字留给卡顿报告。</summary>
        public static void Measure(string name, Action action)
        {
            if (action == null) return;
            var sw = Stopwatch.StartNew();
            try
            {
                action();
            }
            finally
            {
                RecordSlow(name, sw.ElapsedMilliseconds);
            }
        }

        /// <summary>的带返回值版本。</summary>
        public static T Measure<T>(string name, Func<T> func)
        {
            if (func == null) return default(T);
            var sw = Stopwatch.StartNew();
            try
            {
                return func();
            }
            finally
            {
                RecordSlow(name, sw.ElapsedMilliseconds);
            }
        }

        /// <summary>一行资源快照（也用在诊断包的 info 里）。</summary>
        public static string DescribeResources()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                {
                    p.Refresh();
                    long wsMb = p.WorkingSet64 >> 20;
                    int handles = p.HandleCount;
                    int threadsNow = p.Threads.Count;

                    // 🚨 2026-12-05 用户要求「内存泄漏一定要盯住」：
                    //   只记当前值看不出趋势，所以维护「启动基线 / 峰值」，越线时告警一次。
                    if (_baseWorkingSetMb == 0) _baseWorkingSetMb = wsMb;
                    if (wsMb > _peakWorkingSetMb) _peakWorkingSetMb = wsMb;
                    if (handles > _peakHandles) _peakHandles = handles;
                    if (threadsNow > _peakThreads) _peakThreads = threadsNow;

                    // 判据：比启动基线多 1GB，或句柄超 6000，或线程超 600。
                    // 下载中连接多、句柄高是正常的，所以只在首次越线时提示一次。
                    if (Interlocked.Exchange(ref _leakWarned, 1) == 0
                        && (wsMb > _baseWorkingSetMb + 1024 || handles > 6000 || threadsNow > 600))
                    {
                        var leakSink = Sink;
                        if (leakSink != null)
                        {
                            try
                            {
                                leakSink("[警告] 资源越线：工作集 " + wsMb + "MB（启动 " + _baseWorkingSetMb
                                    + "MB，峰值 " + _peakWorkingSetMb + "MB），句柄 " + handles
                                    + "，线程 " + threadsNow + " —— 若持续上涨请导出诊断包");
                            }
                            catch
                            {
                                // 告警通道异常不能影响资源采样
                            }
                        }
                    }

                    var sb = new StringBuilder(160);
                    sb.Append("[资源] 工作集 ").Append(wsMb).Append("MB")
                      .Append(" 私有 ").Append(p.PrivateMemorySize64 >> 20).Append("MB")
                      .Append(" 托管堆 ").Append(GC.GetTotalMemory(false) >> 20).Append("MB")
                      .Append(" 累计分配 ").Append(AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize >> 20)
                      .Append("MB 句柄 ").Append(handles)
                      .Append(" 线程 ").Append(threadsNow)
                      .Append(" 峰值 ").Append(_peakWorkingSetMb).Append("MB/").Append(_peakHandles)
                      .Append('/').Append(_peakThreads)
                      .Append(" GC ").Append(GC.CollectionCount(0)).Append('/')
                      .Append(GC.CollectionCount(1)).Append('/')
                      .Append(GC.CollectionCount(2));
                    return sb.ToString();
                }
            }
            catch (Exception ex)
            {
                return "[资源] 采样失败: " + ex.GetType().Name;
            }
        }

        /// <summary>最近的慢操作（卡顿报告与诊断包用）；没有就返回空串。</summary>
        public static string DescribeRecentSlowOps()
        {
            lock (SlowLock)
            {
                if (_slowOps.Count == 0)
                    return "";
                var sb = new StringBuilder("；最近慢操作：");
                bool first = true;
                foreach (string s in _slowOps)
                {
                    if (!first) sb.Append("、");
                    sb.Append(s);
                    first = false;
                }
                return sb.ToString();
            }
        }

        private static void RecordSlow(string name, long ms)
        {
            if (ms < SlowOpThresholdMs)
                return;

            string text = name + " " + ms + "ms";
            lock (SlowLock)
            {
                if (_slowOps.Count >= SlowOpHistory)
                    _slowOps.Dequeue();
                _slowOps.Enqueue(text);
            }

            Report("[慢操作] " + text + "（UI 线程）");
        }

        /// <summary>看门狗：每 500ms 往 UI 线程扔一个空操作并与它对齐。</summary>
        private static void LagWatch()
        {
            bool lagging = false;
            long lagStartedAt = 0;

            while (true)
            {
                try
                {
                    if (_dispatcher == null || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
                        return;

                    try
                    {
                        // 🚨 2026-12-05：原来是 Invoke(priority, (Action)(() => {}), TimeSpan) ——
                        var probe = _dispatcher.InvokeAsync((Action)(() => { }),
                            DispatcherPriority.Send);
                        // Wait(TimeSpan) 返回 DispatcherOperationStatus（.NET Framework 签名），
                        // 不是 bool：Completed=已跑完，Executing=已经开始跑（都说明界面有响应）。
                        var probeStatus = probe.Wait(TimeSpan.FromMilliseconds(ProbeTimeoutMs));
                        if (probeStatus != DispatcherOperationStatus.Completed
                            && probeStatus != DispatcherOperationStatus.Executing)
                        {
                            // Abort 失败只是空委托留在队列里，下一次探测会重新入队；不能因清理失败而掩盖超时判断
                            try { probe.Abort(); } catch { }   // 探测用空委托，Abort 失败无副作用
                            throw new TimeoutException("UI 线程超过 " + ProbeTimeoutMs + "ms 无响应");
                        }

                        if (lagging)
                        {
                            long total = Environment.TickCount - lagStartedAt;
                            lagging = false;
                            Report("[卡顿] 界面恢复响应，本次共卡 "
                                + (total / 1000.0).ToString("0.0") + " 秒"
                                + DescribeRecentSlowOps());
                        }
                    }
                    catch (TimeoutException)
                    {
                        if (!lagging)
                        {
                            lagging = true;
                            lagStartedAt = Environment.TickCount;
                            Report("[卡顿] 界面超过 " + (LagThresholdMs / 1000.0).ToString("0.0")
                                + " 秒没响应（下载线程不受影响，正在下载的文件不会因此丢字节）"
                                + DescribeRecentSlowOps());
                        }
                    }
                }
                catch
                {
                    // 调度器关闭中/被释放：探针没有存在的意义了
                    return;
                }

                try { Thread.Sleep(500); } catch { return; }
            }
        }

        private static void Report(string msg)
        {
            try
            {
                var sink = Sink;
                if (sink != null)
                    sink(msg);
            }
            catch
            {
                // 探针不能因为日志通道出问题而影响主流程
            }
        }
    }
}
