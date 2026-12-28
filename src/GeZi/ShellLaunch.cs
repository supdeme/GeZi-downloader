// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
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
    /// <summary>「打开外部东西」——**逐行对齐 Python Flet 版的逻辑**。</summary>
    internal static class ShellLaunch
    {
        /// <summary>诊断日志出口，由 MainWindow 注入。</summary>
        public static Action<string> Log;

        private const int SW_SHOWNORMAL = 1;
        private const int SW_RESTORE = 9;
        private const int ShellExecuteErrorThreshold = 32;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr ShellExecuteW(IntPtr hwnd, string operation,
            string file, string parameters, string directory, int showCmd);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr param);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);

        // ---- URL ----

        /// <summary>等价于 Python 的 webbrowser.open(url)（Windows 下即 os.startfile(url)）： 让系统激活**已有的默认浏览器**，不直接启动第二个 Edge。</summary>
        public static bool OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;

            long code = Fire("open", url, null);
            if (code > ShellExecuteErrorThreshold) return true;

            // 可疑时再走 Windows URL 协议桥
            long code2 = FireViaRundll32(url);
            if (code2 == 0) return true;

            // 仅真失败留日志，免点击刷屏
            Report("OpenUrl 失败 ShellExecute=" + code + " rundll32=" + code2 + "  url=" + url);
            return false;
        }

        // ---- 文件夹 ----

        /// <summary>等价于 Python 的 _open_dir_front（不选中具体文件）。</summary>
        /// <summary>用探测到的播放器打开一个 **URL**（本地播放代理用）。</summary>
        public static bool OpenUrlInPlayer(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return false;

            var player = PlayerLocator.Find();
            if (player == null || string.IsNullOrEmpty(player.ExePath))
                return false;

            Process p = null;
            try
            {
                string args = Quote(url);
                if (Path.GetFileName(player.ExePath)
                        .IndexOf("vlc", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    args = "--started-from-file " + args;
                }

                p = Process.Start(new ProcessStartInfo(player.ExePath, args)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(player.ExePath),
                });
                if (p == null)
                    return false;
                p.WaitForExit(700);
                return !p.HasExited || p.ExitCode == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (p != null) p.Dispose();
            }
        }

        public static bool OpenFolder(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                dir = Path.GetFullPath(dir);
            }
            catch { return false; }

            List<IntPtr> before = ExplorerWindows();
            string folder = Path.GetFileName(dir.TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

            // ① ShellExecute 成功即采信，不轮询
            long code = Fire("open", dir, null);
            if (code > ShellExecuteErrorThreshold) return true;

            // ② 可疑时以窗口出现复核（返回码不可靠）
            if (WaitForExplorerWindow(before, folder, 1200)) return true;

            // ③ 兜底 explore：先返回码后窗口
            long code2 = Fire("explore", dir, Path.GetDirectoryName(dir));
            if (code2 > ShellExecuteErrorThreshold) return true;
            if (WaitForExplorerWindow(before, folder, 1200)) return true;

            Report("OpenFolder 失败 open=" + code + " explore=" + code2 + "  dir=" + dir);
            return false;
        }

        // ---- 文件 ----

        /// <summary>打开本地文件：优先用探测到的播放器（边下边播需要它宽容的共享模式）。</summary>
        public static bool OpenFile(string file)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file)) return false;

            // VLC 开了不播（须手动「打开文件」）：路径混正/反斜杠，如 C:/Users/<用户名>/Downloads\xxx.mp4。
            try { file = Path.GetFullPath(file); } catch { }

            var player = PlayerLocator.Find();
            if (player != null)
            {
                Process p = null;
                try
                {
                    // VLC 单实例：已有实例时 vlc.exe "文件" 只入播放列表即退（窗口出但不播）。
                    string args = Quote(file);
                    if (!string.IsNullOrEmpty(player.ExePath)
                        && Path.GetFileName(player.ExePath)
                               .IndexOf("vlc", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        args = "--started-from-file " + args;
                    }

                    p = Process.Start(new ProcessStartInfo(player.ExePath, args)
                    {
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(player.ExePath),
                    });
                    if (p == null) return false;
                    p.WaitForExit(700);
                    return !p.HasExited || p.ExitCode == 0;
                }
                catch { return false; }
                finally { if (p != null) p.Dispose(); }
            }

            // 无播放器→系统「打开方式」
            long code = Fire("openas", file, null);
            if (code > ShellExecuteErrorThreshold) return true;
            Report("OpenFile 失败 ShellExecute=" + code + "  file=" + file);
            return false;
        }

        // ---- 供 ShellReveal 复用 ----

        /// <summary>当前所有可见的 Explorer 顶层窗口句柄。</summary>
        internal static List<IntPtr> ExplorerWindows()
        {
            var list = new List<IntPtr>();
            try
            {
                EnumWindows((h, _) =>
                {
                    if (!IsWindowVisible(h)) return true;
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    try
                    {
                        using (var proc = Process.GetProcessById((int)pid))
                        {
                            if (proc.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                                list.Add(h);
                        }
                    }
                    catch
                    {
                        // 进程退出/取不到名则跳过，枚举继续；新窗判定还看标题
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
                // EnumWindows 失败返回已收集列表；主判据是 ShellExecute 返回码
            }
            return list;
        }

        /// <summary>轮询等待"新出现的 Explorer 窗口"（或标题里含 folderName 的窗口）， 找到就置前。</summary>
        internal static bool WaitForExplorerWindow(List<IntPtr> before, string folderName, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                var now = ExplorerWindows();
                IntPtr cand = IntPtr.Zero;

                foreach (var h in now)
                {
                    if (!before.Contains(h)) { cand = h; break; }
                }
                if (cand == IntPtr.Zero && !string.IsNullOrEmpty(folderName))
                {
                    foreach (var h in now)
                    {
                        if (WindowTitle(h).IndexOf(folderName, StringComparison.OrdinalIgnoreCase) >= 0)
                        { cand = h; break; }
                    }
                }

                if (cand != IntPtr.Zero)
                {
                    ForceForeground(cand);
                    return true;
                }
                Thread.Sleep(50);
            }
            return false;
        }

        // ---- 内部 ----

        /// <summary>在**普通后台线程**调用 ShellExecute（对齐 Python 的线程模型：不显式初始化 COM）， 并把返回值带回。</summary>
        private static long Fire(string operation, string file, string lpDirectory)
        {
            long code = -1;
            var done = new ManualResetEventSlim(false);
            var t = new Thread(() =>
            {
                try
                {
                    code = ShellExecuteW(IntPtr.Zero, operation, file, null,
                                         lpDirectory, SW_SHOWNORMAL).ToInt64();
                }
                catch { code = -1; }
                finally { done.Set(); }
            });
            t.IsBackground = true;
            t.Start();
            done.Wait(2000);
            return code;
        }

        private static long FireViaRundll32(string url)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(
                    "rundll32.exe", "url.dll,FileProtocolHandler " + Quote(url))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                if (p == null) return -1;
                p.WaitForExit(1500);
                return p.HasExited ? p.ExitCode : 0;
            }
            catch { return -1; }
        }

        private static void ForceForeground(IntPtr hwnd)
        {
            try
            {
                ShowWindow(hwnd, SW_RESTORE);
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            catch
            {
                // 置前失败不影响「窗口已出现」判定
            }
        }

        private static string WindowTitle(IntPtr hwnd)
        {
            try
            {
                var sb = new StringBuilder(512);
                GetWindowTextW(hwnd, sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return ""; }
        }

        private static void Report(string message)
        {
            try { Log?.Invoke("[Shell] " + message); } catch { /* 诊断日志回调由界面挂载，记不上就放弃，ShellLaunch 的返回值不依赖它 */ }
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";
        }
    }
}
