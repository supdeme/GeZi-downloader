// GeZi —— 多网盘下载器 (Multi-cloud downloader)

// ---- 面板里的「就地改名」控件（2026-11-15 用户要求） ----

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GeZi
{
    /// <summary>面板行里的「可编辑名称」控件：平时显示一段文字（带省略号）， 进入编辑态时原地换成输入框（光标竖杠 + 全选），提交后换回文字。</summary>
    internal sealed class InlineNameEditor : Grid
    {
        /// <summary>当前有几个就地改名正在进行（供 Esc 判定用）。</summary>
        private static int _editingCount;

        /// <summary>有没有正在进行的就地改名。</summary>
        /// <remarks>
        /// ⚠️ Esc 的坑：窗口用的是 <c>PreviewKeyDown</c>（**隧道**事件，由外往里），
        /// 所以窗口的处理器**先于**输入框的 KeyDown 收到 Esc。
        /// 如果窗口不认这个标志，Esc 会被当成「关掉解析历史面板」，取消不了改名。
        /// </remarks>
        internal static bool AnyEditing
        {
            get { return _editingCount > 0; }
        }

        private readonly TextBlock _label;
        private readonly TextBox _box;
        private readonly Func<string, bool> _onCommit;
        private readonly Action _onCancel;

        /// <summary>最近一次生效的名字（用来判断「用户到底改没改」）。</summary>
        private string _origin;

        /// <summary>当前是不是编辑态。</summary>
        private bool _editing;

        /// <summary>外面那层「整行可点」的按钮。</summary>
        private ButtonBase _host;

        /// <summary>那层按钮的点击处理器（编辑期间临时摘掉，免得改名被当成「打开这条」）。</summary>
        private RoutedEventHandler _hostClick;

        /// <summary>点击处理器当前是不是已经被摘掉了。</summary>
        private bool _hostDetached;

        private InlineNameEditor(
            string displayText,
            string editText,
            string styleKey,
            Func<string, bool> onCommit,
            Action onCancel)
        {
            _origin = editText ?? "";
            _onCommit = onCommit;
            _onCancel = onCancel;

            _label = new TextBlock
            {
                Text = displayText ?? "",
                Style = Application.Current.TryFindResource(styleKey) as Style,
                VerticalAlignment = VerticalAlignment.Center,
                // ⚠️ 2026-11-15 用户原话：「我不需要点击名字后可以修改，
            };

            _box = new TextBox
            {
                Text = _origin,
                Style = Application.Current.TryFindResource("InlineEditTextBox") as Style,
                // 名字很长时不要横向滚动条（面板行高是固定的，滚动条会把行撑高）；
                // 内容照样可以横向滚动（光标能移过去）。
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Visibility = Visibility.Collapsed,
            };

            Children.Add(_label);
            Children.Add(_box);

            Wire();
        }

        /// <summary>造一个可编辑的名称区域。</summary>
        /// <param name="displayText">平时显示在行里的文字。</param>
        /// <param name="editText">进入编辑态时输入框里的初始内容（一般是「要保存的那个名字」）。</param>
        /// <param name="styleKey">平时文字用的样式键（HistoryNameText）。</param>
        /// <param name="onCommit">提交回调：传入新名字（已 Trim）。</param>
        /// <param name="onCancel">取消回调（Esc）。</param>
        internal static InlineNameEditor Create(
            string displayText,
            string editText,
            string styleKey,
            Func<string, bool> onCommit,
            Action onCancel)
        {
            return new InlineNameEditor(displayText, editText, styleKey, onCommit, onCancel);
        }

        /// <summary>告诉这个控件：你外面那层「整行可点」的按钮是谁。</summary>
        /// <remarks>
        /// ⚠️ 必须告诉它，否则改名时会出这个 bug：
        ///   外层 Button 在鼠标抬起时抛 Click ⇒ 整行被当成「重新打开这条」⇒ 面板当场关掉。
        /// 编辑期间把它的点击处理器摘掉，就不会误触发。
        /// </remarks>
        internal void AttachHostButton(ButtonBase host, RoutedEventHandler clickHandler)
        {
            _host = host;
            _hostClick = clickHandler;
            _hostDetached = false;
        }

        /// <summary>进入编辑态（名字原地变成输入框，光标竖杠闪起来）。</summary>
        internal void BeginEdit()
        {
            if (_editing) return;
            _editing = true;
            _editingCount++;
            _box.Text = _origin;

            // ⚠️ 2026-11-15 用户原话：「光标的位置不对啊，默认光标不应该在最右边吗」
            _box.CaretIndex = _box.Text.Length;
            _box.Select(0, _box.Text.Length);

            _label.Visibility = Visibility.Collapsed;
            _box.Visibility = Visibility.Visible;
            // 2026-12-25（用户：「重命名这个窗口太突兀了」）：
            // 输入框淡入 + 从下方 4px 滑上来，不再硬切。
            if (UiMotion.Enabled)
            {
                try
                {
                    var shift = _box.RenderTransform as TranslateTransform;
                    if (shift == null)
                    {
                        shift = new TranslateTransform(0, 0);
                        _box.RenderTransform = shift;
                    }
                    _box.Opacity = 0;
                    shift.Y = 4;
                    _box.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
                    {
                        EasingFunction = UiMotion.EaseOut,
                    });
                    shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(160))
                    {
                        EasingFunction = UiMotion.EaseOut,
                    });
                }
                catch
                {
                    // 入场动画失败只影响观感，输入框照常可用
                }
            }

            // 编辑期间把外层那个「整行可点」的按钮的点击摘掉（见 AttachHostButton 的说明）。
            if (_host != null && _hostClick != null && !_hostDetached)
            {
                _host.Click -= _hostClick;
                _hostDetached = true;
            }

            // 焦点**延后一拍**再给：右键菜单刚点完时，菜单收尾会把焦点还给面板，
            // 不延后的话刚聚焦就被抢回去（表现就是「点了重命名但没反应」）。
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                try
                {
                    if (!_editing) return;
                    _box.Focus();
                    // 焦点可能被菜单收尾抢走过，这里再钉一次（光标始终在最右）。
                    _box.CaretIndex = _box.Text.Length;
                    _box.Select(0, _box.Text.Length);
                }
                catch
                {
                    // 延迟一拍聚焦时控件可能已卸载或编辑已结束（上面已判 _editing），失败不影响提交
                }
            }));
        }

        // ---------------- 内部 ----------------

        private void Wire()
        {
            // ⚠️ 2026-11-15 用户原话：「我不需要点击名字后可以修改，

            // ⚠️ 输入框的点击**完全不接管**，交给 WPF 原生处理。

            _box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Return)
                {
                    e.Handled = true;
                    Commit();
                }
                else if (e.Key == Key.Escape)
                {
                    // ⚠️ Esc 必须在这里吃掉，否则会冒泡到 MainWindow.PreviewKeyDown
                    //    ⇒ 整个「解析历史」面板被关掉（用户只是想取消改名）。
                    e.Handled = true;
                    Cancel();
                }
            };

            // 点走（失焦）也提交 —— 和文件管理器一个习惯。
            _box.LostFocus += (s, e) =>
            {
                if (_editing) Commit();
            };
        }

        /// <summary>提交：名字没变就什么都不做；变了就交给上层保存并就地更新文字。</summary>
        private void Commit()
        {
            if (!_editing) return;
            string newName = (_box.Text ?? "").Trim();
            if (newName.Length == 0)
            {
                Cancel();
                return;
            }
            if (string.Equals(newName, _origin, StringComparison.Ordinal))
            {
                // 没改 ⇒ 不写盘、不刷日志，直接收起输入框。
                EndEdit();
                return;
            }

            // 先把编辑态关掉：回调里可能要刷新界面，那会再触发一次 LostFocus，
            // 不先关就会走两遍提交逻辑。
            _editing = false;

            bool ok = false;
            try { ok = _onCommit != null && _onCommit(newName); }
            catch { ok = false; }

            if (ok)
            {
                _origin = newName;
                _box.Text = newName;
                _label.Text = newName;
            }
            else
            {
                _box.Text = _origin;
            }
            EndEdit();
        }

        /// <summary>取消：名字保持原样。</summary>
        private void Cancel()
        {
            if (!_editing) return;
            EndEdit();
            _box.Text = _origin;
            try { _onCancel?.Invoke(); } catch { /* 名字已还原成 _origin，_onCancel 只用于通知宿主刷新，失败不影响取消结果 */ }
        }

        /// <summary>退出编辑态：输入框收起、名字显示出来。</summary>
        private void EndEdit()
        {
            _editing = false;
            if (_editingCount > 0) _editingCount--;
            _box.Visibility = Visibility.Collapsed;
            _label.Visibility = Visibility.Visible;

            // 把外层按钮的点击恢复原样。
            if (_host != null && _hostClick != null && _hostDetached)
            {
                _host.Click += _hostClick;
                _hostDetached = false;
            }
        }
    }
}
