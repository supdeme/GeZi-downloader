// GeZi —— 多网盘下载器 (Multi-cloud downloader)

// MainWindow partial（2026-10-24）

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;   // ToggleButton（续传列表的真复选框）
using System.Windows.Data;                  // Binding（同上）
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;   // RenderTargetBitmap（主题切换的双快照）
using System.Windows.Threading;
using GeZi.Core.Api;
using GeZi.DownloadEngine;
using GeZi.Core.Models;
using GeZi.Core.Support;
using GeZi.DownloadEngine.Storage;
using GeZi.DownloadEngine.Planning;
using GeZi.Services;
using System.Text.RegularExpressions;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using SelectionMode = System.Windows.Controls.SelectionMode;
using MessageBox = System.Windows.MessageBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Run = System.Windows.Documents.Run;
using TextTrimming = System.Windows.TextTrimming;
using DiagClock = System.Diagnostics.Stopwatch;
using GeZi.Providers;
using GeZi.Providers.Quark;
using GeZi.Providers.Uc;
using GeZi.Providers.Aliyun;
using GeZi.Providers.Xunlei;
using GeZi.Providers.Shared;
using GeZi.Providers.Qr;
using ShapePath = System.Windows.Shapes.Path;   // 避免与 System.IO.Path 撞名

namespace GeZi
{
    public partial class MainWindow : Window
    {
        /// <summary>独立运行日志窗口（按需创建，关闭后置空；日志照常收进 _logAll）。</summary>
        private LogWindow _logWindow;
        /// <summary>🚨 2026-11-07：引擎侧重复日志抑制器。</summary>
        private readonly Dictionary<string, int> _logDupCount = new Dictionary<string, int>();
        private readonly Dictionary<string, DateTime> _logDupSince = new Dictionary<string, DateTime>();

        /// <summary>去重字典的 key 上限（2026-12-04 优化），超过就整体清空一次。</summary>
        private const int MaxDupKeys = 2048;
        private readonly object _logDupGate = new object();
        private static readonly TimeSpan LogDupWindow = TimeSpan.FromSeconds(8);

        /// <summary>把一条日志归一成模板键：抹掉数字、分片 ID、十六进制串，保留中文骨架。</summary>
        private static string LogDupKey(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return "";
            string s = Regex.Replace(msg, @"[0-9a-fA-F]{6,}", "H");
            s = Regex.Replace(s, @"\d+", "N");
            return s.Length > 120 ? s.Substring(0, 120) : s;
        }

        /// <summary>这些是结果性信息，重复也必须每条都显示，不参与抑制。</summary>
        private static bool LogDupExempt(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return true;
            return msg.IndexOf("全部完成", StringComparison.Ordinal) >= 0
                || msg.IndexOf("下载完成", StringComparison.Ordinal) >= 0
                || msg.IndexOf("已成功删除", StringComparison.Ordinal) >= 0
                || msg.IndexOf("删除并移除", StringComparison.Ordinal) >= 0
                || msg.IndexOf("已丢弃", StringComparison.Ordinal) >= 0
                || msg.IndexOf("任务已全部结束", StringComparison.Ordinal) >= 0
                || msg.IndexOf("收尾长度核对", StringComparison.Ordinal) >= 0
                || msg.IndexOf("内容校验", StringComparison.Ordinal) >= 0
                || msg.IndexOf("哈希复核", StringComparison.Ordinal) >= 0
                || msg.IndexOf("连接租约", StringComparison.Ordinal) >= 0;
        }

