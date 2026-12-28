// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace GeZi
{
    /// <summary>libvlc 的最小可用封装 —— **自己 P/Invoke，不引入第三方包，也不把 120 MB 的播放器打进仓库**。</summary>
    internal sealed class LibVlc : IDisposable
    {
        // ------------------------------------------------------------ DLL 定位

        /// <summary>找到用户机器上的 libvlc.dll。</summary>
        public static string FindLibVlc()
        {
            var player = PlayerLocator.FindVlc();
            if (player != null && !string.IsNullOrEmpty(player.ExePath))
            {
                string dir = Path.GetDirectoryName(player.ExePath);
                string dll = Path.Combine(dir ?? "", "libvlc.dll");
                if (File.Exists(dll))
                    return dll;
            }

            // 兜底：常见安装目录（PlayerLocator 已经查过注册表与 PATH，这里只补目录判断）
            foreach (string dir in new[]
            {
                @"C:\Program Files\VideoLAN\VLC",
                @"C:\Program Files (x86)\VideoLAN\VLC",
                @"D:\VLC",
                @"D:\Program Files\VideoLAN\VLC",
            })
            {
                string dll = Path.Combine(dir, "libvlc.dll");
                if (File.Exists(dll))
                    return dll;
            }

            return null;
        }

        // ------------------------------------------------------------ P/Invoke

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetDllDirectory(string path);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr FnNew(int argc, IntPtr argv);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnRelease(IntPtr obj);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr FnMediaNewPath(IntPtr instance, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr FnMediaNewLocation(IntPtr instance, [MarshalAs(UnmanagedType.LPUTF8Str)] string mrl);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnPlayerGetState(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr FnPlayerNewFromMedia(IntPtr media);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnPlayerSetHwnd(IntPtr player, IntPtr hwnd);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnPlayerPlay(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnPlayerSetPause(IntPtr player, int doPause);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnPlayerStop(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate long FnPlayerGetTime(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnPlayerSetTime(IntPtr player, long ms);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate long FnPlayerGetLength(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnPlayerIsPlaying(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnPlayerSetRate(IntPtr player, float rate);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate float FnPlayerGetRate(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnAudioSetVolume(IntPtr player, int volume);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnAudioGetVolume(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnPlayerSetAspect(IntPtr player, [MarshalAs(UnmanagedType.LPUTF8Str)] string ratio);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnVideoMouseInput(IntPtr player, int on);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FnVideoKeyInput(IntPtr player, int on);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnAudioSetMute(IntPtr player, int mute);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnAudioGetMute(IntPtr player);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FnTakeSnapshot(IntPtr player, uint num,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint width, uint height);

        private static readonly object LoadGate = new object();
        private static bool _loadTried;
        private static string _libPath;

        private readonly IntPtr _instance;
        private IntPtr _media;
        private IntPtr _player;

        private FnRelease _mediaRelease;
        private FnRelease _playerRelease;
        private FnRelease _instanceRelease;
        private FnPlayerSetHwnd _setHwnd;
        private FnPlayerPlay _play;
        private FnPlayerSetPause _setPause;
        private FnPlayerStop _stop;
        private FnPlayerGetTime _getTime;
        private FnPlayerSetTime _setTime;
        private FnPlayerGetLength _getLength;
        private FnPlayerIsPlaying _isPlaying;
        private FnPlayerSetRate _setRate;
        private FnPlayerGetRate _getRate;
        private FnAudioSetVolume _setVolume;
        private FnAudioGetVolume _getVolume;
        private FnPlayerSetAspect _setAspect;
        private FnVideoMouseInput _setMouseInput;
        private FnVideoKeyInput _setKeyInput;
        private FnAudioSetMute _setMute;
        private FnAudioGetMute _getMute;

        /// <summary>本机是否能用内嵌播放器（已经从 libvlc.dll 里取到全部函数）。</summary>
        /// <summary>清掉「已经探测过」的标记，下次 Available 重新找 libvlc（用户新装 VLC 后用）。</summary>
        public static void Invalidate()
        {
            lock (LoadGate)
            {
                _loadTried = false;
                _libPath = null;
            }
        }

        public static bool Available
        {
            get
            {
                lock (LoadGate)
                {
                    if (!_loadTried)
                        Probe();
                    return _libPath != null;
                }
            }
        }

        private static void Probe()
        {
            _loadTried = true;
            try
            {
                string dll = FindLibVlc();
                if (dll == null)
                    return;

                string dir = Path.GetDirectoryName(dll);
                if (!string.IsNullOrEmpty(dir))
                    SetDllDirectory(dir);   // libvlccore.dll 与 plugins 都在同一目录

                IntPtr module = LoadLibrary(dll);
                if (module == IntPtr.Zero)
                    return;

                // 只验证一个关键符号就够了：取不到就说明版本/位数不对，直接放弃。
                if (GetProcAddress(module, "libvlc_new") == IntPtr.Zero)
                    return;

                _libPath = dll;
            }
            catch
            {
                _libPath = null;
            }
        }

        /// <summary>创建一个 libvlc 实例并挂上播放器。</summary>
        public static LibVlc Create()
        {
            if (!Available)
                return null;

            try
            {
                return new LibVlc(_libPath);
            }
            catch
            {
                return null;
            }
        }

        private LibVlc(string dllPath)
        {
            string dir = Path.GetDirectoryName(dllPath);
            if (!string.IsNullOrEmpty(dir))
                SetDllDirectory(dir);

            IntPtr module = LoadLibrary(dllPath);
            if (module == IntPtr.Zero || GetProcAddress(module, "libvlc_new") == IntPtr.Zero)
                throw new InvalidOperationException("libvlc.dll 加载失败");

            var newInst = (FnNew)Marshal.GetDelegateForFunctionPointer(
                GetProcAddress(module, "libvlc_new"), typeof(FnNew));
            _instanceRelease = (FnRelease)Marshal.GetDelegateForFunctionPointer(
                GetProcAddress(module, "libvlc_release"), typeof(FnRelease));
            _mediaRelease = (FnRelease)Marshal.GetDelegateForFunctionPointer(
                GetProcAddress(module, "libvlc_media_release"), typeof(FnRelease));
            _playerRelease = (FnRelease)Marshal.GetDelegateForFunctionPointer(
                GetProcAddress(module, "libvlc_media_player_release"), typeof(FnRelease));

            _setHwnd = Bind<FnPlayerSetHwnd>(module, "libvlc_media_player_set_hwnd");
            _play = Bind<FnPlayerPlay>(module, "libvlc_media_player_play");
            _setPause = Bind<FnPlayerSetPause>(module, "libvlc_media_player_set_pause");
            _stop = Bind<FnPlayerStop>(module, "libvlc_media_player_stop");
            _getTime = Bind<FnPlayerGetTime>(module, "libvlc_media_player_get_time");
            _setTime = Bind<FnPlayerSetTime>(module, "libvlc_media_player_set_time");
            _getLength = Bind<FnPlayerGetLength>(module, "libvlc_media_player_get_length");
            _isPlaying = Bind<FnPlayerIsPlaying>(module, "libvlc_media_player_is_playing");
            _setRate = Bind<FnPlayerSetRate>(module, "libvlc_media_player_set_rate");
            _getRate = Bind<FnPlayerGetRate>(module, "libvlc_media_player_get_rate");
            _setVolume = Bind<FnAudioSetVolume>(module, "libvlc_audio_set_volume");
            _getVolume = Bind<FnAudioGetVolume>(module, "libvlc_audio_get_volume");
            // 🚨 VLC 3 里**没有** libvlc_media_player_set_aspect 这个导出（2.x 的老名字），
            _setAspect = TryBind<FnPlayerSetAspect>(module, "libvlc_video_set_aspect_ratio")
                      ?? TryBind<FnPlayerSetAspect>(module, "libvlc_media_player_set_aspect");
            _setMute = TryBind<FnAudioSetMute>(module, "libvlc_audio_set_mute");
            _getMute = TryBind<FnAudioGetMute>(module, "libvlc_audio_get_mute");

            // 🚨 这两个是「点画面没反应」的正解：
            _setMouseInput = TryBind<FnVideoMouseInput>(module, "libvlc_video_set_mouse_input");
            _setKeyInput = TryBind<FnVideoKeyInput>(module, "libvlc_video_set_key_input");

            var newMediaPath = Bind<FnMediaNewPath>(module, "libvlc_media_new_path");
            _newMediaLocation = Bind<FnMediaNewLocation>(module, "libvlc_media_new_location");
            _getState = Bind<FnPlayerGetState>(module, "libvlc_media_player_get_state");
            _takeSnapshot = Bind<FnTakeSnapshot>(module, "libvlc_video_take_snapshot");
            _playerNewFromMedia = Bind<FnPlayerNewFromMedia>(module, "libvlc_media_player_new_from_media");

            // --quiet：别往控制台喷日志（我们没控制台）；
            string[] args =
            {
                "--quiet",
                "--no-video-title-show",
                "--no-snapshot-preview",
                "--intf=dummy",
                "--no-osd",
                "--network-caching=300",
                "--file-caching=300",
                "--avcodec-hw=any",
                // 本地代理在索引区还没下到时会让请求挂着（最长 30 秒），
                // 让 VLC 自己也别因为读超时把整条流断掉重来。
                "--http-reconnect",
            };

            List<IntPtr> strings = new List<IntPtr>();
            IntPtr argv = IntPtr.Zero;
            try
            {
                foreach (string a in args)
                    strings.Add(Marshal.StringToHGlobalAnsi(a));

                argv = Marshal.AllocHGlobal(IntPtr.Size * strings.Count);
                for (int i = 0; i < strings.Count; i++)
                    Marshal.WriteIntPtr(argv, i * IntPtr.Size, strings[i]);

                _instance = newInst(strings.Count, argv);
            }
            finally
            {
                if (argv != IntPtr.Zero)
                    Marshal.FreeHGlobal(argv);

                foreach (IntPtr p in strings)
                    Marshal.FreeHGlobal(p);
            }

            if (_instance == IntPtr.Zero)
                throw new InvalidOperationException("libvlc_new 失败");

            _newMediaPath = newMediaPath;
        }

        private FnPlayerNewFromMedia _playerNewFromMedia;
        private FnMediaNewPath _newMediaPath;
        private FnMediaNewLocation _newMediaLocation;
        private FnPlayerGetState _getState;
        private FnTakeSnapshot _takeSnapshot;

        private static T Bind<T>(IntPtr module, string name) where T : class
        {
            IntPtr p = GetProcAddress(module, name);
            if (p == IntPtr.Zero)
                throw new MissingMethodException(name);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        /// <summary>取不到就返回 null，调用方自己判空 —— 老版本 VLC 缺某个导出时不至于整窗打不开。</summary>
        private static T TryBind<T>(IntPtr module, string name) where T : class
        {
            IntPtr p = GetProcAddress(module, name);
            return p == IntPtr.Zero
                ? null
                : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        /// <summary>打开一个媒体（本地文件路径或 http URL 都行），并绑定到窗口句柄。</summary>
        public bool Open(string target, IntPtr videoHwnd)
        {
            if (_instance == IntPtr.Zero)
                return false;

            CloseMedia();

            // 🚨 2026-12-13：libvlc_media_new_path 只认**本地文件路径**，把
            bool isMrl = target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                      || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                      || target.StartsWith("rtsp://", StringComparison.OrdinalIgnoreCase)
                      || target.StartsWith("file://", StringComparison.OrdinalIgnoreCase);

            _media = isMrl ? _newMediaLocation(_instance, target) : _newMediaPath(_instance, target);
            if (_media == IntPtr.Zero)
                return false;

            _player = _playerNewFromMedia(_media);
            if (_player == IntPtr.Zero)
                return false;

            if (videoHwnd != IntPtr.Zero)
                _setHwnd(_player, videoHwnd);

            return _play(_player) == 0;
        }

        public void Play()
        {
            if (_player != IntPtr.Zero)
                _play(_player);
        }

        public void SetPaused(bool paused)
        {
            if (_player != IntPtr.Zero)
                _setPause(_player, paused ? 1 : 0);
        }

        public bool IsPlaying
        {
            get { return _player != IntPtr.Zero && _isPlaying(_player) != 0; }
        }

        /// <summary>libvlc_media_player_get_state 的原值（0 无 / 1 打开中 / 2 缓冲 / 3 播放 / 4 暂停 / 5 停止 / 6 结束 / 7 出错）。</summary>
        public int State
        {
            get { return _player == IntPtr.Zero || _getState == null ? -1 : _getState(_player); }
        }

        public long TimeMs
        {
            get { return _player == IntPtr.Zero ? 0 : _getTime(_player); }
        }

        public long LengthMs
        {
            get { return _player == IntPtr.Zero ? 0 : _getLength(_player); }
        }

        public void SeekTo(long ms)
        {
            if (_player != IntPtr.Zero && ms >= 0)
                _setTime(_player, ms);
        }

        public float Rate
        {
            get { return _player == IntPtr.Zero ? 1f : _getRate(_player); }
            set
            {
                if (_player != IntPtr.Zero)
                    _setRate(_player, value <= 0f ? 1f : value);
            }
        }

        public int Volume
        {
            get { return _player == IntPtr.Zero ? 0 : _getVolume(_player); }
            set
            {
                if (_player != IntPtr.Zero)
                    _setVolume(_player, value < 0 ? 0 : (value > 100 ? 100 : value));
            }
        }

        /// <summary>把画面区的鼠标/键盘交还给我们自己的界面。</summary>
        public void TakeOverInput()
        {
            if (_player == IntPtr.Zero)
                return;

            try { if (_setMouseInput != null) _setMouseInput(_player, 0); } catch { }
            try { if (_setKeyInput != null) _setKeyInput(_player, 0); } catch { }
        }

        /// <summary>静音开关（不影响 的取值）。</summary>
        public bool Muted
        {
            get { return _player != IntPtr.Zero && _getMute != null && _getMute(_player) != 0; }
            set
            {
                if (_player != IntPtr.Zero && _setMute != null)
                    _setMute(_player, value ? 1 : 0);
            }
        }

        /// <summary>画面比例：null / 空 = 按视频原始比例适应窗口；"16:9"、"4:3"、"1:1" 强制拉伸。</summary>
        public void SetAspect(string ratio)
        {
            if (_player == IntPtr.Zero || _setAspect == null)
                return;
            try { _setAspect(_player, string.IsNullOrEmpty(ratio) ? null : ratio); } catch { }
        }

        /// <summary>把当前画面存成 PNG。</summary>
        public bool TakeSnapshot(string filePath)
        {
            if (_player == IntPtr.Zero || _takeSnapshot == null || string.IsNullOrEmpty(filePath))
                return false;
            return _takeSnapshot(_player, 0, filePath, 0, 0) == 0;
        }

        private void CloseMedia()
        {
            if (_player != IntPtr.Zero)
            {
                try { _stop(_player); } catch { }
                try { _playerRelease(_player); } catch { }
                _player = IntPtr.Zero;
            }

            if (_media != IntPtr.Zero)
            {
                try { _mediaRelease(_media); } catch { }
                _media = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            CloseMedia();

            if (_instance != IntPtr.Zero)
            {
                try { _instanceRelease(_instance); } catch { }
            }

            GC.SuppressFinalize(this);
        }
    }
}
