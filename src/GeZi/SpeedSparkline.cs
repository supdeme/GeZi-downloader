// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Windows;
using System.Windows.Media;

namespace GeZi
{
    /// <summary>最近 60 秒总下载速度折线图：平滑曲线 + 淡渐变面积 + 当前点。</summary>
    public sealed class SpeedSparkline : FrameworkElement
    {
        private const int Capacity = 60;
        private static readonly Brush FallbackLine = Frozen(new SolidColorBrush(Color.FromRgb(0x4F, 0x6B, 0xED)));
        private static readonly Brush FallbackGrid = Frozen(new SolidColorBrush(Color.FromRgb(0xD8, 0xDE, 0xEA)));

        public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
            "LineBrush", typeof(Brush), typeof(SpeedSparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty AreaBrushProperty = DependencyProperty.Register(
            "AreaBrush", typeof(Brush), typeof(SpeedSparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
            "GridBrush", typeof(Brush), typeof(SpeedSparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly double[] _samples = new double[Capacity];
        private int _next;
        private int _count;

        public SpeedSparkline()
        {
            IsHitTestVisible = false;
            UseLayoutRounding = false;
            SnapsToDevicePixels = false;
        }

        public Brush LineBrush
        {
            get { return (Brush)GetValue(LineBrushProperty); }
            set { SetValue(LineBrushProperty, value); }
        }

        public Brush AreaBrush
        {
            get { return (Brush)GetValue(AreaBrushProperty); }
            set { SetValue(AreaBrushProperty, value); }
        }

        public Brush GridBrush
        {
            get { return (Brush)GetValue(GridBrushProperty); }
            set { SetValue(GridBrushProperty, value); }
        }

        private static Brush Frozen(Brush brush)
        {
            brush.Freeze();
            return brush;
        }

        /// <summary>压入这一秒的总速度样本（字节/秒），超过 60 个后覆盖最旧的。</summary>
        public void PushSample(double bytesPerSecond)
        {
            if (double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond) || bytesPerSecond < 0)
                bytesPerSecond = 0;
            _samples[_next] = bytesPerSecond;
            _next = (_next + 1) % Capacity;
            if (_count < Capacity) _count++;
            InvalidateVisual();
        }

        /// <summary>最近 60 秒内的峰值（字节/秒）。</summary>
        public double Peak
        {
            get
            {
                double max = 0;
                for (int i = 0; i < _count; i++)
                {
                    if (_samples[i] > max) max = _samples[i];
                }
                return max;
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double w = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
            double h = double.IsInfinity(availableSize.Height) ? 32 : availableSize.Height;
            return new Size(Math.Max(0, w), Math.Max(0, h));
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 8 || h < 8) return;

            const double left = 2;
            double right = Math.Max(left + 1, w - 4);
            double top = 3;
            double bottom = h - 3;
            double plotW = right - left;
            double plotH = Math.Max(1, bottom - top);

            var values = new double[Capacity];
            for (int k = 0; k < _count; k++)
            {
                int idx = (_next - 1 - k + Capacity * 2) % Capacity;
                values[Capacity - 1 - k] = _samples[idx];
            }

            double max = 0;
            for (int i = 0; i < Capacity; i++)
            {
                if (values[i] > max) max = values[i];
            }
            double scaleMax = Math.Max(64.0 * 1024.0, max * 1.15);

            // 淡淡的水平参考线：基线必画，上方两条按 1/3、2/3 处。
            Brush grid = GridBrush ?? FallbackGrid;
            var gridPen = new Pen(grid, 1.0);
            dc.DrawLine(gridPen, new Point(left, bottom), new Point(right, bottom));
            dc.PushOpacity(0.42);
            dc.DrawLine(gridPen, new Point(left, top + plotH * 0.25), new Point(right, top + plotH * 0.25));
            dc.DrawLine(gridPen, new Point(left, top + plotH * 0.50), new Point(right, top + plotH * 0.50));
            dc.DrawLine(gridPen, new Point(left, top + plotH * 0.75), new Point(right, top + plotH * 0.75));
            dc.Pop();

            var pts = new Point[Capacity];
            for (int i = 0; i < Capacity; i++)
            {
                double x = left + plotW * i / (Capacity - 1);
                double v = values[i] / scaleMax;
                if (v < 0) v = 0;
                if (v > 1) v = 1;
                double y = bottom - v * plotH;
                pts[i] = new Point(x, y);
            }

            Brush lineBrush = LineBrush ?? FallbackLine;
            Color lineColor = (lineBrush as SolidColorBrush) != null
                ? ((SolidColorBrush)lineBrush).Color
                : Color.FromRgb(0x4F, 0x6B, 0xED);

            var areaFill = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x3C, lineColor.R, lineColor.G, lineColor.B), 0),
                    new GradientStop(Color.FromArgb(0x00, lineColor.R, lineColor.G, lineColor.B), 1),
                },
            };
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));

            var area = new StreamGeometry();
            using (var gc = area.Open())
            {
                gc.BeginFigure(pts[0], true, true);
                AppendBezierRun(gc, pts);
                gc.LineTo(new Point(pts[pts.Length - 1].X, bottom), false, false);
                gc.LineTo(new Point(pts[0].X, bottom), false, false);
            }
            dc.DrawGeometry(areaFill, null, area);

            var line = new StreamGeometry();
            using (var gc = line.Open())
            {
                gc.BeginFigure(pts[0], false, false);
                AppendBezierRun(gc, pts);
            }
            var linePen = new Pen(lineBrush, 1.8)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            dc.DrawGeometry(null, linePen, line);

            // 当前值圆点。
            Point last = pts[pts.Length - 1];
            dc.DrawEllipse(lineBrush, null, last, 2.4, 2.4);

            dc.Pop();
        }

        private static void AppendBezierRun(StreamGeometryContext gc, Point[] pts)
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Point p0 = pts[i == 0 ? 0 : i - 1];
                Point p1 = pts[i];
                Point p2 = pts[i + 1];
                Point p3 = pts[i + 2 < pts.Length ? i + 2 : pts.Length - 1];
                var c1 = new Point(
                    p1.X + (p2.X - p0.X) / 6.0,
                    p1.Y + (p2.Y - p0.Y) / 6.0);
                var c2 = new Point(
                    p2.X - (p3.X - p1.X) / 6.0,
                    p2.Y - (p3.Y - p1.Y) / 6.0);
                gc.BezierTo(c1, c2, p2, true, true);
            }
        }
    }
}
