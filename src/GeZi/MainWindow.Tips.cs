// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GeZi
{
    /// <summary>左下角「小贴士」：一行短提示，定时轮换，可一次性关闭。</summary>
    public partial class MainWindow
    {
        /// <summary>提示内容。每条都必须是**本软件真实支持**的操作，不能写没有的功能。</summary>
        private static readonly string[] Tips =
        {
            "提取码左边有「识别二维码」，可把分享二维码图片转成链接",
            "按住 Shift 可多选文件",
            "文件上点右键可免转下载（夸克 / UC / 移动 / 115网盘）",
            "「获取直链」可导出 aria2c / curl 命令，交给别的下载器",
            "设置页「播放器」检测到 VLC 后，就能边下边看",
            "机械盘上下载时，并发会自动降到推荐值",
            "开启「链接池」可对大文件预取多条直链、分摊连接",
            "收藏的链接下次点一下就能重新解析",
            "「最小化到托盘」后下载不会中断",
            "八家网盘的并发数可以分别设置",
            "开启严格校验后，下载完成会做全量哈希比对",
            "直链失效时会自动换链，不用手动重试",
            "线程并非越多越好，适合的才是最好的",
        };

        private DispatcherTimer _tipTimer;
        private int _tipIndex = -1;

        /// <summary>初始化左下角小贴士（在窗口构造、配置加载之后调用）。</summary>
        private void InitTips()
        {
            if (TipHost == null || TipText == null) return;

            if (TipDots != null)
            {
                // 进度点：13 条提示在轮换，当前那条用主色，其余淡下去。
                // 没有它的话，人只看到一句话就关掉了，永远不知道后面还有内容。
                TipDots.Children.Clear();
                for (int i = 0; i < Tips.Length; i++)
                {
                    TipDots.Children.Add(new Border
                    {
                        Width = 4,
                        Height = 4,
                        CornerRadius = new CornerRadius(2),
                        Margin = new Thickness(0, 0, 4, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                    });
                }
            }

            if (Tips.Length > 0)
            {
                _tipIndex = new Random().Next(Tips.Length);
                TipText.Text = Tips[_tipIndex];
                UpdateTipDots();
            }

            // 右下角箭头：立刻换下一条，并把 45 秒的自动轮换重新起算
            // （否则刚点完就又被定时器抢着换一次）。
            if (TipNextBtn != null)
            {
                TipNextBtn.Click += (s, e) =>
                {
                    ShowNextTip();
                    if (_tipTimer != null)
                    {
                        _tipTimer.Stop();
                        _tipTimer.Start();
                    }
                };
            }

            // 用户正在读的时候不要换走：鼠标在上面就暂停轮换。
            TipHost.MouseEnter += (s, e) => { if (_tipTimer != null) _tipTimer.Stop(); };
            TipHost.MouseLeave += (s, e) => { if (_tipTimer != null) _tipTimer.Start(); };

            // 2026-12-06（用户要求）：轮换间隔 45 秒 → 12 秒。
            // 13 条内容 × 12 秒 = 两分半多走完一轮，既能读到，也不至于等太久。
            _tipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
            _tipTimer.Tick += (s, e) => ShowNextTip();
            _tipTimer.Start();
        }

        /// <summary>换下一条，带 220ms 淡入（避免文字硬切造成的跳动感）。</summary>
        private void ShowNextTip()
        {
            if (TipText == null || Tips.Length == 0) return;

            _tipIndex = (_tipIndex + 1) % Tips.Length;
            TipText.Text = Tips[_tipIndex];
            TipText.BeginAnimation(OpacityProperty, null);
            TipText.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            UpdateTipDots();
        }

        /// <summary>刷新进度点：当前条拉成一段主色胶囊，其余是半透明小圆点。</summary>
        private void UpdateTipDots()
        {
            if (TipDots == null) return;

            for (int i = 0; i < TipDots.Children.Count; i++)
            {
                if (!(TipDots.Children[i] is Border dot)) continue;

                if (i == _tipIndex)
                {
                    // 一段 14×4 的胶囊，比「一串同样大小的圆点里有一个变蓝」克制得多，
                    // 也让人一眼看出进度在一格格走。
                    dot.Width = 14;
                    dot.Opacity = 1.0;
                    dot.SetResourceReference(Border.BackgroundProperty, "TextPrimaryBrush");
                }
                else
                {
                    dot.Width = 4;
                    dot.Opacity = 0.45;
                    dot.SetResourceReference(Border.BackgroundProperty, "TextTertiaryBrush");
                }
            }
        }
    }
}
