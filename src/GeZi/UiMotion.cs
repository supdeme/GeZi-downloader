// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace GeZi
{
    /// <summary>
    /// 统一的入场/交错动效辅助。
    /// 曲线用 WinUI FastOutSlowIn 的近似 CubicEase（EaseOut）；开关读系统「显示动画」辅助功能设置。
    /// 只动 Opacity / TranslateTransform，不触发布局（列表滚动、虚拟化都不受影响）。
    /// </summary>
    internal static class UiMotion
    {
        /// <summary>WinUI FastOutSlowIn 近似曲线（缓存一份）。</summary>
        private static readonly IEasingFunction FastOutSlowIn = new CubicEase { EasingMode = EasingMode.EaseOut };

        /// <summary>
        /// 是否播放动画。
        /// 2026-12-25：原来读 SystemParameters.ClientAreaAnimation（系统「显示动画」开关），
        /// 用户本机该开关是关的 → 所有动画被静默跳过（用户：「交错动画根本看不到」「窗口一闪直接出来」）。
        /// 用户明确要求动画，这里恒为 true，不再受系统开关影响。
        /// </summary>
        public static bool Enabled
        {
            get { return true; }
        }

        /// <summary>WinUI 标准减速曲线（FastOutSlowIn）。</summary>
        public static IEasingFunction EaseOut
        {
            get { return FastOutSlowIn; }
        }

        /// <summary>
        /// 列表项交错浮现（等元素真正可见时才播）。
        /// 2026-12-25：直接调 StaggerIn 时，浮层/弹窗还没显示动画就播完了（用户：「根本就没有做」）。
        /// 这里在元素 IsVisible 变 true 时才启动动画；已经可见就立刻播。
        /// 2026-12-26（用户：「有时候中间会卡一下把一些内容折叠在一起然后再显示」）：
        /// 等待期间**不再把元素 Opacity 设成 0** —— 原来设 0 后如果 IsVisibleChanged 晚触发/不触发，
        /// 那一行就一直不可见（看起来像被折叠），等事件到了再一起冒出来。
        /// 现在等待期间元素保持原样，事件到了才由 StaggerIn 接管 Opacity。
        /// </summary>
        public static void StaggerInWhenVisible(FrameworkElement el, int index, int stepMs = 30, int maxDelayMs = 300, double offsetY = 4)
        {
            if (el == null) return;
            if (!Enabled) return;
            try
            {
                if (el.IsVisible)
                {
                    StaggerIn(el, index, stepMs, maxDelayMs, offsetY);
                    return;
                }
                DependencyPropertyChangedEventHandler handler = null;
                handler = (s, e) =>
                {
                    if (!el.IsVisible) return;
                    el.IsVisibleChanged -= handler;
                    StaggerIn(el, index, stepMs, maxDelayMs, offsetY);
                };
                el.IsVisibleChanged += handler;
            }
            catch
            {
                // 动效失败只影响观感，列表照常显示
            }
        }

        /// <summary>
        /// 列表项交错浮现：淡入 + 从下方 4px 滑上来。
        /// index 决定延迟（每项 stepMs，封顶 maxDelayMs）。
        /// </summary>
        public static void StaggerIn(UIElement el, int index, int stepMs = 30, int maxDelayMs = 300, double offsetY = 4)
        {
            if (el == null) return;
            if (!Enabled) return;
            try
            {
                var fe = el as FrameworkElement;
                if (fe == null) return;

                int delay = Math.Min(Math.Max(index, 0) * stepMs, maxDelayMs);
                var shift = fe.RenderTransform as TranslateTransform;
                bool ownShift = false;
                if (shift == null && (fe.RenderTransform == null || fe.RenderTransform == Transform.Identity))
                {
                    shift = new TranslateTransform(0, offsetY);
                    fe.RenderTransform = shift;
                    ownShift = true;
                }

                fe.Opacity = 0;
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
                {
                    BeginTime = TimeSpan.FromMilliseconds(delay),
                    EasingFunction = EaseOut,
                };
                fade.Completed += (s, e) =>
                {
                    try
                    {
                        fe.BeginAnimation(UIElement.OpacityProperty, null);
                        fe.Opacity = 1;
                    }
                    catch
                    {
                        // 元素已卸载/已重建：保持最终态即可
                    }
                };
                fe.BeginAnimation(UIElement.OpacityProperty, fade);

                if (ownShift && shift != null)
                {
                    var move = new DoubleAnimation(offsetY, 0, TimeSpan.FromMilliseconds(180))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(delay),
                        EasingFunction = EaseOut,
                    };
                    shift.BeginAnimation(TranslateTransform.YProperty, move);
                }
            }
            catch
            {
                // 动效失败只影响观感，列表照常显示
            }
        }
    }
}
