// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeZi.Core.Api;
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
    /// <summary>迅雷账号登录窗口（手机号 + 短信验证码）。</summary>
    internal sealed class XunleiLoginWindow : Window
    {
        private readonly Action<XunleiLoginResult, string> _onSuccess;
        private readonly Action<string> _log;
        private readonly string _savedDeviceId;

        private XunleiLoginService _service;

        private TextBox _mobileBox;
        private Button _sendBtn;
        private TextBox _codeBox;
        private Button _loginBtn;
        private TextBlock _status;
        private bool _busy;

        /// <param name="savedDeviceId">上次保存的设备标识（复用可避免被当成新设备触发风控）。</param>
        /// <param name="onSuccess">登录成功回调：结果 + 设备标识（调用方负责持久化）。</param>
        /// <param name="log">日志回调（可为 null）。</param>
        public XunleiLoginWindow(string savedDeviceId,
            Action<XunleiLoginResult, string> onSuccess, Action<string> log)
        {
            _savedDeviceId = savedDeviceId ?? "";
            _onSuccess = onSuccess;
            _log = log;

            Title = "迅雷云盘 账号登录";
            ResizeMode = ResizeMode.NoResize;
            // 2026-12-22：改用 DialogChrome 统一外壳（自绘标题栏 + 主题底色 + 按内容取高度）。
            DialogChrome.StyleWindow(this, 480, 320);
            var surface = TryFindResource("SurfaceBrush") as Brush;
            if (surface != null) Background = surface;

            _service = new XunleiLoginService(_savedDeviceId);

            BuildLayout();
            Closed += OnClosed;
        }

        /// <summary>登录成功后拿到的设备标识（调用方应持久化）。</summary>
        public string DeviceId
        {
            get { return _service == null ? _savedDeviceId : _service.DeviceId; }
        }

        private void BuildLayout()
        {
            var root = DialogChrome.DialogRoot();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var hint = DialogChrome.Hint("用手机号接收验证码登录迅雷云盘。这条路线会拿到长期刷新令牌，登录一次可以用很久。");
            Grid.SetRow(hint, 0);
            root.Children.Add(hint);

            var form = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            form.Children.Add(Label("手机号"));
            var row1 = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _mobileBox = new TextBox
            {
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 13,
                ToolTip = "接收验证码的手机号",
            };
            var tbStyle = TryFindResource("AppTextBox") as Style;
            if (tbStyle != null) _mobileBox.Style = tbStyle;
            Grid.SetColumn(_mobileBox, 0);
            row1.Children.Add(_mobileBox);

            _sendBtn = MakeButton("发送验证码", false, OnSendSms);
            _sendBtn.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(_sendBtn, 1);
            row1.Children.Add(_sendBtn);
            form.Children.Add(row1);

            form.Children.Add(Label("短信验证码"));
            var row2 = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _codeBox = new TextBox
            {
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 13,
                IsEnabled = false,
                ToolTip = "短信里收到的验证码",
            };
            if (tbStyle != null) _codeBox.Style = tbStyle;
            Grid.SetColumn(_codeBox, 0);
            row2.Children.Add(_codeBox);

            _loginBtn = MakeButton("登录", true, OnLogin);
            _loginBtn.Margin = new Thickness(8, 0, 0, 0);
            _loginBtn.IsEnabled = false;
            _loginBtn.IsDefault = true;
            Grid.SetColumn(_loginBtn, 1);
            row2.Children.Add(_loginBtn);
            form.Children.Add(row2);

            Grid.SetRow(form, 1);
            root.Children.Add(form);

            _status = new TextBlock
            {
                Text = "先填手机号，点「发送验证码」。",
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 32,
                Margin = new Thickness(0, 2, 0, 0),
            };
            _status.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            Grid.SetRow(_status, 2);
            root.Children.Add(_status);

            var cancel = DialogChrome.SecondaryButton("取消");
            cancel.IsCancel = true;
            cancel.Click += (s, e) => Close();
            var btns = DialogChrome.ButtonRow(cancel);
            btns.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(btns, 3);
            root.Children.Add(btns);

            Content = root;
            DialogChrome.FitToContent(this, root, 460);
        }

        private Button MakeButton(string text, bool primary, RoutedEventHandler onClick)
        {
            var b = new Button
            {
                Content = text,
                Width = 110,
                Height = 34,
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            var s = TryFindResource(primary ? "PrimaryButton" : "SecondaryButton") as Style;
            if (s != null) b.Style = s;
            if (onClick != null) b.Click += onClick;
            return b;
        }

        private static TextBlock Label(string text)
        {
            var t = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6),
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            return t;
        }

        private void SetStatus(string text, bool error)
        {
            if (_status == null)
                return;
            _status.Text = text ?? "";
            _status.SetResourceReference(TextBlock.ForegroundProperty,
                error ? "DangerBrush" : "TextTertiaryBrush");
        }

        private async void OnSendSms(object sender, RoutedEventArgs e)
        {
            if (_busy)
                return;

            string mobile = (_mobileBox.Text ?? "").Trim();
            if (!XunleiLoginService.IsMobile(mobile))
            {
                SetStatus("请输入正确的手机号。", true);
                _mobileBox.Focus();
                return;
            }

            _busy = true;
            _sendBtn.IsEnabled = false;
            SetStatus("正在发送验证码…", false);
            try
            {
                bool ok = await _service.SendSmsAsync(mobile).ConfigureAwait(true);
                if (ok)
                {
                    SetStatus("验证码已发送，请查看短信并填入下面的输入框。", false);
                    _codeBox.IsEnabled = true;
                    _loginBtn.IsEnabled = true;
                    _codeBox.Focus();
                    Log("迅雷：验证码已发送到 " + MaskMobile(mobile));
                }
                else
                {
                    SetStatus(_service.LastError, true);
                    Log("迅雷：发送验证码失败 —— " + _service.LastError);
                }
            }
            catch (Exception ex)
            {
                SetStatus("发送验证码失败：" + ex.Message, true);
                Log("迅雷：发送验证码异常 —— " + ex.Message);
            }
            finally
            {
                _busy = false;
                _sendBtn.IsEnabled = true;
            }
        }

        private async void OnLogin(object sender, RoutedEventArgs e)
        {
            if (_busy)
                return;

            string code = (_codeBox.Text ?? "").Trim();
            if (code.Length < 4)
            {
                SetStatus("请输入短信里的验证码。", true);
                _codeBox.Focus();
                return;
            }

            _busy = true;
            _loginBtn.IsEnabled = false;
            _sendBtn.IsEnabled = false;
            SetStatus("正在登录…", false);
            try
            {
                var result = await _service.VerifySmsAsync(code).ConfigureAwait(true);
                if (result == null || !result.Ok)
                {
                    SetStatus(_service.LastError, true);
                    Log("迅雷：登录失败 —— " + _service.LastError);
                    _loginBtn.IsEnabled = true;
                    _sendBtn.IsEnabled = true;
                    return;
                }

                Log("迅雷：账号登录成功（昵称=" + (result.NickName ?? "") + "）");
                if (_onSuccess != null)
                    _onSuccess(result, _service.DeviceId);
                Close();
            }
            catch (Exception ex)
            {
                SetStatus("登录失败：" + ex.Message, true);
                Log("迅雷：登录异常 —— " + ex.Message);
                _loginBtn.IsEnabled = true;
                _sendBtn.IsEnabled = true;
            }
            finally
            {
                _busy = false;
            }
        }

        private static string MaskMobile(string mobile)
        {
            if (string.IsNullOrEmpty(mobile) || mobile.Length < 7)
                return mobile ?? "";
            return mobile.Substring(0, 3) + "****" + mobile.Substring(mobile.Length - 4);
        }

        private void Log(string message)
        {
            if (_log != null)
                _log(message);
        }

        private void OnClosed(object sender, EventArgs e)
        {
            if (_service != null)
            {
                // 登录窗销毁时释放 WebView2 服务失败只留一份进程内残留，窗口已关，不影响下次登录
                try { _service.Dispose(); } catch { }
                _service = null;
            }
        }
    }
}
