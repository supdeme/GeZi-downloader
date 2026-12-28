// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeZi.Core.Api;
using GeZi.Providers.Pan115;
using GeZi.Providers.PikPak;

namespace GeZi
{
    /// <summary>115网盘 / PikPak 账密登录小窗（模态）。</summary>
    public partial class PanPasswordLoginWindow : Window
    {
        private readonly PanKind _kind;

        /// <summary>PikPak 设备指纹：配置已有则复用，否则新生成并经 OutDeviceId 回传。</summary>
        private readonly string _deviceId;

        private CancellationTokenSource _cts;

        /// <summary>根内容（FitToContent 重新取高度用）。</summary>
        private FrameworkElement _rootPanel;

        /// <summary>当前是否显示明文密码（眼睛按钮切换）。</summary>
        private bool _showPassword;

        /// <summary>115网盘登录成功后的整串 Cookie（k=v; k=v）。</summary>
        public string OutCookie { get; private set; }

        /// <summary>PikPak 登录成功后的 refresh_token（无前缀，调用方自行加 pprt:）。</summary>
        public string OutRefreshToken { get; private set; }

        /// <summary>PikPak 本次登录用的设备指纹（调用方须保存复用）。</summary>
        public string OutDeviceId { get; private set; }

        /// <param name="kind">只支持 Pan115 / PikPak。</param>
        /// <param name="existingDeviceId">PikPak 已保存的设备指纹；null/空 = 新生成。</param>
        public PanPasswordLoginWindow(PanKind kind, string existingDeviceId = null)
        {
            InitializeComponent();
            _kind = kind;
            _deviceId = string.IsNullOrEmpty(existingDeviceId)
                ? Guid.NewGuid().ToString("N")
                : existingDeviceId;

            string name = kind == PanKind.PikPak ? "PikPak" : "115网盘";
            Title = name + " 登录";
            HintText.Text = kind == PanKind.PikPak
                ? "用账号 + 密码登录。境外接口需网络可达。"
                : "用邮箱 + 密码登录。";
            AccountLabel.Text = kind == PanKind.PikPak ? "账号（邮箱 / 手机号）" : "邮箱";

            // 与其它弹窗统一外壳：自绘标题栏 + 主题底色 + 按内容取高度（窗口贴合内容，不留大片空白）。
            DialogChrome.StyleWindow(this, 440, 300);
            var surface = TryFindResource("SurfaceBrush") as Brush;
            if (surface != null) Background = surface;
            _rootPanel = Content as FrameworkElement;
            DialogChrome.FitToContent(this, _rootPanel, 440);

            Loaded += (s, e) => { AccountBox.Focus(); };
            Closed += OnClosedCleanup;
        }

        private async void OnLoginClick(object sender, RoutedEventArgs e)
        {
            string account = (AccountBox.Text ?? "").Trim();
            string password = _showPassword ? (PasswordPlain.Text ?? "") : (PasswordInput.Password ?? "");
            if (account.Length == 0 || password.Length == 0)
            {
                SetStatus("请填写账号和密码。", true);
                return;
            }

            LoginBtn.IsEnabled = false;
            AccountBox.IsEnabled = false;
            PasswordInput.IsEnabled = false;
            PasswordPlain.IsEnabled = false;
            SetStatus("正在登录…", false);
            _cts = new CancellationTokenSource();
            try
            {
                if (_kind == PanKind.Pan115)
                {
                    throw new NotSupportedException("115 网盘请用「内嵌登录」或手动粘贴 Cookie。");
                }
                else
                {
                    var result = await PikPakClient.LoginAsync(account, password, _deviceId, _cts.Token);
                    OutRefreshToken = result.refreshToken;
                    OutDeviceId = _deviceId;
                }
                // 成功即关窗，调用方读 Out* 属性。
                DialogResult = true;
            }
            catch (OperationCanceledException)
            {
                // 窗口已关、登录被取消：不再写状态。
            }
            catch (Exception ex)
            {
                // 失败不关窗：状态行显示原因，可改完重试。
                SetStatus("登录失败：" + ex.Message, true);
                LoginBtn.IsEnabled = true;
                AccountBox.IsEnabled = true;
                PasswordInput.IsEnabled = true;
                PasswordPlain.IsEnabled = true;
            }
        }

        /// <summary>眼睛按钮：密码框与明文框互相切换并同步文本。</summary>
        private void OnTogglePassword(object sender, RoutedEventArgs e)
        {
            _showPassword = !_showPassword;
            if (_showPassword)
            {
                PasswordPlain.Text = PasswordInput.Password ?? "";
                PasswordPlain.Visibility = Visibility.Visible;
                PasswordInput.Visibility = Visibility.Collapsed;
                PasswordPlain.Focus();
                PasswordPlain.CaretIndex = PasswordPlain.Text.Length;
                EyeIcon.Data = (Geometry)FindResource("IconEyeOff");
                EyeBtn.ToolTip = "隐藏密码";
                System.Windows.Automation.AutomationProperties.SetName(EyeBtn, "隐藏密码");
            }
            else
            {
                PasswordInput.Password = PasswordPlain.Text ?? "";
                PasswordInput.Visibility = Visibility.Visible;
                PasswordPlain.Visibility = Visibility.Collapsed;
                PasswordInput.Focus();
                EyeIcon.Data = (Geometry)FindResource("IconEye");
                EyeBtn.ToolTip = "显示密码";
                System.Windows.Automation.AutomationProperties.SetName(EyeBtn, "显示密码");
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnClosedCleanup(object sender, EventArgs e)
        {
            var cts = _cts;
            _cts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { /* 已释放/已取消，忽略 */ }
                cts.Dispose();
            }
        }

        /// <summary>状态行：错误用危险色，过程提示用二级灰。</summary>
        private void SetStatus(string text, bool isError)
        {
            StatusText.Text = text ?? "";
            StatusText.Visibility = Visibility.Visible;
            StatusText.SetResourceReference(TextBlock.ForegroundProperty,
                isError ? "DangerBrush" : "TextSecondaryBrush");
            // 状态行出现后按内容重新取高度，窗口跟着长高而不是把内容挤出去。
            if (_rootPanel != null)
                DialogChrome.FitToContent(this, _rootPanel, 420);
        }
    }
}