// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Windows;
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
    /// <summary>下载期间的「保活」：阻止系统进入睡眠，让挂机下载不会因为电脑睡着而断掉。</summary>
    internal static class SleepGuard
    {
        /// <summary>当前是否已置位（避免重复调用 API）。</summary>
        private static bool _blocking;

        /// <summary>置位失败过一次就不再重试，避免刷日志。</summary>
        private static bool _failed;

        /// <summary>电源请求句柄（进程生命周期内复用）。</summary>
        private static IntPtr _powerHandle = IntPtr.Zero;

        /// <summary>是否已成功创建电源请求句柄。</summary>
        private static bool _powerReady;

        /// <summary>状态变化的日志回调（由 MainWindow 挂到界面的 Log）。</summary>
        internal static Action<string> Log;

        private static void Say(string msg)
        {
            try
            {
                var log = Log;
                if (log != null) log(msg);
            }
            catch
            {
                // 保活说明只是告知，Log 回调由界面挂载，写不进界面日志不影响保活本身
            }
        }

        /// <summary>懒创建电源请求句柄。失败不致命 —— S3 机器上老 API 就够用了。</summary>
        private static void EnsurePowerHandle()
        {
            if (_powerReady)
                return;

            try
            {
                var ctx = new NativeMethods.POWER_REQUEST_CONTEXT
                {
                    Version = NativeMethods.POWER_REQUEST_CONTEXT_VERSION,
                    Flags = NativeMethods.POWER_REQUEST_CONTEXT_SIMPLE_STRING,
                    SimpleReasonString = "GeZi: 正在下载，需要保持系统运行",
                };
                var h = NativeMethods.PowerCreateRequest(ref ctx);
                if (h != IntPtr.Zero && h != new IntPtr(-1))
                {
                    _powerHandle = h;
                    _powerReady = true;
                }
            }
            catch { /* 拿不到句柄就退回老 API */ }
        }

        /// <summary>设置保活状态。 为 true 时阻止系统睡眠，false 时释放。</summary>
        internal static void Set(bool block)
        {
            if (_failed)
                return;

            // 守卫：确保始终在同一个线程（UI 线程）上调用 —— 见类注释里"线程级"的说明。
            try
            {
                var app = Application.Current;
                var disp = app == null ? null : app.Dispatcher;
                if (disp != null && !disp.CheckAccess())
                {
                    disp.BeginInvoke(new Action(() => Set(block)));
                    return;
                }
            }
            catch { /* 取 Dispatcher 失败就按当前线程处理 */ }

            if (block == _blocking)
                return;

            bool legacyOk = false;
            bool modernOk = false;

            try
            {
                // ---- 1) 老 API：S3 机器靠它 ----
                uint flags = block
                    ? (NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED)
                    : NativeMethods.ES_CONTINUOUS;
                NativeMethods.SetThreadExecutionState(flags);
                legacyOk = true;
            }
            catch
            {
                // 老 API 失败时下面还有 PowerSetRequest；两条都不通会走 !legacyOk && !modernOk 分支统一记一次失败
            }

            // ---- 2) 新 API：S0ix（Modern Standby）靠它 ----
            EnsurePowerHandle();
            if (_powerReady)
            {
                try
                {
                    if (block)
                    {
                        bool a = NativeMethods.PowerSetRequest(
                            _powerHandle, NativeMethods.PowerRequestSystemRequired);
                        bool b = NativeMethods.PowerSetRequest(
                            _powerHandle, NativeMethods.PowerRequestExecutionRequired);
                        modernOk = a || b;
                    }
                    else
                    {
                        NativeMethods.PowerClearRequest(
                            _powerHandle, NativeMethods.PowerRequestExecutionRequired);
                        NativeMethods.PowerClearRequest(
                            _powerHandle, NativeMethods.PowerRequestSystemRequired);
                        modernOk = true;
                    }
                }
                catch
                {
                    // 新 API 失败时老 API 已置位 legacyOk；两条都不通同样由 !legacyOk && !modernOk 分支统一记录
                }
            }

            if (!legacyOk && !modernOk)
            {
                // 两条路都不通：记一次就放弃，之后不再尝试。
                _failed = true;
                _blocking = false;
                Say("阻止系统休眠失败（不影响下载）。");
                return;
            }

            _blocking = block;

            if (block)
                Say("有任务在下载，已阻止系统休眠（任务跑完会自动恢复）。");
            else
                Say("任务已全部结束，已恢复系统自动休眠。");
        }

        /// <summary>释放保活并关闭句柄（退出时调用；不调也会随进程退出自动释放）。</summary>
        internal static void Release()
        {
            Set(false);

            try
            {
                if (_powerHandle != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(_powerHandle);
                    _powerHandle = IntPtr.Zero;
                    _powerReady = false;
                }
            }
            catch
            {
                // 退出时关句柄，关不掉也会随进程退出回收
            }
        }
    }
}
