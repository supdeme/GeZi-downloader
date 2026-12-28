// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
    /// <summary>分段控件的「滑动指示器（滑块）」：选中项切换时，一个高亮滑块平滑滑到目标位置， 而不是每个选项各自"亮灭"（Material 分段按钮的标准形态）。</summary>
    public static class SegmentedSlider
    {
        /// <summary>滑块元素（容器内第一个子元素，通常是 Border）。</summary>
        public static readonly DependencyProperty ThumbProperty =
            DependencyProperty.RegisterAttached(
                "Thumb", typeof(FrameworkElement), typeof(SegmentedSlider),
                new PropertyMetadata(null));

        public static FrameworkElement GetThumb(DependencyObject obj)
        {
            return (FrameworkElement)obj.GetValue(ThumbProperty);
        }

        public static void SetThumb(DependencyObject obj, FrameworkElement value)
        {
            obj.SetValue(ThumbProperty, value);
        }

        public static readonly DependencyProperty IsEnabledProperty =
            DependencyProperty.RegisterAttached(
                "IsEnabled", typeof(bool), typeof(SegmentedSlider),
                new PropertyMetadata(false, OnIsEnabledChanged));

        public static bool GetIsEnabled(DependencyObject obj)
        {
            return (bool)obj.GetValue(IsEnabledProperty);
        }

        public static void SetIsEnabled(DependencyObject obj, bool value)
        {
            obj.SetValue(IsEnabledProperty, value);
        }

        /// <summary>滑动时长（ms）。200ms + EaseOut：跟手又不拖沓（Material 分段按钮同数量级）。</summary>
        private const int SlideMs = 200;

        /// <summary>每个分段控件各自的「动画截止时刻」。</summary>
        private sealed class AnimState { public DateTime Until = DateTime.MinValue; }

        private static readonly ConditionalWeakTable<FrameworkElement, AnimState> _animStates =
            new ConditionalWeakTable<FrameworkElement, AnimState>();

        private static AnimState StateOf(FrameworkElement panel)
        {
            return panel == null ? new AnimState() : _animStates.GetOrCreateValue(panel);
        }

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var panel = d as FrameworkElement;
            if (panel == null) return;

            panel.Loaded -= OnLoaded;
            panel.SizeChanged -= OnContainerSizeChanged;
            panel.RemoveHandler(RadioButton.CheckedEvent, new RoutedEventHandler(OnAnyChecked));

            if (e.NewValue is bool on && on)
            {
                panel.Loaded += OnLoaded;
                panel.SizeChanged += OnContainerSizeChanged;
                // 隧道/冒泡都无所谓：用 AddHandler 接住后代 RadioButton 的 Checked
                panel.AddHandler(RadioButton.CheckedEvent, new RoutedEventHandler(OnAnyChecked));
            }
        }

        private static void OnLoaded(object sender, RoutedEventArgs e)
        {
            MoveThumb(sender as FrameworkElement, animate: false);
        }

        private static void OnContainerSizeChanged(object sender, SizeChangedEventArgs e)
        {
            // ⚠️ 但动画进行中必须跳过：滑块 Width 动画本身就会改变容器尺寸，
            var panel = sender as FrameworkElement;
            if (DateTime.UtcNow < StateOf(panel).Until) return;
            MoveThumb(panel, animate: false);
        }

        private static void OnAnyChecked(object sender, RoutedEventArgs e)
        {
            var panel = sender as FrameworkElement;
            // 布局未完成（初始 IsChecked）时 ActualWidth=0，交给 Loaded 兜底
            if (panel == null || !panel.IsLoaded) return;
            // 宽限 80ms：真正挡住的是动画头几帧内的 SizeChanged，不是整段动画
            StateOf(panel).Until = DateTime.UtcNow.AddMilliseconds(SlideMs + 80);
            MoveThumb(panel, animate: true);
        }

        /// <summary>把滑块移到当前选中项的位置/宽度。</summary>
        private static void MoveThumb(FrameworkElement panel, bool animate)
        {
            if (panel == null) return;
            var thumb = GetThumb(panel);
            if (thumb == null) return;

            var target = FindChecked(panel);
            if (target == null) return;
            if (target.ActualWidth < 1 || target.ActualHeight < 1) return;

            // 目标位置 = 选中项左上角相对滑块父容器的偏移
            var parent = thumb.Parent as FrameworkElement ?? panel;

            // 🚨 2026-10-26 最终结论（用户二次反馈 + 截图对照）：
            Point at = target.TranslatePoint(new Point(0, 0), parent);
            double x = at.X;
            double w = target.ActualWidth;

            if (!animate)
            {
                // 先解绑可能残留的 HoldEnd 动画，否则写不进去
                thumb.BeginAnimation(FrameworkElement.WidthProperty, null);
                var tt0 = thumb.RenderTransform as TranslateTransform;
                if (tt0 != null) tt0.BeginAnimation(TranslateTransform.XProperty, null);
                thumb.Width = w;
                thumb.RenderTransform = new TranslateTransform(x, 0);
                return;
            }

            var tt = thumb.RenderTransform as TranslateTransform;
            if (tt == null)
            {
                tt = new TranslateTransform(x, 0);
                thumb.RenderTransform = tt;
            }

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(SlideMs);
            // 不设 From：从当前值起播，连续快速切换也平滑
            tt.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(x, dur) { EasingFunction = ease });
            thumb.BeginAnimation(FrameworkElement.WidthProperty,
                new DoubleAnimation(w, dur) { EasingFunction = ease });
        }

        /// <summary>在后代里找第一个处于选中态的 RadioButton。</summary>
        private static RadioButton FindChecked(DependencyObject root)
        {
            if (root == null) return null;
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                int n = VisualTreeHelper.GetChildrenCount(cur);
                for (int i = 0; i < n; i++)
                {
                    var child = VisualTreeHelper.GetChild(cur, i);
                    var rb = child as RadioButton;
                    if (rb != null && rb.IsChecked == true) return rb;
                    queue.Enqueue(child);
                }
            }
            return null;
        }
    }
}
