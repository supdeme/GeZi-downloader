// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GeZi
{
    /// <summary>Material 3 Expressive 风格的小波浪进度条：扁平圆角轨道 + 持续起伏的圆头活动段。</summary>
    public sealed class WavyProgressBar : FrameworkElement
    {
        public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
            "Minimum", typeof(double), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
            "Maximum", typeof(double), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            "Value", typeof(double), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnValueChanged));

        public static readonly DependencyProperty ActiveBrushProperty = DependencyProperty.Register(
            "ActiveBrush", typeof(Brush), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
            "TrackBrush", typeof(Brush), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
            "Thickness", typeof(double), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(4.5, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty WaveAmplitudeProperty = DependencyProperty.Register(
            "WaveAmplitude", typeof(double), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(3.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty WaveLengthProperty = DependencyProperty.Register(
            "WaveLength", typeof(double), typeof(WavyProgressBar),
            new FrameworkPropertyMetadata(40.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private static readonly Brush FallbackActiveBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x4F, 0x6B, 0xED)));
        private static readonly Brush FallbackTrackBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xE4, 0xE8, 0xF0)));

        private readonly DispatcherTimer _timer;
        private double _shown;
        private double _phase;
        private bool _loaded;

        public WavyProgressBar()
        {
            IsHitTestVisible = false;
            UseLayoutRounding = false;
            SnapsToDevicePixels = false;

            _timer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(33),
            };
            _timer.Tick += OnTick;

            Loaded += (s, e) =>
            {
                _loaded = true;
                if (TargetFraction() > 0 || _shown > 0) _timer.Start();
                InvalidateVisual();
            };
            Unloaded += (s, e) =>
            {
                _loaded = false;
                _timer.Stop();
            };
        }

        public double Minimum
        {
            get { return (double)GetValue(MinimumProperty); }
            set { SetValue(MinimumProperty, value); }
        }

        public double Maximum
        {
            get { return (double)GetValue(MaximumProperty); }
            set { SetValue(MaximumProperty, value); }
        }

        public double Value
        {
            get { return (double)GetValue(ValueProperty); }
            set { SetValue(ValueProperty, value); }
        }

        public Brush ActiveBrush
        {
            get { return (Brush)GetValue(ActiveBrushProperty); }
            set { SetValue(ActiveBrushProperty, value); }
        }

        public Brush TrackBrush
        {
            get { return (Brush)GetValue(TrackBrushProperty); }
            set { SetValue(TrackBrushProperty, value); }
        }

        public double Thickness
        {
            get { return (double)GetValue(ThicknessProperty); }
            set { SetValue(ThicknessProperty, value); }
        }

        public double WaveAmplitude
        {
            get { return (double)GetValue(WaveAmplitudeProperty); }
            set { SetValue(WaveAmplitudeProperty, value); }
        }

        public double WaveLength
        {
            get { return (double)GetValue(WaveLengthProperty); }
            set { SetValue(WaveLengthProperty, value); }
        }

        private static Brush Frozen(Brush brush)
        {
            brush.Freeze();
            return brush;
        }

        private static void OnRangeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var bar = (WavyProgressBar)d;
            bar.SyncAnimation();
        }

        private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var bar = (WavyProgressBar)d;
            bar.SyncAnimation();
        }

        private double TargetFraction()
        {
            double min = Minimum;
            double max = Maximum;
            if (double.IsNaN(min) || double.IsNaN(max) || max <= min) return 0;
            double v = Value;
            if (double.IsNaN(v)) return 0;
            double f = (v - min) / (max - min);
            if (f < 0) return 0;
            if (f > 1) return 1;
            return f;
        }

        private void SyncAnimation()
        {
            double target = TargetFraction();
            if (!_loaded)
            {
                _shown = target;
                InvalidateVisual();
                return;
            }
            if (target > 0 || _shown > 0)
            {
                if (!_timer.IsEnabled) _timer.Start();
            }
            else
            {
                _timer.Stop();
                _shown = 0;
            }
            InvalidateVisual();
        }

        private void OnTick(object sender, EventArgs e)
        {
            double target = TargetFraction();
            if (Math.Abs(_shown - target) < 0.0004)
                _shown = target;
            else
                _shown += (target - _shown) * 0.22;

            // M3 Expressive：waveSpeed = 1 wavelength/s（每 33ms 推进 2π/30 ≈ 0.209）。
            _phase += 0.209;
            if (_phase > Math.PI * 2000) _phase -= Math.PI * 2000;

            if (_shown <= 0.0001 && target <= 0.0001)
            {
                _shown = 0;
                _timer.Stop();
            }
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double w = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
            double h = double.IsInfinity(availableSize.Height) ? 16 : availableSize.Height;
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
            if (w <= 1 || h <= 1) return;

            double thickness = Math.Max(2.0, Math.Min(Thickness, h));
            double radius = thickness / 2.0;
            double midY = h / 2.0;
            double lineLength = Math.Max(0, w - thickness);
            double startX = radius;
            double trackEndX = w - radius;

            Brush track = TrackBrush ?? FallbackTrackBrush;
            Brush active = ActiveBrush ?? FallbackActiveBrush;

            double frac = Math.Max(0, Math.Min(1, _shown));
            if (frac <= 0.0001)
            {
                DrawTrackSegment(dc, track, thickness, startX, trackEndX, midY);
                return;
            }

            double fillWidth = lineLength * frac;
            double endX = startX + fillWidth;

            // M3 Expressive：active 与 track 之间留 4dp gap；track 末端画 stop indicator 圆点。
            double gap = 4.0;
            if (frac < 0.9999 && trackEndX > endX + gap + 0.5)
                DrawTrackSegment(dc, track, thickness, endX + gap, trackEndX, midY);
            if (frac < 0.9999)
                dc.DrawEllipse(track, null, new Point(trackEndX, midY), radius, radius);

            // 进度很小时画一个圆点，避免波浪退化成看不见的细线。
            if (fillWidth <= 1.0 || lineLength <= 1.0)
            {
                dc.DrawEllipse(active, null, new Point(startX, midY), radius, radius);
                return;
            }

            double maxAmp = Math.Max(0, (h - thickness) / 2.0 - 0.5);
            double amplitude = Math.Min(Math.Max(0, WaveAmplitude), maxAmp);
            double wavelength = Math.Max(8.0, WaveLength);
            double span = endX - startX;
            // M3 Expressive：整个 active 段都是波浪，不做首尾渐收。
            double taper = 0;

            // 给足够分辨率采样正弦中心线；首尾振幅渐收至中心线，与剩余直线轨道连续衔接。
            double step = 2.0;
            int segments = Math.Max(2, (int)Math.Ceiling(span / step));

            var geometry = new StreamGeometry();
            using (var gc = geometry.Open())
            {
                gc.BeginFigure(new Point(startX, midY), false, false);
                var points = new Point[segments];
                for (int i = 1; i <= segments; i++)
                {
                    double x = startX + span * i / segments;
                    points[i - 1] = WavePoint(x, startX, endX, midY, amplitude, wavelength, taper);
                }
                gc.PolyLineTo(points, true, true);
            }
            var pen = new Pen(active, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            dc.DrawGeometry(null, pen, geometry);
        }

        private static void DrawTrackSegment(DrawingContext dc, Brush brush, double thickness,
            double fromX, double toX, double midY)
        {
            if (toX <= fromX + 0.1) return;
            var pen = new Pen(brush, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            dc.DrawLine(pen, new Point(fromX, midY), new Point(toX, midY));
        }

        private Point WavePoint(double x, double startX, double endX, double midY,
            double amplitude, double wavelength, double taper)
        {
            double env = 1.0;
            if (taper > 0.01)
            {
                double ts = Math.Max(0, Math.Min(1, (x - startX) / taper));
                double te = Math.Max(0, Math.Min(1, (endX - x) / taper));
                ts = ts * ts * (3.0 - 2.0 * ts);
                te = te * te * (3.0 - 2.0 * te);
                env = ts * te;
            }
            double y = midY + amplitude * env * Math.Sin((x / wavelength) * 2.0 * Math.PI - _phase);
            return new Point(x, y);
        }
    }
}
