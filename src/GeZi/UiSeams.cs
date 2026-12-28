// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using System.Windows;

namespace GeZi
{
    /// <summary>界面上的「需要人来点一下」的接缝（seam）。</summary>
    public static class UiSeams
    {
        /// <summary>删除本地文件前的确认。参数：owner 窗口、正文。</summary>
        public static Func<Window, string, bool> ConfirmDeleteLocalFiles = DefaultConfirmDelete;

        private static bool DefaultConfirmDelete(Window owner, string text)
        {
            var ans = AppDialog.Show(owner, text, "删除本地文件",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            return ans == MessageBoxResult.Yes;
        }
    }
}