        /// <summary>日志**入队**，不直接写控件 —— 由 攒批刷入 LogBox。</summary>
        private void Log(string msg)
        {
            // 🚨2026-11-07：仅抑制白名单高频过程日志。
            if (IsDuplicateCandidate(msg))
            {
                string key = "ui:" + LogDupKey(msg);
                bool emit = false;
                string summary = null;
                lock (_logDupGate)
                {
                    // 2026-12-04：去重字典只增不减。
                    if (_logDupSince.Count > MaxDupKeys)
                    {
                        _logDupSince.Clear();
                        _logDupCount.Clear();
                    }

                    DateTime now = DateTime.UtcNow;
                    DateTime since;
                    if (!_logDupSince.TryGetValue(key, out since))
                    {
                        _logDupSince[key] = now;
                        _logDupCount[key] = 0;
                        emit = true;
                    }
                    else if ((now - since) >= TimeSpan.FromSeconds(45))
                    {
                        int n;
                        _logDupCount.TryGetValue(key, out n);
                        _logDupSince[key] = now;
                        _logDupCount[key] = 0;
                        emit = true;
                        if (n > 0) summary = "（同类 " + n + " 条已合并）";
                    }
                    else
                    {
                        int n;
                        _logDupCount.TryGetValue(key, out n);
                        _logDupCount[key] = n + 1;
                    }
                }
                if (summary != null) EnqueueLog(summary, detail: false);
                if (!emit) return;
            }
            EnqueueLog(msg, detail: false);
        }

        /// <summary>**诊断级**：只进诊断包（GeZi.log），「简单」和「详细」两个视图都不显示。</summary>
        private static bool IsDiagnosticOnly(string msg)
        {
            // 2026-12-05：判据归 GeZi.Core.Support.LogClassify。
            return GeZi.Core.Support.LogClassify.IsDiagnosticOnly(msg);
        }

        /// <summary>只有 White-list 之外的内容参与合并 —— 结果性信息（完成/删除/校验）重复也每条都留。</summary>
        private static bool IsDuplicateCandidate(string msg)
        {
            return !string.IsNullOrEmpty(msg) && !LogDupExempt(msg);
        }

        /// <summary>专业级日志：过程细节与内部状态（目录加载/缓存命中、连接分配、转存清理、 内部等待、界面小故障…）。</summary>
        private void LogDetail(string msg)
        {
            EnqueueLog(msg, detail: true);
        }

        /// <summary>这个网盘**当前允许**的并发天花板。</summary>
        private int MaxParallelFor(PanKind kind)
        {
            // 2026-12-05：判据归 DownloadPolicy。
            return UiPolicy.MaxParallelFor();
        }

        /// <summary>2026-11-05：这个网盘**实际**可用的并发连接数。</summary>
        private int ThreadsFor(PanKind kind)
        {
            return UiPolicy.ThreadsFor(kind);
        }

        /// <summary>全场总速上限（字节/秒）。</summary>
        private long TotalSpeedCapBytes
        {
            get { return UiPolicy.TotalSpeedCapBytes; }
        }

        /// <summary>🚨 2026-11-07：这个网盘的**默认**并发连接数（不看 per-pan 覆盖）。</summary>
        private int DefaultThreadsFor(PanKind kind)
        {
            return UiPolicy.DefaultThreadsFor(kind);
        }

        /// <summary>读取某网盘单独配置的 per-pan 覆盖值；0 = 无覆盖（回落默认基准）。</summary>
        private int ThreadsOverrideFor(PanKind kind)
        {
            return UiPolicy.ThreadsOverrideFor(kind);
        }

        /// <summary>每个网盘的「慢连接」绝对下限（字节/秒）。</summary>
        private static long SlowFloorFor(PanKind kind)
        {
            return DownloadPolicy.SlowFloorFor(kind);
        }

        /// <summary>引擎调试日志落盘的每秒上限。</summary>
        private const int DebugLogPerSecond = 200;

        private int _debugLogSecond;
        private int _debugLogCount;
        private int _debugLogDropped;

        /// <summary>把引擎的 [调试] 级日志写进 GeZi.log（不进界面），并做硬限流。</summary>
        private void AppendEngineDebugToDisk(string msg)
        {
            try
            {
                int now = Environment.TickCount / 1000;
                if (Volatile.Read(ref _debugLogSecond) != now)
                {
                    Interlocked.Exchange(ref _debugLogSecond, now);
                    Interlocked.Exchange(ref _debugLogCount, 0);
                    int dropped = Interlocked.Exchange(ref _debugLogDropped, 0);
                    if (dropped > 0)
                    {
                        FileLog.Write(GeZi.Core.Support.LogLevel.Trace,
                            "（上一秒有 " + dropped + " 条引擎调试日志因限流 "
                            + DebugLogPerSecond + " 条/秒被丢弃）");
                    }
                }

                if (Interlocked.Increment(ref _debugLogCount) > DebugLogPerSecond)
                {
                    Interlocked.Increment(ref _debugLogDropped);
                    return;
                }

                FileLog.Write(GeZi.Core.Support.LogLevel.Trace, msg);
            }
            catch
            {
                // 落盘失败不影响下载
            }
        }

