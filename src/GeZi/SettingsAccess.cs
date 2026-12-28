// GeZi —— 多网盘下载器 (WPF/net48)

namespace GeZi
{
    /// <summary>设置对象的唯一所有者（2026-12-05 从宿主收口出来）。</summary>
    internal sealed class SettingsAccess
    {
        /// <summary>当前生效的设置对象（启动时由 SettingsStore.Load 填，之后整体替换只发生在导入配置）。</summary>
        public AppSettings Current { get; set; }
    }
}
