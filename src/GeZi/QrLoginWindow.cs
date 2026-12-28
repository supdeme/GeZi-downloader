// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShapePath = System.Windows.Shapes.Path;

using GeZi.Services;
namespace GeZi
{
    /// <summary>夸克扫码登录窗口。 为什么从登录页搬出来：登录页原来把二维码、状态、按钮全铺在左列， 光二维码就占 264×264，把「多网盘账号」四卡挤到下面，整页一大半是二维码框。</summary>
    internal sealed class QrLoginWindow : Window
    {
        /// <summary>二维码图像。未取到码时所属的 是隐藏的。</summary>
        public Image QrImage { get; }

        /// <summary>装二维码的白底框（二维码必须白底黑块，深色主题下也不能跟着变）。</summary>
        public Border QrImageBox { get; }

        /// <summary>未取码时的占位框（灰底 + 二维码图标 + 提示文字）。</summary>
        public Border QrPlaceholderBox { get; }

        /// <summary>状态条容器，随扫码进度显隐。</summary>
        public Border QrStatusBox { get; }

        /// <summary>状态文字（等待扫码 / 已扫码待确认 / 成功 / 过期）。</summary>
        public TextBlock QrStatusText { get; }

        /// <summary>状态图标，图标形状由主窗口按语义挑。</summary>
        public ShapePath QrStatusIcon { get; }

        /// <summary>唯一的操作按钮「刷新二维码」（取码与重取都是它）。</summary>
        public Button RefreshBtn { get; }

        /// <summary>兼容旧调用点的别名 —— 与 是**同一个按钮对象**。</summary>
        public Button GetBtn { get { return RefreshBtn; } }

        public QrLoginWindow()
        {
            Title = "扫码登录 · 夸克网盘";
            ResizeMode = ResizeMode.NoResize;
            // 高度用 UIA 实测反推，不是拍脑袋估的（本机 125% DPI，实测值都是物理像素）：
            DialogChrome.StyleWindow(this, 440, 460);

            var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };

            // ---- 说明（标题已画在自绘标题栏里，2026-10-26）----
            root.Children.Add(DialogChrome.Hint("用手机「夸克 App」扫描二维码，并在手机上确认。", 0, 14));

            // ---- 二维码区（固定 264 高，避免取码前后窗口跳动）----
            var qrGrid = new Grid { Height = 264, Margin = new Thickness(0, 0, 0, 14) };

            // ⚠️ Background=White 故意硬编码：二维码需要「深色模块 + 白色静默区」才扫得出来，
            //    深色主题下若跟着变深，扫码会直接失败（不是审美问题）。
            QrImageBox = new Border
            {
                Background = Brushes.White,
                BorderThickness = new Thickness(1),
                BorderBrush = DialogChrome.Res<Brush>("BorderBrushStrong", Brushes.Gray),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8),
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 264,
                Height = 264,
            };
            QrImage = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(QrImage, BitmapScalingMode.NearestNeighbor);
            QrImageBox.Child = QrImage;
            qrGrid.Children.Add(QrImageBox);

            var placeholderInner = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            placeholderInner.Children.Add(new ShapePath
            {
                Data = DialogChrome.Res<Geometry>("IconQr", null),
                Stretch = Stretch.Uniform,
                Width = 42,
                Height = 42,
                HorizontalAlignment = HorizontalAlignment.Center,
                Stroke = DialogChrome.Res<Brush>("BorderBrushStrong", Brushes.Gray),
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            });
            placeholderInner.Children.Add(new TextBlock
            {
                Text = "点下方按钮获取二维码",
                Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = DialogChrome.Res<Brush>("TextTertiaryBrush", Brushes.Gray),
                FontSize = 12,
            });
            QrPlaceholderBox = new Border
            {
                Background = DialogChrome.Res<Brush>("SurfaceSunkenBrush", Brushes.WhiteSmoke),
                BorderThickness = new Thickness(1),
                BorderBrush = DialogChrome.Res<Brush>("BorderBrushSoft", Brushes.LightGray),
                CornerRadius = new CornerRadius(12),
                Child = placeholderInner,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 264,
                Height = 264,
            };
            qrGrid.Children.Add(QrPlaceholderBox);
            root.Children.Add(qrGrid);

            // ---- 按钮行（居中，只有一个按钮） ----
            RefreshBtn = DialogChrome.PrimaryButton("刷新二维码");
            RefreshBtn.HorizontalAlignment = HorizontalAlignment.Center;
            RefreshBtn.MinWidth = 132;
            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            btnRow.Children.Add(RefreshBtn);
            root.Children.Add(btnRow);

            // ---- 状态条 ----
            QrStatusIcon = new ShapePath
            {
                Data = DialogChrome.Res<Geometry>("IconClock", null),
                Stretch = Stretch.Uniform,
                Width = 15,
                Height = 15,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Stroke = DialogChrome.Res<Brush>("TextSecondaryBrush", Brushes.Gray),
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
            QrStatusText = new TextBlock
            {
                Text = "",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = DialogChrome.Res<Brush>("TextSecondaryBrush", Brushes.Gray),
            };
            var statusInner = new StackPanel { Orientation = Orientation.Horizontal };
            statusInner.Children.Add(QrStatusIcon);
            statusInner.Children.Add(QrStatusText);

            QrStatusBox = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(14, 12, 14, 12),
                CornerRadius = new CornerRadius(12),
                Visibility = Visibility.Collapsed,
                Background = DialogChrome.Res<Brush>("SurfaceSunkenBrush", Brushes.WhiteSmoke),
                Child = statusInner,
            };
            root.Children.Add(QrStatusBox);

            Content = root;
        }
    }
}
