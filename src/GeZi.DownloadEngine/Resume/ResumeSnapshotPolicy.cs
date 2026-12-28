// GeZi - 鸽子下载器

namespace GeZi.DownloadEngine.Resume;

/// <summary>续传快照的「保存时刻」判据（2026-12-04，T10 第二关）。</summary>
public static class ResumeSnapshotPolicy
{
    /// <summary>这一轮是否应该写快照。</summary>
    /// <param name="paused">当前是否处于暂停（暂停时写盘闸门关闭，刷盘是空操作）。</param>
    /// <param name="finalSave">是否是收尾保存（完成 / 取消 / 失败）。</param>
    public static bool ShouldSave(bool paused, bool finalSave)
    {
        return finalSave || !paused;
    }

    /// <summary>把「拍摄时刻」的分片内偏移裁到「已确认落盘」的范围。</summary>
    public static long ClampToFlushed(long position, long chunkStart, long rangeLow, long flushed)
    {
        if (position < 0)
        {
            position = 0;
        }

        if (flushed < 0)
        {
            return position;
        }

        long allowed = flushed + rangeLow - chunkStart;
        if (allowed < 0)
        {
            allowed = 0;
        }

        return position > allowed ? allowed : position;
    }
}
