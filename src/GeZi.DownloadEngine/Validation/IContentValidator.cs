// GeZi - 鸽子下载器

using System.Threading;
using System.Threading.Tasks;
using GeZi.DownloadEngine.Transport;

namespace GeZi.DownloadEngine.Validation;

/// <summary>分片响应的守卫结论。只有 才允许把字节写进目标文件。</summary>
public enum ChunkGuardResult
{
    /// <summary>正常，可以继续写入。</summary>
    Ok = 0,

    /// <summary>服务端忽略了 Range 直接回 200。</summary>
    ResourceChanged = 1,

    /// <summary>Content-Range 起点与请求不符。</summary>
    StartMismatch = 2,
}

/// <summary>期望的内容哈希。三者按 SHA-256 → SHA-1 → MD5 的优先级只取一个用， 与自研引擎 SegmentedDownloader.VerifyContentAsync 的优先级保持一致。</summary>
public sealed class HashExpectation
{
    public string Sha256 { get; set; }

    public string Sha1 { get; set; }

    public string Md5 { get; set; }

    /// <summary>接口声明的文件长度；0 表示未提供（不参与判定）。</summary>
    public long ExpectedLength { get; set; }

    public bool IsEmpty =>
        string.IsNullOrEmpty(Sha256) &&
        string.IsNullOrEmpty(Sha1) &&
        string.IsNullOrEmpty(Md5);
}

/// <summary>内容校验结论。 表示网盘接口没给哈希，属于「未校验」而非「通过」， 上层必须把这两种情况分开显示，不能混为一谈。</summary>
public sealed class VerifyOutcome
{
    public bool Ok { get; set; }

    public bool Skipped { get; set; }

    public string Algorithm { get; set; } = "";

    public string Message { get; set; } = "";

    /// <summary>哈希与实际内容不一致。 这不等于「文件损坏」：部分网盘（实测夸克 getDownloadUrl）返回的哈希字段 与实际下发内容不符，而下载到的内容本身完整正确。</summary>
    public bool HashMismatch { get; set; }
    /// <summary>失败但可以续传：数据本身没问题，只是还有分片没写满（覆盖不全）。</summary>
    public bool Resumable { get; set; }

    /// <summary>有正面证据：真的算过哈希且相符（长度若提供也必须相符）。</summary>
    public bool Verified => Ok && !Skipped && !HashMismatch;

    /// <summary>算过哈希但不符，需要上层抽样复核后再定性（不等于文件损坏）。</summary>
    public bool NeedsReview => Ok && HashMismatch;

    public static VerifyOutcome Pass(string algorithm)
    {
        return new VerifyOutcome { Ok = true, Algorithm = algorithm, Message = algorithm + " 校验通过" };
    }

    public static VerifyOutcome Fail(string algorithm, string message)
    {
        return new VerifyOutcome { Ok = false, Algorithm = algorithm, Message = message };
    }
    /// <summary>判失败但保留续传：见 。</summary>
    public static VerifyOutcome FailResumable(string algorithm, string message)
    {
        return new VerifyOutcome { Ok = false, Resumable = true, Algorithm = algorithm, Message = message };
    }

    public static VerifyOutcome Skip(string message)
    {
        return new VerifyOutcome { Ok = true, Skipped = true, Message = message };
    }

    /// <summary>哈希不符（ = true），但本身不判失败 —— 由上层抽样复核后再决定是「元数据不可信」还是「真损坏」。</summary>
    public static VerifyOutcome Warn(string message)
    {
        return new VerifyOutcome { Ok = true, HashMismatch = true, Message = message };
    }
}

/// <summary>不可重试的分片错误：分片本身没坏、连接也没断，是「资源变了」或「服务端给的区间不对」。</summary>
public sealed class FatalChunkException : System.Exception
{
    public FatalChunkException(string message) : base(message) { }

    public FatalChunkException(string message, System.Exception inner) : base(message, inner) { }
}

/// <summary>内容校验器：负责「防止文件损坏」的整条链路 —— 下载前捕获资源标识、 每个分片请求带上 If-Range、校验分片响应区间、下载完成后比对哈希。</summary>
public interface IContentValidator
{
    string Name { get; }

    /// <summary>从一次探测响应里捕获资源标识（强 ETag 优先，回退 Last-Modified）。</summary>
    string Capture(ChunkResponse response);

    /// <summary>给分片请求带上 If-Range，让服务端在资源变更时拒绝提供区间。</summary>
    void Guard(ChunkRequest request, string validator);

    /// <summary>校验分片响应是否可以安全写入。</summary>
    ChunkGuardResult GuardChunk(ChunkRequest request, ChunkResponse response);

    /// <summary>下载完成后比对文件内容哈希。</summary>
    Task<VerifyOutcome> VerifyAsync(string path, HashExpectation expect, CancellationToken cancel);
}
