// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;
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
    /// <summary>托盘图标（常驻通知区）+ 主题化的右键菜单。</summary>
    internal sealed class TrayIcon : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private readonly WinForms.NotifyIcon _ni;
        private readonly WinForms.Timer _clickTimer;   // 区分单击 / 双击
        private Window _menuHost;
        private ContextMenu _menu;
        private MenuItem _miMini;
        private MenuItem _miPause;
        private bool _disposed;

        /// <summary>左键**单击**：显示 / 隐藏小窗（用户要求）。</summary>
        public event Action SingleClickRequested;

        /// <summary>左键**双击**：显示主窗口（用户要求）。</summary>
        public event Action DoubleClickRequested;

        /// <summary>菜单「显示/隐藏小窗」。</summary>
        public event Action ToggleMiniRequested;

        /// <summary>菜单「暂停全部 / 恢复全部」。</summary>
        public event Action PauseAllRequested;

        /// <summary>菜单「退出」—— 真正退出程序。</summary>
        public event Action ExitRequested;

        public TrayIcon(string tooltip)
        {
            // 2026-12-26（issue #28）：Win10 上 Icon 为 null 时 NIM_ADD 会失败、托盘完全不显示图标，
            // 这里兜底到系统默认图标，保证 Visible=true 一定能加上。
            var trayIcon = BuildTrayIcon() ?? System.Drawing.SystemIcons.Application;
            _ni = new WinForms.NotifyIcon
            {
                Icon = trayIcon,
                Text = Truncate(tooltip, 63),   // NOTIFYICONDATA.szTip 上限 64 字符（含结尾 0）
                Visible = true,
            };
            _ni.MouseClick += OnMouseClick;
            _ni.DoubleClick += OnDoubleClick;

            // 单击与双击的分流：WinForms 的 NotifyIcon 在双击前**必定先报一次单击**，
            _clickTimer = new WinForms.Timer
            {
                Interval = Math.Max(200, WinForms.SystemInformation.DoubleClickTime),
            };
            _clickTimer.Tick += (s, e) =>
            {
                _clickTimer.Stop();
                Raise(SingleClickRequested);
            };
        }

        // ============================================================

        /// <summary>托盘图标 = 主题主色 + `IconDownload` 几何（向下箭头 + 底线）。</summary>
        internal static System.Drawing.Icon BuildTrayIcon()
        {
            try
            {
                int size = WinForms.SystemInformation.SmallIconSize.Width;
                if (size <= 0) size = 16;
                var glyph = RenderGlyph(size);
                if (glyph == null) return LoadAppIcon();
                return BitmapToIcon(glyph);
            }
            catch
            {
                return LoadAppIcon();
            }
        }

        /// <summary>主题切换后重画托盘图标（2026-10-04 新增）。</summary>
        public void RefreshIcon()
        {
            try
            {
                if (_ni == null) return;
                var old = _ni.Icon;
                var fresh = BuildTrayIcon();
                if (fresh == null) return;   // 渲染失败保留旧图标，别把托盘图标清成 null
                _ni.Icon = fresh;
                // ⚠️ 旧 Icon 是 GDI 对象，不释放会泄漏（每次切主题漏一个）
                if (old != null && !ReferenceEquals(old, _ni.Icon)) old.Dispose();
            }
            catch
            {
                // 重画失败时托盘继续显示旧图标（_ni 仍持有它），刷新只为跟随主题，不能把异常抛进切主题流程
            }
        }

        /// <summary>把「下载箭头」渲染成指定位图尺寸（透明底）。</summary>
        internal static BitmapSource RenderGlyph(int size)
        {
            try
            {
                var geo = Application.Current?.TryFindResource("IconDownload") as Geometry;
                var brush = Application.Current?.TryFindResource("PrimaryBrush") as Brush
                            ?? Brushes.RoyalBlue;
                if (geo == null || size <= 0) return null;

                // 按几何的**实际包围盒**缩放并居中，而不是按 24×24 viewBox ——
                // 否则图形本身在 viewBox 里的留白会让图标显得又小又偏。
                var b = geo.Bounds;
                double target = size * 0.82;                       // 留 9% 边距给描边
                double scale = target / Math.Max(b.Width, b.Height);
                var g = geo.Clone();
                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(scale, scale));
                tg.Children.Add(new TranslateTransform(
                    (size - b.Width * scale) / 2 - b.X * scale,
                    (size - b.Height * scale) / 2 - b.Y * scale));
                g.Transform = tg;

                var pen = new Pen(brush, Math.Max(1.5, size * 0.115))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round,
                };

                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                    dc.DrawGeometry(null, pen, g);

                var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                return rtb;
            }
            catch { return null; }
        }

        /// <summary>把 WPF 位图转成 GDI+ 的 Icon（注意 DestroyIcon，否则 GDI 句柄泄漏）。</summary>
        private static System.Drawing.Icon BitmapToIcon(BitmapSource src)
        {
            var ms = new MemoryStream();
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            enc.Save(ms);
            ms.Position = 0;

            using (var bmp = new System.Drawing.Bitmap(ms))
            {
                IntPtr h = bmp.GetHicon();
                try
                {
                    // Clone 之后 Icon 拥有自己的数据，才能安全 DestroyIcon
                    using (var tmp = System.Drawing.Icon.FromHandle(h))
                        return (System.Drawing.Icon)tmp.Clone();
                }
                finally { DestroyIcon(h); }
            }
        }

        /// <summary>兜底：还是用 exe 资源里的 app.ico。</summary>
        private static System.Drawing.Icon LoadAppIcon()
        {
            try
            {
                var res = Application.GetResourceStream(new Uri("Resources/app.ico", UriKind.Relative));
                if (res != null)
                {
                    using (var s = res.Stream)
                        return new System.Drawing.Icon(s, WinForms.SystemInformation.SmallIconSize);
                }
            }
            catch
            {
                // 资源里的 app.ico 取不到就落到下一行的系统默认图标，托盘仍能显示
            }
            try { return System.Drawing.SystemIcons.Application; } catch { /* 连系统默认图标都取不到时返回 null，NotifyIcon 仍可创建（只是没有图案），菜单与单击双击不受影响 */ }
            return null;
        }

        // ============================================================

        private void OnMouseClick(object sender, WinForms.MouseEventArgs e)
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                _clickTimer.Stop();
                _clickTimer.Start();   // 等一个双击间隔，没有第二击才算"单击"
                return;
            }
            if (e.Button == WinForms.MouseButtons.Right)
                ShowMenu();
        }

        private void OnDoubleClick(object sender, EventArgs e)
        {
            _clickTimer.Stop();        // 取消挂起的"单击"
            Raise(DoubleClickRequested);
        }

        // ============================================================

        /// <summary>在鼠标位置弹出 WPF 右键菜单。</summary>
        private void ShowMenu()
        {
            try
            {
                if (_menuHost == null)
                {
                    _menuHost = new Window
                    {
                        WindowStyle = WindowStyle.None,
                        ShowInTaskbar = false,
                        AllowsTransparency = true,
                        Background = Brushes.Transparent,
                        Width = 1,
                        Height = 1,
                        Left = -32000,     // 平时放屏幕外，用户看不到
                        Top = -32000,
                        ShowActivated = false,
                        ResizeMode = ResizeMode.NoResize,
                    };
                    _menuHost.Show();
                }

                if (_menu == null)
                {
                    _menu = BuildMenu();
                    // 菜单收起后把宿主挪回屏幕外：它虽然是 1×1 透明窗口，但停在
                    // 光标处会**吃掉那一个像素的点击**（点桌面图标时可能点到它）。
                    _menu.Closed += (s2, e2) =>
                    {
                        try { _menuHost.Left = -32000; _menuHost.Top = -32000; } catch { /* 菜单已收起；挪不回屏幕外只让 1×1 透明宿主停在光标处，下次 ShowMenu 会重新定位 */ }
                    };
                }

                // WinForms 的 Cursor.Position 是**物理像素**，而 WPF 的 Left/Top 是 DIP，
                // 高 DPI 下必须换算，否则菜单会随缩放比例越跑越偏。
                var pt = WinForms.Cursor.Position;
                var dpi = VisualTreeHelper.GetDpi(_menuHost);
                _menuHost.Left = pt.X / (dpi.DpiScaleX <= 0 ? 1 : dpi.DpiScaleX);
                _menuHost.Top = pt.Y / (dpi.DpiScaleY <= 0 ? 1 : dpi.DpiScaleY);

                _menu.PlacementTarget = _menuHost;
                _menu.Placement = System.Windows.Controls.Primitives.PlacementMode.RelativePoint;
                _menu.HorizontalOffset = 0;
                _menu.VerticalOffset = 0;

                var h = new WindowInteropHelper(_menuHost).Handle;
                if (h != IntPtr.Zero) NativeMethods.SetForegroundWindow(h);

                _menu.IsOpen = true;
            }
            catch
            {
                // 弹菜单失败只是这次不弹，双击托盘仍会打开主窗口（走独立事件）
            }
        }

        private ContextMenu BuildMenu()
        {
            var cm = new ContextMenu();

            // 根因：复用了带 **22px 图标列** 的隐式 MenuItem 样式（那是给任务行/文件列表
            var itemStyle = Application.Current != null
                ? Application.Current.TryFindResource("TrayMenuItem") as Style
                : null;

            var miShow = new MenuItem { Header = "显示主窗口", Style = itemStyle };
            miShow.Click += (s, e) => Raise(DoubleClickRequested);
            cm.Items.Add(miShow);

            _miMini = new MenuItem { Header = "显示小窗", IsCheckable = true, Style = itemStyle };
            _miMini.Click += (s, e) => Raise(ToggleMiniRequested);
            cm.Items.Add(_miMini);

            _miPause = new MenuItem { Header = "暂停全部", Style = itemStyle };
            _miPause.Click += (s, e) => Raise(PauseAllRequested);
            cm.Items.Add(_miPause);

            // 🚨 分隔条**必须显式套上应用里的 Separator 样式**，不能指望隐式样式。
            var sep = new Separator();
            try
            {
                var sepStyle = Application.Current != null
                    ? Application.Current.TryFindResource(typeof(Separator)) as Style
                    : null;
                if (sepStyle != null) sep.Style = sepStyle;
            }
            catch
            {
                // 找不到 Separator 样式就用 WPF 默认分隔条，仅外观不同，菜单项本身照常可用
            }
            cm.Items.Add(sep);

            var miExit = new MenuItem { Header = "退出", Style = itemStyle };
            miExit.Click += (s, e) => Raise(ExitRequested);
            cm.Items.Add(miExit);

            return cm;
        }

        /// <summary>同步「小窗」菜单项的勾选态与文案。</summary>
        public void SetMiniVisible(bool visible)
        {
            if (_miMini == null) return;
            _miMini.IsChecked = visible;
            _miMini.Header = visible ? "隐藏小窗" : "显示小窗";
        }

        /// <summary>同步「暂停全部 / 恢复全部」的文案。</summary>
        public void SetAllPaused(bool allPaused)
        {
            if (_miPause == null) return;
            _miPause.Header = allPaused ? "恢复全部" : "暂停全部";
        }

        /// <summary>弹一条通知。</summary>
        public void ShowBalloon(string title, string text)
        {
            try { NotifyToast.Show(title, text, RenderGlyph(32)); } catch { /* 气泡只是提醒，同一事件已写进主界面日志；通知弹不出来不影响下载或登录状态 */ }
        }

        private static void Raise(Action a)
        {
            if (a != null) { try { a(); } catch { /* 订阅方异常不能打断托盘消息循环，事件无返回值，失败只丢这一次点击对应的处理 */ } }
        }

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            // ⚠️ 顺序：先 Visible=false 再 Dispose，否则某些 Windows 版本上
            //    托盘会留下一个"死图标"直到鼠标划过才消失。
            try { _clickTimer?.Stop(); _clickTimer?.Dispose(); } catch { }
            try { _ni.Visible = false; } catch { /* 退出路径：先隐藏再 Dispose，隐藏失败也继续走 Dispose，避免留下死图标 */ }
            try { _ni.Dispose(); } catch { /* 退出路径：NotifyIcon 已无更细的清理手段，失败只能放弃，进程退出会回收 */ }
            try { _menuHost?.Close(); } catch { /* 退出路径：宿主窗口随进程关闭，关不掉也不影响托盘图标已移除 */ }
            try { _menuHost = null; } catch { /* 纯字段置空不会抛，保留 catch 只为让 Dispose 全程不把异常抛给退出流程 */ }
        }
    }
}
