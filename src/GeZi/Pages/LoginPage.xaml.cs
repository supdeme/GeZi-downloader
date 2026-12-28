// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GeZi
{
    public partial class LoginPage : UserControl
    {
        public LoginPage()
        {
            InitializeComponent();
        }

        private MainWindow Host
        {
            get { return Window.GetWindow(this) as MainWindow; }
        }

        private void OnAliyunVerifyLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnAliyunVerifyLogin(sender, e);
        }

        private void OnAliyunWebLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnAliyunWebLogin(sender, e);
        }

        private void OnC139WebLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnC139WebLogin(sender, e);
        }

        private void OnPan115LoginMenu(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnPan115LoginMenu(sender, e);
        }

        private void OnExportCookies(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnExportCookies(sender, e);
        }

        private void OnOpenAccounts(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnOpenAccounts(sender, e);
        }

        private void OnPanRegisterMenu(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnPanRegisterMenu(sender, e);
        }

        private void OnPikPakLoginMenu(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnPikPakLoginMenu(sender, e);
        }

        private void OnQuarkLoginMenu(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnQuarkLoginMenu(sender, e);
        }

        private void OnQuarkRegisterMenu(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnQuarkRegisterMenu(sender, e);
        }

        private void OnQuarkWebLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnQuarkWebLogin(sender, e);
        }

        private void OnSettingChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnSettingChanged(sender, e);
        }

        private void OnSettingKeyDown(object sender, KeyEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnSettingKeyDown(sender, e);
        }

        private void OnTianyiWebLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTianyiWebLogin(sender, e);
        }

        private void OnUcVerifyLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnUcVerifyLogin(sender, e);
        }

        private void OnUcWebLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnUcWebLogin(sender, e);
        }

        private void OnXunleiLoginMenu(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnXunleiLoginMenu(sender, e);
        }

        private void OnXunleiVerifyLogin(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnXunleiVerifyLogin(sender, e);
        }
    }
}
