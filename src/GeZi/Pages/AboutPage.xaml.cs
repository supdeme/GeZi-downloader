// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GeZi
{
    public partial class AboutPage : UserControl
    {
        public AboutPage()
        {
            InitializeComponent();
        }

        private MainWindow Host
        {
            get { return Window.GetWindow(this) as MainWindow; }
        }

        private void OnAboutBilibili(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnAboutBilibili(sender, e);
        }

        private void OnAboutCheckUpdate(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnAboutCheckUpdate(sender, e);
        }

        private void OnAboutGithub(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnAboutGithub(sender, e);
        }

        private void OnAboutReward(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnAboutReward(sender, e);
        }
    }
}
