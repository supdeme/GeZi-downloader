// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GeZi
{
    public partial class SettingsPage : UserControl
    {
        public SettingsPage()
        {
            InitializeComponent();
        }

        private MainWindow Host
        {
            get { return Window.GetWindow(this) as MainWindow; }
        }

        private void OnClipboardAutoParseChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnClipboardAutoParseChanged(sender, e);
        }

        private void OnDiskMediaClick(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnDiskMediaClick(sender, e);
        }

        private void OnGetVlc(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnGetVlc(sender, e);
        }

        private void OnGuardedProxyChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnGuardedProxyChanged(sender, e);
        }

        private void OnGuardedSettingChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnGuardedSettingChanged(sender, e);
        }

        private void OnGuardedSettingClick(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnGuardedSettingClick(sender, e);
        }

        private void OnLinkPoolChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnLinkPoolChanged(sender, e);
        }

        private void OnMaxTotalSpeedChanged(object sender, SelectionChangedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnMaxTotalSpeedChanged(sender, e);
        }

        private void OnMemoryBufferChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnMemoryBufferChanged(sender, e);
        }

        private void OnOpenOutDir(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnOpenOutDir(sender, e);
        }

        private void OnGuardedBrowseOutDir(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnGuardedBrowseOutDir(sender, e);
        }

        private void OnPerPanSegmentChecked(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnPerPanSegmentChecked(sender, e);
        }

        private void OnRecheckPlayer(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnRecheckPlayer(sender, e);
        }

        private void OnSettingChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnSettingChanged(sender, e);
        }

        private void OnSpeedTierChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnSpeedTierChanged(sender, e);
        }

        private void OnThemeChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnThemeChanged(sender, e);
        }
    }
}
