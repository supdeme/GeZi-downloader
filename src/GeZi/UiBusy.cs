// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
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
    /// <summary>按钮「加载中」态的公共实现。</summary>
    internal static class UiBusy
    {
        /// <summary>加载态的最短显示时长（毫秒）。</summary>
        /// <remarks>
        /// 操作本身只要几十毫秒时，加载态会**一闪而过** —— 看起来像界面抽搐，比不显示更差。
        /// 所以统一给一个下限：快操作也稳定显示 280ms（低于"感觉卡顿"的阈值，
        /// 不会让人觉得软件变慢），慢操作则按真实耗时显示。
        /// </remarks>
        public const int MinBusyMs = 280;

        /// <summary>造一个"小转圈"（缺口圆弧 + 无限旋转）。</summary>
        public static System.Windows.Shapes.Path MakeSpinner()
        {
            var arc = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 12,4 A 8,8 0 1 1 4,12"),
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(),
                VerticalAlignment = VerticalAlignment.Center,
            };
            ((RotateTransform)arc.RenderTransform).BeginAnimation(
                RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(900)))
                {
                    RepeatBehavior = RepeatBehavior.Forever,
                });
            return arc;
        }

        /// <summary>构造「小转圈 + 短文案」的按钮内容。</summary>
        /// <param name="owner">转圈的 Stroke 会**绑定到该按钮的 Foreground** —— 这样主按钮（白字） 与次按钮（深字）都能自动取到对的颜色，不必为每种按钮各写一套。</param>
        public static UIElement BuildContent(string busyText, Button owner)
        {
            var arc = MakeSpinner();
            if (owner != null)
                arc.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
                    new Binding("Foreground") { Source = owner });

            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(arc);
            if (!string.IsNullOrEmpty(busyText))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = busyText,
                    Margin = new Thickness(7, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            return sp;
        }
    }
}
