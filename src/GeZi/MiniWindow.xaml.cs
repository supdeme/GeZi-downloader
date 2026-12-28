// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using GeZi.DownloadEngine;
using GeZi.Providers;
using GeZi.Providers.Quark;
using GeZi.Providers.Uc;
using GeZi.Providers.Aliyun;
using GeZi.Providers.Xunlei;
using GeZi.Providers.Shared;
using GeZi.Providers.Qr;

using GeZi.Services;
namespace GeZi
{
    /// <summary>悬浮小窗：主窗收起后仍能看到下载进度。</summary>
    public partial class MiniWindow : Window
    {
        private readonly ObservableCollection<TaskItem> _all;
        private readonly System.Windows.Threading.DispatcherTimer _timer;
        private readonly System.Collections.Specialized.NotifyCollectionChangedEventHandler _onChanged;

        /// <summary>用户点了「打开主窗口」/「收起」时通知主窗。</summary>
        public event Action OpenMainRequested;
        public event Action HideRequested;

        /// <summary>小窗位置变化（拖动结束）时回写设置。</summary>
        public event Action<double, double> PositionChanged;

        public MiniWindow(ObservableCollection<TaskItem> tasks)
        {
            InitializeComponent();
            _all = tasks;

            // ⚠️ 事件处理器要存成字段，否则退订时 `-= (s,e)=>{}` 是个**新委托**，退不掉，
            //    小窗关了以后集合变化仍会回调到一个已经没用的窗口。
            _onChanged = (s, e) => Refresh();
            _all.CollectionChanged += _onChanged;
            Refresh();

            // 1 秒重算一次全局统计（纯加法，开销可忽略）
            _timer = new System.Windows.Threading.DispatcherTimer(
                TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background,
                (s, e) => Refresh(), Dispatcher);
            _timer.Start();

            LocationChanged += (s, e) =>
            {
                if (PositionChanged != null)
                    PositionChanged(Left, Top);
            };

            // 无边框窗口的圆角交给 DWM（**不能**用 AllowsTransparency，那会关掉 ClearType
            // ⚠️ 必须在这里（句柄已存在）而不是构造函数里。
            Loaded += (s, e) =>
            {
                DialogChrome.ApplyRoundedCorners(this);
                DialogChrome.AnimateWindowIn(this);
            };
        }

        /// <summary>重算三个总量：总速度 / 总进度 / 剩余**文件数**。</summary>
        private void Refresh()
        {
            var active = _all.Where(t => t.State == JobState.Downloading
                                      || t.State == JobState.Queued
                                      || t.State == JobState.Paused
                                      || t.State == JobState.Cancelling).ToList();
            int finished = _all.Count(t => t.State == JobState.Completed);

            // 2026-12-20（用户给参考图，要求照做）：标题固定，统计改成四行纵排。
            TitleText.Text = "鸽子下载 · 小窗";
            DownloadingText.Text = active.Count.ToString();
            CompletedText.Text = finished.ToString();
            // 「剩余文件」= 还没完成的（含排队/暂停/下载中），比只数 active 更贴近「还剩几个」。
            RemainText.Text = Math.Max(0, _all.Count - finished).ToString();

            if (active.Count == 0)
            {
                TotalSpeedText.Text = "—";
                return;
            }

            // 收尾（合并/校验）阶段不算速度：Phase 非空的任务计为 0，
            // 避免小窗总速度在收尾时突然掉到几百 KB/s，让人以为卡住。
            double speed = active.Where(t => string.IsNullOrEmpty(t.Phase)).Sum(t => t.Speed);   // 字节/秒
            TotalSpeedText.Text = speed > 0 ? Util.FormatSpeed((long)speed) : "0 B/s";
        }

        // 标题栏拖动由 WindowChrome 的 CaptionHeight=38 接管（见 XAML），
        // 不需要再自己 DragMove —— 两者同时上会互相打架（"已有拖动进行中"）。

        private void OnHideClick(object sender, RoutedEventArgs e)
        {
            if (HideRequested != null) HideRequested();
        }

        private void OnOpenMainClick(object sender, RoutedEventArgs e)
        {
            if (OpenMainRequested != null) OpenMainRequested();
        }

        /// <summary>关闭前的收尾（由主窗在退出时调用）。</summary>
        internal void Shutdown()
        {
            // 迷你窗销毁时停不掉定时器只是让它多跑一次空回调，窗口已关，不影响主窗
            try { _timer.Stop(); } catch { }
            // 解除集合变更订阅失败时订阅对象随窗口一起被回收，不会重复触发
            try { _all.CollectionChanged -= _onChanged; } catch { }
        }
    }
}
