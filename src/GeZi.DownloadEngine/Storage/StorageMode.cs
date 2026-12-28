// GeZi 鸽子下载器 — 多网盘下载器

namespace GeZi.DownloadEngine.Storage;

/// <summary>落盘策略选择。</summary>
public enum StorageMode
{
    /// <summary>顺序落盘（）—— 默认。</summary>
    Sequential = 0,

    /// <summary>共写落盘（，bezzad 原生行为）。</summary>
    Shared = 1,
}
