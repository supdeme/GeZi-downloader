// GeZi —— 多网盘下载器 (Multi-cloud downloader)

// ---- 本文件是 MainWindow 的 partial 之一（代码规范化拆分，2026-10-24） ----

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

        // ⚠️ 无论哪种模式，**托盘右键菜单里必须有「退出」**，这是唯一不会被误解的出口。

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (_exiting)
                return;   // 已经在走退出流程，放行

            var action = _settings.OnCloseButton;
            if (action == CloseAction.Ask)
            {
                bool dontAsk;
                var r = AppDialog.ShowWithDontAsk(this,
                    "最小化后仍在后台下载，彻底退出请右键托盘图标选「退出」。\n" +
                    "直接退出会中断下载，已下部分保留，下次可续传。",
                    "关闭窗口",
                    "最小化到托盘", "直接退出",
                    MessageBoxImage.Question, out dontAsk);

                if (r == MessageBoxResult.None)
                {
                    // 点了弹窗右上角 X / 按了 Esc：既没选「最小化」也没选「退出」，
                    // 视为反悔 —— 什么都不做，窗口保持打开。
                    e.Cancel = true;
                    return;
                }

                action = (r == MessageBoxResult.OK)
                    ? CloseAction.MinimizeToTray : CloseAction.Exit;

                if (dontAsk)
                {
                    // 勾了「此后不再提示」→ 记住这次的选择（设置页里还能改回来）。
                    _settings.OnCloseButton = action;
                    try { SettingsStore.Save(_settings); } catch { /* SettingsStore.Save 内部整段 try/catch，失败只写 LastError、从不外抛；关闭行为本次已在内存生效，设置页也能改回来。 */ }
                    try { LoadSettingsToUi(); } catch { /* 要记的选择上一行已经落盘；这里只是把设置页控件刷一遍，失败不影响已保存的值。 */ }
                    Log("已记住「关闭按钮」行为：" +
                        (action == CloseAction.MinimizeToTray ? "最小化到托盘" : "直接退出程序") +
                        "（可在设置页修改）");
                }
            }

            if (action == CloseAction.MinimizeToTray)
            {
                e.Cancel = true;      // 不真关，只隐藏
                HideToTray();
                return;
            }

            // 直接退出：列表里还有活任务才问。
            if (HasLiveTaskRows())
            {
                var r = AppDialog.Show(this,
                    "还有下载任务正在运行，确定要退出吗？\n（退出会中断本次下载，已下部分会保留，下次可续传。）",
                    "退出确认", MessageBoxButton.OKCancel, MessageBoxImage.Question);
                if (r != MessageBoxResult.OK)
                {
                    e.Cancel = true;
                    return;
                }
            }
            _exiting = true;
            // 不放行也不行：这里只做清理，真正退出统一走 ExitApp()，
            // 否则"最后关掉的那个窗口"会决定进程去留（App 已设 OnExplicitShutdown）。
            e.Cancel = true;
            ExitApp();
        }


        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        /// <summary>2026-12-26：隐藏/最小化时把工作集还给系统（大厂常用；私有内存不变，任务管理器「内存」列会明显下降）。</summary>
        private void TrimWorkingSet()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle,
                    new IntPtr(-1), new IntPtr(-1));
            }
            catch
            {
                // 裁剪失败只是内存数字不好看，不影响下载与托盘
            }
        }

        /// <summary>隐藏到托盘（窗口 Hide，进程与下载继续）。</summary>
        private void HideToTray()
        {
            try
            {
                Hide();
                TrimWorkingSet();
                // 隐藏时把日志刷新降频：没人在看，200ms 一次的布局重排纯属浪费。
                // 队列仍在攒（不丢日志），恢复显示时会一次性刷出来。
                if (_logFlushTimer != null)
                    _logFlushTimer.Interval = TimeSpan.FromMilliseconds(LogFlushMsHidden);
                if (_tray != null && !_trayHintShown)
                {
                    _trayHintShown = true;
                    _tray.ShowBalloon("鸽子下载仍在后台运行",
                        "下载会继续。双击托盘图标可重新打开窗口，右键可选「退出」。");
                }
                Log("已最小化到托盘，下载继续。右键托盘图标可选「退出」。");
            }
            catch
            {
                // Hide() 是 try 的第一句；即便中途抛了，窗口也只是留在桌面上（e.Cancel 已置 true，不会误关），托盘双击仍能恢复。
            }
        }


        /// <summary>把主窗从托盘/最小化状态拉起来。</summary>
        private void RestoreFromTray()
        {
            try
            {
                if (_logFlushTimer != null)
                    _logFlushTimer.Interval = TimeSpan.FromMilliseconds(LogFlushMs);
                if (!IsVisible) Show();
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
                // 有些情况下 Activate() 仍抢不到前台（前台锁定），再用 Win32 兜一刀
                var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                    NativeMethods.SetForegroundWindow(h);
                }
            }
            catch
            {
                // Show/Activate 已执行，Win32 的 SetForegroundWindow 只是抢前台的补刀；抢不到时用户点一下窗口即可。
            }
        }


        /// <summary>真正退出程序：清托盘 → 关小窗 → 关主窗 → Shutdown。</summary>
        private void ExitApp()
        {
            _exiting = true;
            // 🚨 ThemeManager.ThemeChanged 是**静态**事件，订阅者会被它一直抓着。
            try { ThemeManager.ThemeChanged -= OnThemeChangedRedrawTray; } catch { }
            try { _tray?.Dispose(); _tray = null; } catch { /* 退出路径释放托盘图标；TrayIcon.Dispose 内部每步都自带 catch，后面还有 Close/Shutdown，图标随进程退出被系统清掉。 */ }
            try { CloseMiniWindow(); } catch { /* 关小窗失败不影响主窗关闭；MiniWindow.Shutdown 本身也只停定时器/解事件，小窗句柄随进程退出释放。 */ }
            try { Close(); } catch { /* Close 失败（比如已在关闭中）不影响随后的 Application.Shutdown；退出路径不依赖窗口状态。 */ }
            try { Application.Current.Shutdown(); } catch { /* Shutdown 是退出链的最后一步，抛了也没有后续逻辑依赖；托盘与小窗资源已在前几行释放，进程随主窗关闭退出。 */ }
        }


        /// <summary>创建托盘图标（在 Loaded 里调，此时窗口句柄已存在）。</summary>
        private void InitTray()
        {
            try
            {
                // 提示文案要把"单击/双击"讲清楚 —— 这两种行为不写出来没人猜得到。
                _tray = new TrayIcon("鸽子下载 · 单击开关小窗，双击打开主窗口，右键更多");
                // 用户指定：**单击 = 小窗，双击 = 主窗口**。
                // （单击动作在 TrayIcon 里延迟一个双击间隔执行，否则双击会先触发单击。）
                _tray.SingleClickRequested += ToggleMiniWindow;
                _tray.DoubleClickRequested += RestoreFromTray;
                _tray.ExitRequested += ExitApp;
                _tray.ToggleMiniRequested += ToggleMiniWindow;
                _tray.PauseAllRequested += () => OnPauseAllOrResume(null, null);
                _tray.SetMiniVisible(false);
                _tray.SetAllPaused(false);
                // 主题切换后托盘图标要重画（图标是一次性渲染的位图，不会自动跟资源字典变）。
                ThemeManager.ThemeChanged -= OnThemeChangedRedrawTray;
                ThemeManager.ThemeChanged += OnThemeChangedRedrawTray;
                // 2026-12-26（issue #28）：Win10 托盘初始化偶发竞态——Loaded 时刚加的图标
                // 可能被资源管理器刷新通知区域时吞掉；稍后再重设一次 Visible + 图标。
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                    new Action(() =>
                    {
                        try { _tray?.RefreshIcon(); } catch { /* 托盘重设失败不影响下载 */ }
                    }));
            }
            catch (Exception ex)
            {
                LogDetail("托盘图标创建失败（不影响下载）：" + ex.Message);
            }
        }


        /// <summary>显示 / 隐藏小窗（托盘菜单用）。</summary>
        private void ToggleMiniWindow()
        {
            if (_mini != null && _mini.IsVisible) CloseMiniWindow();
            else ShowMiniWindow();
        }


        private void ShowMiniWindow()
        {
            try
            {
                if (_mini == null)
                {
                    _mini = new MiniWindow(_tasks);
                    _mini.OpenMainRequested += RestoreFromTray;
                    _mini.HideRequested += CloseMiniWindow;
                    _mini.PositionChanged += (l, t) =>
                    {
                        // 拖动过程中会疯狂触发，这里只记值；真正落盘在关闭时做一次。
                        _miniLeft = l; _miniTop = t;
                    };
                    _mini.Closed += (s, e) =>
                    {
                        _settings.MiniLeft = _miniLeft;
                        _settings.MiniTop = _miniTop;
                        _settings.MiniPosSet = true;
                        ApplySettings();
                        _mini = null;
                        _tray?.SetMiniVisible(false);
                    };
                }

                if (_settings.MiniPosSet)
                {
                    _mini.WindowStartupLocation = WindowStartupLocation.Manual;
                    _mini.Left = _settings.MiniLeft;
                    _mini.Top = _settings.MiniTop;
                }
                else
                {
                    // 2026-12-20：首次打开贴工作区右下角，与屏幕边缘各留 16px。
                    // 原来写死 -360/-260，右边实际空了 88px，而且窗口高度变了就对不齐。
                    var wa = SystemParameters.WorkArea;
                    _mini.WindowStartupLocation = WindowStartupLocation.Manual;
                    _mini.Left = wa.Right - 288;
                    _mini.Top = wa.Bottom - 300;
                    _mini.SizeToContent = SizeToContent.Height;
                    // Show 之后才知道真实高度（SizeToContent），再对齐一次底边。
                    _mini.ContentRendered += (s2, e2) =>
                    {
                        try
                        {
                            var area = SystemParameters.WorkArea;
                            _mini.Left = area.Right - _mini.ActualWidth - 16;
                            _mini.Top = area.Bottom - _mini.ActualHeight - 16;
                        }
                        catch { }
                    };
                }
                _miniLeft = _mini.Left;
                _miniTop = _mini.Top;

                _mini.Show();
                _mini.Activate();
                _tray?.SetMiniVisible(true);
            }
            catch (Exception ex)
            {
                Log("小窗打开失败：" + ex.Message);
            }
        }


        private void CloseMiniWindow()
        {
            try
            {
                if (_mini != null)
                {
                    _mini.Shutdown();
                    _mini.Close();
                }
            }
            catch
            {
                // 关小窗失败也照样把 _mini 置空并 SetMiniVisible(false)（两行都在 catch 外），托盘菜单不会停在「已开」。
            }
            _mini = null;
            _tray?.SetMiniVisible(false);
        }


        // 注意：窗口按钮本身标了 WindowChrome.IsHitTestVisibleInChrome=True，

        private void OnTitleBarDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                // 双击标题栏 = 最大化 / 还原（与系统行为一致）
                ToggleMaximize();
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { /* DragMove 在鼠标已松开或窗口最大化时会抛 InvalidOperationException（WPF 已知行为）；窗口位置没变，再拖一次即可。 */ }
            }
        }


        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
            // 最大化后窗口会贴上屏幕边缘并盖住我们画的 1px 描边，
            // 用 Padding 让内容不被屏幕边缘裁掉。
            RootPadding();
        }


        /// <summary>最大化时给根 Grid 留出边距，否则自定义描边会被屏幕边缘吃掉。</summary>
        private void RootPadding()
        {
            try
            {
                if (Content is Border bd && bd.Child is Grid g)
                    g.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            }
            catch
            {
                // 只管最大化时的 7px 内边距，失败只是贴边时少一圈留白；OnStateChanged 每次状态变化都会重调。
            }
        }


        private void OnMinimizeClick(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }


        private void OnMaximizeClick(object sender, RoutedEventArgs e)
        {
            ToggleMaximize();
        }


        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }


        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            try
            {
                // 同步最大化/还原图标
                if (MaxIcon != null)
                    MaxIcon.Data = WindowState == WindowState.Maximized
                        ? (Geometry)FindResource("IconRestore")
                        : (Geometry)FindResource("IconMaximize");
            }
            catch
            {
                // 图标资源取不到时 MaxIcon 保持原图形；下一次窗口状态变化会再取一次。
            }
            RootPadding();
        }
    }
}
