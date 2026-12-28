// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.Core.Support
{
    /// <summary>速度档位（设置页「网络与下载」卡片标题右侧的三档滑块）。</summary>
    public static class SpeedTier
    {
        /// <summary>标准档：滑块白色，单文件最高 512 条连接（等于正常态夸克实测拐点）。</summary>
        public const int Standard = 0;

        /// <summary>输出档：滑块金色，单文件最高 1024 条连接。</summary>
        public const int Boost = 1;

        /// <summary>超载档：滑块红色，单文件最高 2048 条连接。</summary>
        public const int Overload = 2;

        /// <summary>档位数量（滑块的分段数）。</summary>
        public const int TierCount = 3;

        /// <summary>标准档的并发天花板（512）。</summary>
        public const int StandardCeiling = 512;

        /// <summary>输出档的并发天花板（1024）。</summary>
        public const int BoostCeiling = 1024;

        /// <summary>超载档的并发天花板（2048）。</summary>
        public const int OverloadCeiling = 2048;

        /// <summary>把任意整数归一到合法档位。</summary>
        public static int Normalize(int tier)
        {
            if (tier < Standard) return Standard;
            if (tier > Overload) return Overload;
            return tier;
        }

        /// <summary>某一档允许的最大并发连接数。</summary>
        public static int Ceiling(int tier)
        {
            switch (Normalize(tier))
            {
                case Boost: return BoostCeiling;
                case Overload: return OverloadCeiling;
                default: return StandardCeiling;
            }
        }

        /// <summary>档位中文名（界面滑块的三段文案与提示都用它，避免两处各写一份）。</summary>
        public static string Name(int tier)
        {
            switch (Normalize(tier))
            {
                case Boost: return "输出";
                case Overload: return "超载";
                default: return "标准";
            }
        }

        /// <summary>一句话说明（显示在滑块下方）。</summary>
        public static string Hint(int tier)
        {
            switch (Normalize(tier))
            {
                case Boost:
                    return "输出：单文件最多 1024 条连接。连接多、并发高，适合大文件赶时间。";
                case Overload:
                    return "超载：单文件最多 2048 条连接。极限压榨带宽，对路由器和网盘风控压力最大。";
                default:
                    return "标准：单文件最多 512 条连接。最稳，也最不容易触发网盘限流。";
            }
        }

        /// <summary>把期望连接数夹到当前档位的天花板。</summary>
        public static int Clamp(int threads, int tier)
        {
            if (threads <= 0) return threads;
            int ceiling = Ceiling(tier);
            return threads > ceiling ? ceiling : threads;
        }

        /// <summary>某个档位下「界面上应该出现哪些并发档位」。</summary>
        public static int[] VisiblePresets(int[] allPresets, int tier)
        {
            if (allPresets == null || allPresets.Length == 0) return new int[0];
            int ceiling = Ceiling(tier);
            int n = 0;
            for (int i = 0; i < allPresets.Length; i++)
            {
                if (allPresets[i] <= ceiling) n++;
            }
            // 一个都不满足时至少保留最小那档，避免下拉变空。
            if (n == 0)
            {
                int smallest = allPresets[0];
                for (int i = 1; i < allPresets.Length; i++)
                {
                    if (allPresets[i] < smallest) smallest = allPresets[i];
                }
                return new[] { smallest };
            }
            var result = new int[n];
            int k = 0;
            for (int i = 0; i < allPresets.Length; i++)
            {
                if (allPresets[i] <= ceiling) result[k++] = allPresets[i];
            }
            return result;
        }
    }
}
