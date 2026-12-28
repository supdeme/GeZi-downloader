// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Runtime.InteropServices;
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
    /// <summary>平台原生调用集中处（net48、零 NuGet，只能走 P/Invoke）。</summary>
    internal static class NativeMethods
    {
        // ---------------- 文件删除（占用时登记重启后删除） ----------------

        internal const int MOVEFILE_DELAY_UNTIL_REBOOT = 0x4;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, int dwFlags);

        // ---------------- 窗口激活（单实例：把已有实例的主窗拉起来） ----------------

        internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        internal static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetWindowTextW(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        internal const int SW_SHOWNORMAL = 1;
        internal const int SW_RESTORE = 9;

        // ---------------- 单实例：跨进程「请把主窗拉起来」通知 ----------------

        internal const int HWND_BROADCAST = 0xFFFF;
        internal const int ASFW_ANY = -1;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern int RegisterWindowMessageW(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        internal static extern bool AllowSetForegroundWindow(int dwProcessId);

        // ---------------- 原生标题栏深浅（深色模式） ----------------

        /// <summary>让窗口的非客户区（标题栏）按新设置重画。</summary>
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        internal const uint SWP_NOSIZE = 0x0001;
        internal const uint SWP_NOMOVE = 0x0002;
        internal const uint SWP_NOZORDER = 0x0004;
        internal const uint SWP_FRAMECHANGED = 0x0020;

        // ---------------- 剪贴板变更通知 ----------------

        /// <summary>剪贴板内容已变化（由系统投递给已注册的窗口）。</summary>
        internal const int WM_CLIPBOARDUPDATE = 0x031D;

        /// <summary>注册"剪贴板有变化请通知我"。</summary>
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool AddClipboardFormatListener(IntPtr hwnd);

        /// <summary>注销剪贴板变更通知。进程退出时系统也会自动清理，显式摘掉更稳妥。</summary>
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        // ---------------- 保活：阻止系统空闲睡眠 ----------------

        /// <summary>告知系统"本程序正在使用中"，从而阻止**空闲自动睡眠**（以及可选地阻止息屏）。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint SetThreadExecutionState(uint esFlags);

        /// <summary>与上一次的状态合并（不清除之前设置的其他标志）。</summary>
        internal const uint ES_CONTINUOUS = 0x80000000;

        /// <summary>要求系统保持可用（阻止空闲睡眠）。</summary>
        internal const uint ES_SYSTEM_REQUIRED = 0x00000001;

        // 🚨
        // ← 这条是 S0ix 特有的关键：S0ix 下网络虽在，但桌面应用会被冻结。

        /// <summary>电源请求上下文（对应 POWER_REQUEST_CONTEXT）。</summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct POWER_REQUEST_CONTEXT
        {
            public uint Version;
            public uint Flags;
            [MarshalAs(UnmanagedType.LPWStr)] public string SimpleReasonString;
        }

        /// <summary>POWER_REQUEST_CONTEXT_VERSION（当前唯一取值）。</summary>
        internal const uint POWER_REQUEST_CONTEXT_VERSION = 0;

        /// <summary>POWER_REQUEST_CONTEXT_SIMPLE_STRING —— 用简单字符串作为申请理由。</summary>
        internal const uint POWER_REQUEST_CONTEXT_SIMPLE_STRING = 0x1;

        /// <summary>阻止系统自动睡眠。</summary>
        internal const int PowerRequestSystemRequired = 1;
        /// <summary>阻止 DAM 在 Modern Standby 期间挂起本进程。</summary>
        internal const int PowerRequestExecutionRequired = 3;

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern IntPtr PowerCreateRequest(ref POWER_REQUEST_CONTEXT Context);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool PowerSetRequest(IntPtr PowerRequest, int RequestType);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool PowerClearRequest(IntPtr PowerRequest, int RequestType);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CloseHandle(IntPtr hObject);
    }
}
