using GeZi.DownloadEngine.Planning;

namespace GeZi.DownloadEngine.Framework;

/// <summary>分片规划的执行者：把「怎么切」交给 ， 自己只负责把结果塞进 。</summary>
public class ChunkHub
{
    private readonly DownloadConfiguration _config;

    public ChunkHub(DownloadConfiguration config)
    {
        _config = config;
    }

    /// <summary>本次实际使用的规划器（便于日志与诊断）。</summary>
    public IChunkPlanner Planner => _config?.Planner ?? StaticChunkPlanner.Instance;

    public void SetFileChunks(DownloadPackage package)
    {
        if (package.Chunks is null)
        {
            package.Chunks = Planner.Plan(package.TotalFileSize, _config);
        }
        else
        {
            package.Validate();
        }
    }
}
