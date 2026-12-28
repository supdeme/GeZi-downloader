// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace GeZi
{
    /// <summary>任务页一级分组（网盘名）→ Resources/pans 下的品牌图标。</summary>
    public sealed class PanGroupIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = KeyOf(value as string);
            if (key == null) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri("pack://application:,,,/Resources/pans/" + key + ".png", UriKind.Absolute);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }

        private static string KeyOf(string name)
        {
            switch (name)
            {
                case "夸克网盘": return "quark";
                case "UC网盘": return "uc";
                case "阿里云盘": return "aliyun";
                case "迅雷云盘": return "xunlei";
                case "移动云盘": return "c139";
                case "115网盘": return "pan115";
                case "天翼云盘": return "tianyi";
                case "PikPak": return "pikpak";
                default: return null;
            }
        }
    }
}
