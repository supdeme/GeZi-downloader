// GeZi - 鸽子下载器

using System.Threading;
using System.Threading.Tasks;

namespace GeZi.DownloadEngine.Resume;

/// <summary>不存续传的空实现。作为 DownloadConfiguration.ResumeStore 的默认值， 保证「不显式开启就没有任何磁盘副作用」。</summary>
public sealed class NullResumeStore : IResumeStore
{
    public static readonly NullResumeStore Instance = new NullResumeStore();

    public string Name => "null";

    public Task<ResumeState> LoadAsync(string key, CancellationToken cancel)
    {
        return Task.FromResult<ResumeState>(null);
    }

    public Task SaveAsync(string key, ResumeState state, CancellationToken cancel)
    {
        return Task.FromResult(0);
    }

    public Task ClearAsync(string key, CancellationToken cancel)
    {
        return Task.FromResult(0);
    }

    public Task ArchiveAsync(string key, string reason, CancellationToken cancel)
    {
        return Task.FromResult(0);
    }
}