        /// <summary>来自下载工作线程的日志。</summary>
        private void LogFromWorker(string msg)
        {
            // 🚨引擎「调试」级不上屏。
            // ⚠️2026-11-06：标签中文化，判据改 [调试]。
            if (msg != null && (msg.StartsWith("[调试]", StringComparison.Ordinal)
                                || msg.StartsWith("[debug]", StringComparison.Ordinal)))
            {
                AppendEngineDebugToDisk(msg);
                return;
            }

            // 🚨2026-11-07：重复抑制仅专业级。
            if (!LogDupExempt(msg))
            {
                string key = LogDupKey(msg);
                bool emit = false;
                string summary = null;
                lock (_logDupGate)
                {
                    DateTime now = DateTime.UtcNow;
                    DateTime since;
                    if (!_logDupSince.TryGetValue(key, out since))
                    {
                        _logDupSince[key] = now;
                        _logDupCount[key] = 0;
                        emit = true;                    // 窗口内第一条，正常显示
                    }
                    else if ((now - since) >= LogDupWindow)
                    {
                        int n;
                        _logDupCount.TryGetValue(key, out n);
                        _logDupSince[key] = now;
                        _logDupCount[key] = 0;
                        emit = true;                    // 新一轮的第一条
                        if (n > 0)
                            summary = "（同类 " + n + " 条已合并）";
                    }
                    else
                    {
                        int n;
                        _logDupCount.TryGetValue(key, out n);
                        _logDupCount[key] = n + 1;       // 抑制，仅计数
                    }
                }
                if (summary != null)
                    EnqueueLog(summary, detail: true);
                if (!emit)
                    return;
            }

            // 内核过程算专业级；日常只看结果（OnTaskUpdate）。
            EnqueueLog(msg, detail: true);
        }

        /// <summary>把攒下的日志一次性刷进 LogBox（由定时器在 UI 线程上调用）。</summary>
        private void FlushLogs()
        {
            // 🚨队列空≠已重建：上轮 dirty 仍留旧内容。
            if (_logQueue.IsEmpty && !_logViewDirty)
                return;

            var sb = new StringBuilder();
            LogLine item;
            int n = 0;
            // 单次 500 条。
            while (n < 500 && _logQueue.TryDequeue(out item))
            {
                _logAll.Add(item);   // 全量历史始终收（切「详细」要能补显）
                // 诊断级不上屏，专业级仅详细。
                if (!item.Trace && (_logVerbose || !item.Detail))
                {
                    sb.Append(item.Text).Append(Environment.NewLine);
                }
                n++;
            }

            // 先内存裁剪（或报重建）
            bool trimmed = TrimLogLines();

            // 🚨2026-11-22：AppendText 致行无限增长，
            if (!_logViewDirty && _logAll.Count - _logRenderedCount >= 200)
                _logViewDirty = true;

            if (!IsLogViewOnScreen())
            {
                // 日志窗口没开/最小化：只保留内存历史，打开时整体重建。
                _logViewDirty = true;
                return;
            }

            if (trimmed || _logViewDirty)
            {
                // 整体重建省一个数量级。
                RebuildLogBox();
                return;
            }

            if (sb.Length > 0 && _logWindow != null)
            {
                // 可见时仅增量几百行。
                _logWindow.AppendText(sb.ToString());
            }
        }

