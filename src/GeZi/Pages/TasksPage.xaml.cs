// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GeZi
{
    public partial class TasksPage : UserControl
    {
        public TasksPage()
        {
            InitializeComponent();
        }

        private MainWindow Host
        {
            get { return Window.GetWindow(this) as MainWindow; }
        }

        private void OnClearDone(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnClearDone(sender, e);
        }

        private void OnListPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnListPreviewMouseDown(sender, e);
        }

        private void OnLocateTaskFile(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnLocateTaskFile(sender, e);
        }

        private void OnOpenHistory(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnOpenHistory(sender, e);
        }

        private void OnOpenLogWindow(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnOpenLogWindow(sender, e);
        }

        private void OnOpenOutDir(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnOpenOutDir(sender, e);
        }

        private void OnOpenPendingEntry(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnOpenPendingEntry(sender, e);
        }

        private void OnOpenTaskFile(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnOpenTaskFile(sender, e);
        }

        private void OnPauseAllOrResume(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnPauseAllOrResume(sender, e);
        }

        private void OnTaskCancel(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskCancel(sender, e);
        }

        private void OnTaskContextMenuOpened(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskContextMenuOpened(sender, e);
        }

        private void OnTaskDeleteLocal(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskDeleteLocal(sender, e);
        }

        private void OnTaskFilterChanged(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskFilterChanged(sender, e);
        }

        private void OnTaskListContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskListContextMenuOpening(sender, e);
        }

        private void OnTaskListRightClick(object sender, MouseButtonEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskListRightClick(sender, e);
        }

        private void OnTaskPauseResume(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskPauseResume(sender, e);
        }

        private void OnTaskRetry(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskRetry(sender, e);
        }

        private void OnTaskTogglePause(object sender, RoutedEventArgs e)
        {
            var h = Host;
            if (h != null) h.OnTaskTogglePause(sender, e);
        }
    }
}
