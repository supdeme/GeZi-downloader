// GeZi —— 多网盘下载器 (Multi-cloud downloader)

// ---- 诊断快照类型（2026-10-29 从 Legacy 自研引擎迁出） ----

using System;

namespace GeZi.DownloadEngine
{
    /// <summary>一次下载的**诊断快照** —— 供 UI 的诊断面板消费（结构化数据，不需要解析日志文本）。</summary>
    public class DiagnosticsSnapshot
    {
        /// <summary>任务名（文件名）。</summary>
        public string Name { get; set; }
        /// <summary>目标文件**完整路径**。</summary>
        public string Dest { get; set; }
        /// <summary>即时速度（字节/秒，EWMA 平滑值）。</summary>
        public double Speed { get; set; }
        /// <summary>当前活跃连接数。</summary>
        public int ActiveConnections { get; set; }
        /// <summary>本次任务实际启用的并发上限。</summary>
        public int WorkerCount { get; set; }
        /// <summary>已完成分片数。</summary>
        public int PartsDone { get; set; }
        /// <summary>分片总数。</summary>
        public int PartsTotal { get; set; }
        /// <summary>累计已写的字节数。</summary>
        public long DoneBytes { get; set; }
        /// <summary>文件总大小（0 = 未知）。</summary>
        public long TotalBytes { get; set; }
        /// <summary>累计抢占次数（慢连接被掐掉的次数）。</summary>
        public int PreemptedCount { get; set; }
        /// <summary>是否处于「边下边播」的合并模式。</summary>
        public bool MergeMode { get; set; }
        /// <summary>合并模式下已按序合并的字节数。</summary>
        public long MergedBytes { get; set; }
        /// <summary>对端 IP 分布描述（"1.2.3.4×120, 5.6.7.8×3"，空串 = 无样本）。</summary>
        public string PeerIps { get; set; }
        /// <summary>是否已判定为停滞。</summary>
        public bool Stalled { get; set; }
        /// <summary>快照时间。</summary>
        public DateTime Timestamp { get; set; }
    }
}