        /// <summary>日志窗口此刻是否**真的在屏幕上被人看着**。</summary>
        private bool IsLogViewOnScreen()
        {
            try
            {
                return _logWindow != null && _logWindow.IsViewOnScreen;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>日志超过 时，从头部砍掉多余的整行。</summary>
        /// <returns>true = 确实砍掉了行（视图需要重建）；false = 没动。</returns>
        private bool TrimLogLines()
        {
            try
            {
                if (_logAll.Count <= LogMaxLines)
                    return false;
                // 一次腾一批。
                int target = LogMaxLines - TrimSweep;
                if (target < TrimSweep) target = TrimSweep;
                int cut = _logAll.Count - target;
                if (cut <= 0)
                    return false;
                _logAll.RemoveRange(0, cut);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>按当前模式（）重建 LogBox 文本。</summary>
        private void RebuildLogBox()
        {
            try
            {
                // 🚨🚨2026-11-07「切简要/详细卡」：
                // 🚨🚨2026-11-22「切详细卡两秒」：
                var visible = new List<LogLine>(LogVisibleMaxLines);
                int omitted = 0;
                for (int i = _logAll.Count - 1; i >= 0; i--)
                {
                    var l = _logAll[i];
                    if (l.Trace || (!_logVerbose && l.Detail)) continue;
                    if (visible.Count >= LogVisibleMaxLines) { omitted++; continue; }
                    visible.Add(l);
                }
                visible.Reverse();

                var sb = new StringBuilder();
                if (omitted > 0)
                {
                    sb.Append("…（更早的 ").Append(omitted)
                      .Append(" 行已省略，完整日志见 GeZi.log 与诊断包）").Append(Environment.NewLine);
                }
                for (int i = 0; i < visible.Count; i++)
                {
                    sb.Append(visible[i].Text).Append(Environment.NewLine);
                }
                string text = sb.ToString();
                _logRenderedCount = _logAll.Count;
                _logViewDirty = false;
                // 内容未变不重赋值（LogWindow.SetText 内部比较）。
                if (_logWindow != null)
                {
                    _logWindow.SetText(text);
                }
            }
            catch
            {
                // 重画失败停上一版；_logAll 未变，200 行后再 RebuildLogBox。
            }
        }

        /// <summary>启动时把 GeZi.log 的尾部灌回 ，让「上次关掉前的日志」还在。</summary>
        private void RestoreLogFromDisk()
        {
            try
            {
                // 🚨2026-11-03：启动清过期日志（留一天），先清后读。
                try { LogStore.PurgeOldLogs(); } catch { }

                var lines = LogStore.LoadTail(LogMaxLines);
                if (lines == null || lines.Count == 0) return;
                foreach (var raw in lines)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    // 🚨2026-11-22：诊断级不回填。
                    if (raw.StartsWith("[诊] ", StringComparison.Ordinal))
                        continue;
                    bool detail = raw.StartsWith("[详] ", StringComparison.Ordinal);
                    _logAll.Add(new LogLine
                    {
                        Text = detail ? raw.Substring(4) : raw,
                        Detail = detail,
                    });
                }
                if (_logAll.Count > LogMaxLines)
                    _logAll.RemoveRange(0, _logAll.Count - LogMaxLines);
                RebuildLogBox();
            }
            catch
            {
                // LogStore.LoadTail/RebuildLogBox均兜底；最坏日志区空，GeZi.log仍在。
            }
        }

        /// <summary>底部日志按钮：打开（或唤回）独立运行日志窗口。</summary>
        internal void OnOpenLogWindow(object sender, RoutedEventArgs e)
        {
            try
            {
                var win = EnsureLogWindow();
                if (win.IsVisible)
                {
                    if (win.WindowState == WindowState.Minimized)
                        win.WindowState = WindowState.Normal;
                    win.Activate();
                }
                else
                {
                    win.Show();
                }
                RebuildLogBox();
            }
            catch
            {
                // 日志窗口打不开不影响主流程
            }
        }

        private LogWindow EnsureLogWindow()
        {
            if (_logWindow != null) return _logWindow;

            var win = new LogWindow { Owner = this };
            win.SetVerbose(_logVerbose);
            win.VerboseChanged += verbose =>
            {
                if (verbose == _logVerbose) return;
                _logVerbose = verbose;
                RebuildLogBox();
            };
            win.ExportRequested += () =>
            {
                try { OnExportDiagnosticsPack(win, new RoutedEventArgs()); }
                catch { /* 导出失败不影响日志窗口 */ }
            };
            win.Closed += (s, e) =>
            {
                if (ReferenceEquals(_logWindow, win))
                    _logWindow = null;
            };
            _logWindow = win;
            return win;
        }

    }
}
