// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace GeZi
{
    /// <summary>独立运行日志窗口（非模态）。关闭后日志继续收进内存，再次打开可重建查看。</summary>
    public partial class LogWindow : Window
    {
        public event Action<bool> VerboseChanged;
        public event Action ExportRequested;

        private bool _ready;

        public LogWindow()
        {
            InitializeComponent();
            DialogChrome.StyleWindow(this, 780, 500);
            DialogChrome.SetWindowSurface(this, "DialogBgBrush", "BorderBrushStrong");
            _ready = true;
        }

        /// <summary>窗口是否正显示在屏幕上且没有被最小化。</summary>
        public bool IsViewOnScreen
        {
            get
            {
                try
                {
                    return IsVisible && WindowState != WindowState.Minimized;
                }
                catch
                {
                    return false;
                }
            }
        }

        public void SetVerbose(bool verbose)
        {
            _ready = false;
            try
            {
                LogVerboseRadio.IsChecked = verbose;
                LogBriefRadio.IsChecked = !verbose;
            }
            finally
            {
                _ready = true;
            }
        }

        /// <summary>每帧最多追加的行数（逐行输出，太快就失去「一行一行」的感觉）。</summary>
        private const int LinesPerTick = 4;

        private readonly Queue<string> _pendingLines = new Queue<string>();
        private DispatcherTimer _lineTimer;
        private string _fullText;
        private int _loadToken;

        /// <summary>
        /// 2026-12-26（用户：「日志为什么直接是从头显示到尾这多慢呀，播放动画的只是刚刚好用户看到的这一部分就好了」）：
        /// 只对当前视口内的最后 ~20 行做逐行出现动画，其余行一次性显示（瞬间），
        /// 不再从头到尾慢慢播 1.5 秒。做法同 iOS willDisplayCell / Web IntersectionObserver：
        /// 动画只给「用户真正看得到的那一屏」。
        /// </summary>
        private const int VisibleTailLines = 20;

        public void SetText(string text)
        {
            try
            {
                text = text ?? "";
                if (string.Equals(_fullText, text, StringComparison.Ordinal)) return;
                _fullText = text;
                _loadToken++;
                _pendingLines.Clear();

                var lines = new List<string>();
                int start = 0;
                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == '\n')
                    {
                        lines.Add(text.Substring(start, i - start + 1));
                        start = i + 1;
                    }
                }
                if (start < text.Length) lines.Add(text.Substring(start));

                int prefixCount = Math.Max(0, lines.Count - VisibleTailLines);
                var prefix = new StringBuilder();
                for (int i = 0; i < prefixCount; i++) prefix.Append(lines[i]);
                LogBox.Text = prefix.ToString();
                for (int i = prefixCount; i < lines.Count; i++) _pendingLines.Enqueue(lines[i]);

                StartLineTimer();
            }
            catch
            {
                // 重画失败保留上一版；下次重建再尝试
            }
        }

        public void AppendText(string text)
        {
            try
            {
                if (string.IsNullOrEmpty(text)) return;
                int start = 0;
                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == '\n')
                    {
                        _pendingLines.Enqueue(text.Substring(start, i - start + 1));
                        start = i + 1;
                    }
                }
                if (start < text.Length) _pendingLines.Enqueue(text.Substring(start));
                StartLineTimer();
            }
            catch
            {
                // 增量写入失败时保留旧内容，主窗会在下次重建补上
            }
        }

        private void StartLineTimer()
        {
            if (_pendingLines.Count == 0) return;
            if (_lineTimer == null)
            {
                _lineTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(16),
                };
                _lineTimer.Tick += (s, e) => PumpLines();
            }
            if (!_lineTimer.IsEnabled) _lineTimer.Start();
        }

        private void PumpLines()
        {
            try
            {
                if (_pendingLines.Count == 0)
                {
                    _lineTimer.Stop();
                    return;
                }
                // 队列长时每帧多吐几行，总时长控制在 ~1.5 秒；队列短时一行一行。
                int n = Math.Max(1, (int)Math.Ceiling(_pendingLines.Count / 90.0));
                if (n > LinesPerTick * 4) n = LinesPerTick * 4;
                var sb = new StringBuilder();
                for (int i = 0; i < n && _pendingLines.Count > 0; i++)
                    sb.Append(_pendingLines.Dequeue());
                LogBox.AppendText(sb.ToString());
                LogBox.ScrollToEnd();
                if (_pendingLines.Count == 0) _lineTimer.Stop();
            }
            catch
            {
                // 追加失败时停止，保留已显示部分
                try { _lineTimer.Stop(); } catch { }
            }
        }

        private void OnVerboseChanged(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            try { VerboseChanged?.Invoke(LogVerboseRadio.IsChecked == true); }
            catch
            {
                // 档位切换的回调异常不应打断日志窗口本身
            }
        }

        private void OnExportClick(object sender, RoutedEventArgs e)
        {
            try { ExportRequested?.Invoke(); }
            catch
            {
                // 导出入口失败时保留窗口与现有日志
            }
        }
    }
}
