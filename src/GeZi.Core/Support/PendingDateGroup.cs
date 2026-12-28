// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.Core.Support
{
    /// <summary>续传任务的「日期分组」判据（今天 / 昨天 / 更早）。</summary>
    public static class PendingDateGroup
    {
        /// <summary>分组标签：今天 / 昨天 / M月d日 / 更早。</summary>
        public static string Label(long createdAtTicks, DateTime today)
        {
            if (createdAtTicks <= 0) return "更早";
            DateTime t;
            try { t = new DateTime(createdAtTicks, DateTimeKind.Local); }
            catch { return "更早"; }

            DateTime date = t.Date;
            if (date == today.Date) return "今天";
            if (date == today.Date.AddDays(-1)) return "昨天";
            if (t.Year == today.Year) return t.ToString("M月d日");
            return "更早";
        }

        /// <summary>组间排序：今天 0 / 昨天 1 / 同年更早 2 / 跨年或未知 3。</summary>
        public static int Order(long createdAtTicks, DateTime today)
        {
            if (createdAtTicks <= 0) return 3;
            DateTime t;
            try { t = new DateTime(createdAtTicks, DateTimeKind.Local); }
            catch { return 3; }

            DateTime date = t.Date;
            if (date == today.Date) return 0;
            if (date == today.Date.AddDays(-1)) return 1;
            if (t.Year == today.Year) return 2;
            return 3;
        }

        /// <summary>当前进程所在时区的「今天」（重载里用 DateTime.Today）。</summary>
        public static string Label(long createdAtTicks) { return Label(createdAtTicks, DateTime.Today); }

        /// <summary>当前进程所在时区的分组排序。</summary>
        public static int Order(long createdAtTicks) { return Order(createdAtTicks, DateTime.Today); }
    }
}
