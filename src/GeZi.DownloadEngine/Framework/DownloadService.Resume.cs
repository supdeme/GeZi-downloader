// GeZi —— 多网盘下载器 (Multi-cloud downloader)

// DownloadService partial（拆分自 DownloadService.cs）：断点续传、快照保存与阶段调度

using GeZi.DownloadEngine.Framework.Extensions.Helpers;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeZi.DownloadEngine.Planning;
using GeZi.DownloadEngine.Resume;
using GeZi.DownloadEngine.Storage;
using GeZi.DownloadEngine.Validation;
using GeZi.DownloadEngine.Transport;
using GeZi.DownloadEngine.Media;

namespace GeZi.DownloadEngine.Framework;

public partial class DownloadService : AbstractDownloadService
{
    // 阶段3：续传+校验
    private string _resumeKey;

    /// <summary>上一次成功保存时的「进展签名」（见 ）。</summary>
    private long _lastResumeSignature;

    private CancellationTokenSource _resumeSaveCts;

    private Task _resumeSaveTask;

    /// <summary>收尾阶段的「延迟显示」计时器（2026-10-25）。</summary>
    private CancellationTokenSource _phaseDelayCts;

    private const int PhaseShowDelayMs = 400;

    /// <summary>读续传状态。任何不一致（总长变了、资源标识变了、分片表不连续）都当没有续传并清掉旧状态。</summary>
    private async Task<ResumeState> LoadResumeAsync(long totalBytes, string validatorValue, CancellationToken cancel)    {
        IResumeStore store = Options.ResumeStore;
        if (store == null || string.IsNullOrEmpty(_resumeKey) || totalBytes <= 0)
        {
            return null;
        }

        ResumeState state;
        try
        {
            state = await store.LoadAsync(_resumeKey, cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }

        if (state == null)
        {
            return null;
        }

        // 2026-11-01（方案 C）：不再要求严格连续。分片表**完整覆盖**（首 0、末到尾部）即可用，中间洞补为待下片 —— 不再因一处 512KB 空洞丢整份进度。洞由补片下载。
        if (!state.IsUsable())
        {
            if (state.CoversAll())
            {
                int filled = state.FillGapsWithPendingChunks();
                if (filled > 0)
                {
                    _logger?.LogDebug(string.Format(
                        "续传表有 {0} 处空洞，已补成待下分片继续续传（不会从零重下）", filled));
                }
            }
            else
            {
                // 首尾未盖住→整份作废
                return null;
            }
        }

        if (!state.IsUsable() && !state.CoversAll())
        {
            return null;
        }

        if (state.TotalBytes != totalBytes)
        {
            _logger?.LogWarning(string.Format(
                "续传状态的长度（{0}）与本次探测（{1}）不一致 → 这不是同一个文件，丢弃旧续传状态",
                state.TotalBytes, totalBytes));
            await ArchiveResumeAsync("续传表与目标文件对不上").ConfigureAwait(false);
            return null;
        }

        // 2026-11-04 修「同名不同文件串进度」（UC 续传 403）：原判据要两边 validator 非空，本次探测空则跳过、旧状态**无条件采信**。
        if (!ResumeGuard.ValidatorUsable(state.Validator, validatorValue,
                state.SourceKey, _sourceKeyValue))
        {
            _logger?.LogWarning(string.Format(
                "资源标识与本地指纹都对不上（标识 {0} → {1}，指纹 {2} → {3}）→ 这不是同一个文件，丢弃旧续传状态重下",
                state.Validator, validatorValue, state.SourceKey, _sourceKeyValue));
            await ArchiveResumeAsync("续传表与目标文件对不上").ConfigureAwait(false);
            return null;
        }
        if (!string.IsNullOrEmpty(state.Validator) && !string.IsNullOrEmpty(validatorValue)
            && !string.Equals(state.Validator, validatorValue, StringComparison.Ordinal))
        {
            // 到此=标识变但指纹同文件 —— 不许丢进度，只记一笔。
            _logger?.LogWarning(string.Format(
                "资源标识已变化（{0} → {1}，可能是换链换了 CDN 节点），但本地源文件指纹一致，保留续传进度",
                state.Validator, validatorValue));
        }

        // 2026-11-04 第二道保险：**源文件指纹**（本地算、必有）。ETag 可能探不到；指纹由 UI 以「总长+网盘序号+源文件 Fid」拼成。事故同前：夸克 (15,340,287) 与 UC 同名 (186,678,707) 落同目录，UniquePath 成「(1)」，.geziresume 按路径定位，长度恰同则串。2026-11-22：用 SourceKeyRule.Same 而非整串比（总长段或为「?」）。
        bool sourceKeyKnown = !string.IsNullOrEmpty(_sourceKeyValue)
            && !string.IsNullOrEmpty(state.SourceKey);
        if (sourceKeyKnown && !SourceKeyRule.Same(state.SourceKey, _sourceKeyValue))
        {
            _logger?.LogWarning(string.Format(
                "源文件指纹不一致（旧 {0} / 新 {1}）→ 这不是同一个源文件，丢弃旧续传状态重下",
                state.SourceKey, _sourceKeyValue));
            await ArchiveResumeAsync("续传表与目标文件对不上").ConfigureAwait(false);
            return null;
        }

        // 2026-12-03（T10）：位图可信≠数据还在。删文件而 .geziresume 留盘 ⇒ 分片表全「已完成」，瞬间「成功」、长度核对失败。须与数据文件对齐；对不上整份作废。
        if (!ResumeGuard.DataFileMatchesResume(state, Package.FileName, out long needed, out long actual))
        {
            _logger?.LogWarning(string.Format(
                "续传位图还在，但本地数据文件不存在或不完整（位图需要 {0} 字节，磁盘上 {1} 字节）→ 作废位图，整份重下",
                needed, actual < 0 ? -1 : actual));
            await ArchiveResumeAsync("续传表与目标文件对不上").ConfigureAwait(false);
            return null;
        }

        return state;
    }

    /// <summary>用续传状态覆盖分片表。 🚨 每片的 Position 要**减去一段安全余量**再向下对齐：进程被强杀的那一瞬间， 最后一个在飞的写可能「撕裂」（长度涨上去了但尾部是垃圾）。</summary>
    /// <summary>算「已可信的连续前缀」：从偏移 0 开始，沿续传表往后走，直到第一个还没下完的分片为止。</summary>
    private static long SafeResumeOffset(ResumeState state)
    {
        if (state == null || state.Chunks == null || state.Chunks.Length == 0)
        {
            return -1;
        }

        long expect = 0;
        foreach (ResumeChunk c in state.Chunks)
        {
            if (c == null)
            {
                return -1;
            }

            if (c.Start != expect)
            {
                // 2026-11-01（方案 C）：有洞**不能**返 -1（-1=不信任何前缀、按文件长度处理，而长度可能含洞中未下字节）。正解返**洞前连续前缀**（expect），落盘层从 expect 往后刷，洞由补片重下。
                return expect;
            }

            if (c.Position < c.Length)
            {
                return c.Start;
            }

            expect = c.End + 1;
        }

        // 全片完成→整文件可信（收尾校验兜底）
        return expect;
    }

    /// <summary>等分片落盘把临时片合并完，并持续上报合并进度。</summary>
    /// <remarks>
    /// 合并速度取决于磁盘（SSD 上 3.5 GB 大约个位数秒，机械盘要几十秒到几分钟），
    /// 这段没有网络流量，不上报阶段的话界面看起来就是「100% 卡住」。
    /// 上限 30 分钟：真卡住也不能把任务永久挂在这里，超时后照常去校验，让校验给出结论。
    /// </remarks>
    private async Task WaitFragmentMergeAsync(Storage.FragmentMergeStorage storage)
    {
        long total = Package != null ? Package.TotalFileSize : 0;
        if (total <= 0) return;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        int lastPercent = -1;
        long lastLogMs = -1;
        long lastMerged = -1;
        long lastChangeMs = 0;

        while (true)
        {
            long merged = storage.Length;
            if (merged >= total) break;

            if (_globalCancellationTokenSource != null
                && _globalCancellationTokenSource.IsCancellationRequested)
                break;

            if (clock.Elapsed.TotalMinutes > 30)
            {
                _logger?.LogWarning("合并超时 30 分钟：已合并 "
                    + (merged / 1048576.0).ToString("0.0") + " / "
                    + (total / 1048576.0).ToString("0.0") + " MB，去做长度校验。");
                break;
            }

            int percent = (int)(merged * 100 / total);
            if (percent != lastPercent)
            {
                lastPercent = percent;
                RaisePhaseProgress("正在合并分片：" + percent + "%（"
                    + FmtSize(merged) + " / " + FmtSize(total) + "）");
            }

            if (merged != lastMerged)
            {
                lastMerged = merged;
                lastChangeMs = clock.ElapsedMilliseconds;
            }
            else if (clock.ElapsedMilliseconds - lastChangeMs >= 60000)
            {
                // 一分钟无推进：打出「谁没到」，勿让用户对 100% 干等。
                _logger?.LogWarning("合并已 60 秒无进展：已合并 "
                    + FmtSize(merged) + " / " + FmtSize(total)
                    + "，未合并 " + FmtSize(storage.UnmergedBytes)
                    + "（通常是某个分片还没下完；真卡死会在 30 分钟上限处放行去校验）。");
                lastChangeMs = clock.ElapsedMilliseconds;
            }

            if (clock.ElapsedMilliseconds - lastLogMs >= 10000)
            {
                lastLogMs = clock.ElapsedMilliseconds;
                _logger?.LogInfo("合并进度 " + percent + "%（" + FmtSize(merged) + " / " + FmtSize(total) + "）");
            }

            await Task.Delay(300).ConfigureAwait(false);
        }

        if (_logger != null)
            _logger.LogInfo("合并完成，耗时 " + clock.ElapsedMilliseconds + " ms。");
        Package.Phase = "正在合并分片：100%";
    }

    /// <summary>把字节数格式化成给用户看的样子（合并进度用）。</summary>
    private static string FmtSize(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return v.ToString(u == 0 ? "0" : "0.0") + " " + units[u];
    }

    /// <summary>把续传恢复出来的分片位置夹到**落盘层敢保证的边界**以内。</summary>
    /// <remarks>
    /// 2026-11-22：分片落盘（<see cref="Storage.FragmentMergeStorage"/>）在崩溃/重试后会作废
    /// 「写了一半的临时片」，只保留完整片；而 <c>.geziresume</c> 记的位置可能更靠后。
    /// 不回退的话，worker 会从磁盘上并不存在的偏移继续写 —— 那一片永远凑不齐，
    /// 合并永远不启动，表现就是「进度 100%、文件不长、最后长度核对失败」。
    /// </remarks>
    private void ClampResumeToStoragePrefix(DownloadPackage package)
    {
        var frag = package != null ? package.Storage as Storage.FragmentMergeStorage : null;
        if (frag == null) return;

        long trusted = frag.TrustedPrefix;
        Chunk[] chunks = package.Chunks;
        if (chunks == null) return;

        long pulled = 0;
        foreach (Chunk c in chunks)
        {
            if (c == null) continue;
            long allowed = trusted - c.Start;
            if (allowed < 0) allowed = 0;
            if (c.Position > allowed)
            {
                pulled += c.Position - allowed;
                c.Position = allowed;
            }
        }

        if (pulled > 0)
            _logger?.LogInfo("续传位置回退：" + (pulled / 1048576.0).ToString("0.0")
                + " MB 落在「未合并且不可信」的区域，这部分重新下载（可信边界 "
                + (trusted / 1048576.0).ToString("0.0") + " MB）。");
    }

    private void ApplyResume(DownloadPackage package, ResumeState state)
    {
        const long Align = 4L * 1024;

        // 2026-12-03（P3-11）：安全余量不能只退 64KB。.geziresume 记「已入队」字节，崩溃时队列最多还剩一整批（默认 16MB，机械盘 64MB）；只退 64KB 跳过空洞，快速校验看不出。按「有进度的片数」摊（见 ResumeGuard）。
        long batchBytes = Options.BatchMaxBytes > 0 ? Options.BatchMaxBytes : 0;
        int partialChunks = 0;
        foreach (ResumeChunk rc0 in state.Chunks)
        {
            if (rc0 == null) continue;
            long len0 = rc0.End - rc0.Start + 1;
            if (rc0.Position > 0 && rc0.Position < len0) partialChunks++;
        }
        long SafetyMargin = ResumeGuard.ResumeSafetyMargin(batchBytes, partialChunks);

        var chunks = new Chunk[state.Chunks.Length];
        bool firstIncomplete = true;
        for (int i = 0; i < state.Chunks.Length; i++)
        {
            ResumeChunk rc = state.Chunks[i];
            long length = rc.End - rc.Start + 1;

            long position = rc.Position;
            if (position < 0)
            {
                position = 0;
            }

            if (position >= length)
            {
                position = length;
            }
            else if (firstIncomplete)
            {
                // 首个未完成片必整片重下（Position 归 0）：落盘层可信前缀是本片 Start（SafeResumeOffset），要等恰落 Start 的块才开刷；留非零 Position 则 Start..+Position 永无人写，_flushed 推不动 ⇒ 报完成而文件不长。
                position = 0;
                firstIncomplete = false;
            }
            else if (position > 0)
            {
                position -= SafetyMargin;
                if (position < 0)
                {
                    position = 0;
                }

                position -= position % Align;
            }

            Chunk chunk = StaticChunkPlanner.NewChunk(i.ToString("D4"), rc.Start, rc.End, Options);
            chunk.Position = position;
            chunks[i] = chunk;
        }

        package.Chunks = chunks;
        package.Validate();
    }

    private void StartResumeSaver()
    {
        if (string.IsNullOrEmpty(_resumeKey))
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _resumeSaveCts = cts;
        CancellationToken token = cts.Token;

        int saveFailures = 0;
        _resumeSaveTask = Task.Run(
            async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        await Task.Delay(Options.ResumeSaveIntervalMs, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch
                    {
                        return;
                    }

                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    // 2026-12-03（T06）：快照保存异常不能让后台循环退出。原裸调，一次 IOException 即续传点永不更新，用户见「续传了但进度退回」。
                    try
                    {
                        await SaveResumeSnapshotAsync(token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (Exception ex)
                    {
                        saveFailures++;
                        _logger?.LogWarning("续传快照保存失败（第 " + saveFailures + " 次）：" + ex.Message);
                        if (saveFailures >= 3)
                        {
                            _logger?.LogWarning("续传快照连续失败 3 次，停止保存（下载继续，续传点可能滞后）。");
                            return;
                        }
                    }

                    // 借心跳看「是否一字节不进」；放快照后：此时 Package 必已建存储，读字节数才有意义。
                    CheckStall();
                }
            });
    }

    private async Task StopResumeSaverAsync()
    {
        CancellationTokenSource cts = _resumeSaveCts;
        _resumeSaveCts = null;
        Task task = _resumeSaveTask;
        _resumeSaveTask = null;

        if (cts != null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // 已释放
            }
        }

        if (task != null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch
            {
                // 保存器退出异常不影响结果
            }
        }

        if (cts != null)
        {
            try
            {
                cts.Dispose();
            }
            catch
            {
                // 忽略
            }
        }
    }

    /// <summary>把当前分片进度落盘。分片表必须连续覆盖整个文件才保存 —— 动态抢占会把原片切小、 新片插进中间，所以要先按 Start 排序再校验；不连续就宁可不存，也不能存一份坏表。</summary>
    private async Task SaveResumeSnapshotAsync(CancellationToken cancel, bool finalSave = false)
    {
        // 🚨 2026-11-07：「删除并移除」后，周期保存/收尾补写皆不得落盘，免与删除线程抢 .geziresume。
        try
        {
            var probe = Options.IsDeleteRemoveRequested;
            if (probe != null && probe()) return;
        }
        catch { /* 回调异常不影响正常下载路径 */ }

        if (string.IsNullOrEmpty(_resumeKey))
        {
            return;
        }

        // 2026-12-04（T10 第二关）：暂停期不周期保存。暂停刹住写盘闸门，FlushAsync 直接返回；而 worker「读到一半」的包仍可能入队并推 Position，记录就多于磁盘 ——「记录说下了、文件没写」。上份快照仍有效，跳过；收尾保存不受影响（CancelAsync 已先 Resume）。
        if (!ResumeSnapshotPolicy.ShouldSave(IsPaused, finalSave))
        {
            _logger?.LogDebug("续传快照：暂停期间跳过周期保存（写盘闸门关闭，记录的位置会比磁盘多）");
            return;
        }

        Chunk[] chunks = Package?.Chunks;
        if (chunks == null || chunks.Length == 0 || Package.TotalFileSize <= 0)
        {
            return;
        }

        // 须把抢断新片算进：原片 End 已改小，后半段只在 _splitChunks，漏则留洞、IsUsable() 判废、整份续传丢。2026-11-01（方案 E）：保存期暂停切分（保存要遍历+FlushAsync+裁剪）；须 try/finally 复位。
        _chunkSplitPaused = true;
        try
        {

        // 2026-11-01（方案 A）：读分片表须与切分互斥，否则读到「原片已改短、新片未登记」的空洞，IsUsable() 判废（实测缺 512KiB）。
        Chunk[] sorted;
        long[] capturedPositions;
        long progressSignature;
        lock (_chunkTableLock)
        {
            var all = new List<Chunk>(chunks.Length + _splitChunks.Count);
            all.AddRange(chunks.Where(c => c != null));
            foreach (var extra in _splitChunks.Values)
            {
                if (extra != null)
                {
                    all.Add(extra);
                }
            }

            sorted = all.OrderBy(c => c.Start).ToArray();

            // 2026-12-04（T10）：位置须在**刷盘前**拍。共写 WriteAsync 只入队即返，Chunk.Position 记「已入队」；先刷后读则推进部分进快照，下次跳过未写区间⇒「长度对、内容坏」。先拍后刷，FlushAsync 必排空。
            capturedPositions = new long[sorted.Length];
            for (int i = 0; i < sorted.Length; i++)
            {
                capturedPositions[i] = Interlocked.Read(ref sorted[i].PositionRaw);
            }

            progressSignature = ProgressSignatureOf(all);
        }
        if (sorted.Length == 0)
        {
            return;
        }

        var state = new ResumeState
        {
            TotalBytes = Package.TotalFileSize,
            Validator = _validatorValue,
            // 2026-11-04：源指纹（本地算，不依赖响应头）。见 ResumeState.SourceKey：识别同路径换源。
            SourceKey = _sourceKeyValue,
            SavedAtUtc = DateTime.UtcNow,
            Chunks = new ResumeChunk[sorted.Length],
        };

        // 顺序写时 Chunk.Position 只是「已收」，盘上仅开头连续一段；按它记续传点 ⇒ 从「仍空」处接 ⇒ 长度对、内容坏。故用落盘层连续刷盘偏移裁剪：先刷掉窗口内能连续写出的部分（FlushAsync 遇洞即返）；capturedPositions 已先拍。
        IChunkStorage storage = Package?.Storage;
        bool flushOk = true;
        if (storage != null)
        {
            try
            {
                // 收尾用 force：先开暂停闸门再排空，让末份快照贴近真实。返回值须当真（2026-12-04）：非 force 刷盘超时只告警、队列未空，Position 混未落盘字节 ⇒ 下次跳过未写区间 ⇒「长度对、内容坏」。
                bool drained = await storage.FlushAsync(finalSave).ConfigureAwait(false);
                if (!drained)
                {
                    _logger?.LogWarning("续传快照：本轮刷盘未确认排空（写队列/窗口还有未落盘的字节），"
                        + "跳过保存，保留上一份快照");
                    return;
                }
            }
            catch
            {
                // 顺序写另有 storage.Length 连续前缀可裁；共写没有 —— 见下。
                flushOk = false;
            }
        }

        // 2026-12-04（优化）：片进度一字节未动 ⇒ 本轮无可记（收尾剩几片、CDN 卡住、已暂停）。原每 3 秒遍历+排序+写盘+fsync，4096 片要几十毫秒、全在下载线程；finalSave 永远真存。
        if (!finalSave && progressSignature != 0 && progressSignature == _lastResumeSignature)
        {
            _logger?.LogDebug("续传快照：分片进度没有变化，跳过本轮保存");
            return;
        }

        long rangeLow = Options.RangeLow;
        long flushed = -1;
        if (storage != null && string.Equals(storage.Name, "sequential", StringComparison.Ordinal))
        {
            flushed = storage.Length;
        }

        // 共写刷盘失败：capturedPositions 是否真落盘无法证明（写线程或已退出、队列仍有包）。宁可不存留上份，也不记未写字节——那直接产坏文件。
        if (!flushOk && flushed < 0)
        {
            _logger?.LogWarning("续传快照：刷盘失败，本轮不保存（避免记录尚未落盘的字节）");
            return;
        }

        // 2026-12-04：顺带累计「本快照记了多少字节」写进 diag 行，报「续传没接上」时一眼见上次存到哪。
        long doneBytes = 0;
        for (int i = 0; i < sorted.Length; i++)
        {
            Chunk c = sorted[i];
            long length = c.End - c.Start + 1;
            // 用刷盘前位置：仅含已入队字节，随后 FlushAsync 落盘。
            long position = ResumeSnapshotPolicy.ClampToFlushed(
                capturedPositions[i], c.Start, rangeLow, flushed);

            if (position > length)
            {
                position = length;
            }

            state.Chunks[i] = new ResumeChunk { Start = c.Start, End = c.End, Position = position };
            doneBytes += position;
        }

        // 2026-11-01（方案 B）：先吃小空洞再判可用。原一处洞即整份作废（实测洞恰 512KiB，178MB 续传从零重下），补洞只重下几百 KB。仅 gap >16MB 才整份作废。
        if (!state.IsUsable())
        {
            int filled = state.NormalizeGaps();
            if (filled > 0)
            {
                _logger?.LogDebug(
                    string.Format("续传状态有 {0} 处小空洞，已并入相邻分片（续传时重下这几段，不影响其余进度）",
                        filled));
            }
        }

        if (!state.IsUsable())
        {
            // 2026-11-01（方案 C）：补洞后仍不连续，只要**完整覆盖**照样存 —— 加载侧补成待下片（见 LoadResumeAsync）；只「首尾未盖住」才丢。
            if (state.CoversAll())
            {
                _logger?.LogDebug("续传表带空洞但完整覆盖，已保存（加载时会补成待下分片）");
            }
            else
            {
                // 首尾没盖住⇒存也无用，只让下次白读。此日志关键：无它，「取消后无续传」似保存未被调用。
                long expect = 0;
                string firstGap = "";
                foreach (var rc in state.Chunks)
                {
                    if (rc.Start != expect)
                    {
                        firstGap = string.Format("首处不连续：期望 Start={0}，实际 {1}（End={2}）", expect, rc.Start, rc.End);
                        break;
                    }

                    expect = rc.End + 1;
                }

                if (firstGap.Length == 0)
                {
                    firstGap = string.Format("末片 End 与总长不符：覆盖到 {0}，总长 {1}", expect, state.TotalBytes);
                }

                _logger?.LogWarning("续传状态不可用，已丢弃：" + firstGap);
                return;
            }
        }

        // 现场摘要：只进文件、只给人看（不参与判定），答「上次快照停在哪」。
        state.Diagnostics = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "chunks={0};done={1}MB;total={2}MB;flushed={3};flushOk={4};mode={5}",
            state.Chunks.Length,
            doneBytes >> 20,
            state.TotalBytes >> 20,
            flushed,
            flushOk ? "1" : "0",
            storage != null ? storage.Name : "none");

        try
        {
            await Options.ResumeStore.SaveAsync(_resumeKey, state, cancel).ConfigureAwait(false);
            _lastResumeSignature = progressSignature;
        }
        catch (OperationCanceledException)
        {
            // 收尾传 CancellationToken.None，正常不到此
        }
        catch (Exception ex)
        {
            // 存不下不影响下载，但须留痕，否则「续传丢失」无法归因。
            _logger?.LogWarning("续传快照保存失败（本次进度没能落盘）：" + ex.GetType().Name + " " + ex.Message);
        }
        }
        finally
        {
            // 无论成败/异常必恢复切分，否则引擎永不切。
            _chunkSplitPaused = false;
        }
    }

    /// <summary>判据不匹配时的「归档」：把续传文件改名保留，绝不删除（用户硬性条件）。</summary>
    private async Task ArchiveResumeAsync(string reason)
    {
        _lastResumeSignature = 0;
        if (string.IsNullOrEmpty(_resumeKey)) return;
        try
        {
            await Options.ResumeStore.ArchiveAsync(_resumeKey, reason, CancellationToken.None).ConfigureAwait(false);
            _logger?.LogWarning("续传表已归档保留（不删除）：" + reason);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("续传表归档失败（文件仍在原处）：" + ex.GetType().Name + " " + ex.Message);
        }
    }

    private async Task ClearResumeAsync()
    {
        // 续传清空后签名归零（=未存过），下次保存才真落盘。
        _lastResumeSignature = 0;

        if (string.IsNullOrEmpty(_resumeKey))
        {
            return;
        }

        try
        {
            await Options.ResumeStore.ClearAsync(_resumeKey, CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // 清不掉仅残留文件，不影响结果
        }
    }

    private void SchedulePhase(string phase)
    {
        CancelScheduledPhase();
        var cts = new CancellationTokenSource();
        _phaseDelayCts = cts;
        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(PhaseShowDelayMs, cts.Token).ConfigureAwait(false);

                // 竞态（2026-10-25 真 bug）：CancelScheduledPhase() 置空 _phaseDelayCts，但线程池调度有延迟 —— 主流程已至 Package.Phase=null，延迟任务才醒；RaisePhaseProgress 把已清 Phase 写回，再无代码清它。用引用相等：只有自己仍是当前计时器才上报。
                if (!ReferenceEquals(_phaseDelayCts, cts))
                {
                    return;
                }
                RaisePhaseProgress(phase);
            }
            catch (OperationCanceledException)
            {
                // 阶段 400ms 内结束 —— 正常，不显示
            }
            catch
            {
                // 上报失败不影响主流程
            }
        });
    }

    private void CancelScheduledPhase()
    {
        var cts = _phaseDelayCts;
        _phaseDelayCts = null;
        if (cts != null)
        {
            try { cts.Cancel(); } catch { /* 阶段延迟 CTS 是内部定时器：已取消 / 已释放时 Cancel 会抛，不影响阶段上报与下载主流程。 */ }
            try { cts.Dispose(); } catch { /* 同上：Dispose 只是回收定时器资源，失败没有第二种处理方式。 */ }
        }
    }

    private void ValidateBeforeChunking(ResumeState resume)
    {
        CheckSingleChunkDownload();
        CheckSupportDownloadInRange();
        SetRangedSizes();
        CheckSizes(resume);
    }

    private void SetRangedSizes()
    {
        if (Options.RangeDownload)
        {
            if (!Package.IsSupportDownloadInRange)
            {
                throw new NotSupportedException("The server of your desired address does not support download in a specific range");
            }

            if (Options.RangeHigh < Options.RangeLow)
            {
                // 高低写反→交换。原 RangeLow = RangeHigh - 1：要 [100,50]（51 字节）变成 [49,50]（2 字节），静默下 2 字节还报成功。
                long swap = Options.RangeLow;
                Options.RangeLow = Options.RangeHigh;
                Options.RangeHigh = swap;
            }

            if (Options.RangeLow < 0)
            {
                Options.RangeLow = 0;
            }

            if (Options.RangeHigh < 0)
            {
                Options.RangeHigh = Options.RangeLow;
            }

            if (Package.TotalFileSize > 0)
            {
                Options.RangeHigh = Math.Min(Package.TotalFileSize, Options.RangeHigh);
            }

            Package.TotalFileSize = Options.RangeHigh - Options.RangeLow + 1;
        }
        else
        {
            Options.RangeHigh = Options.RangeLow = 0; // reset range options
        }
    }

    private void CheckSizes(ResumeState resume)
    {
        if (Options.CheckDiskSizeBeforeDownload && !Package.InMemoryStream)
        {
            // 2026-12-03（T02）：盘空间按「还需多少」查，非整份大小。共写预分配满尺寸、续传已占已下部分，要求「可用≥全量」等於要双倍空间 —— 25GB 文件在剩 25.5GB 的盘上报 not enough space（4 个诊断包实锤）。
            long already = resume != null && resume.ReceivedBytes > 0 ? resume.ReceivedBytes : 0;
            long remain = Package.TotalFileSize - already;
            if (remain < 0) remain = 0;
            FileHelper.ThrowIfNotEnoughSpace(remain, Package.FileName);
        }
    }

    private void CheckSingleChunkDownload()
    {
        // 只把「未知/负数」归一为 0。原 <= 1 把 1 字节文件当 0 字节 —— 不下、落空文件还报成功。
        if (Package.TotalFileSize < 0)
            Package.TotalFileSize = 0;

        if (Package.TotalFileSize <= Options.MinimumSizeOfChunking)
            SetSingleChunkDownload();
    }

    private void CheckSupportDownloadInRange()
    {
        if (Package.IsSupportDownloadInRange == false)
            SetSingleChunkDownload();
    }

    private void SetSingleChunkDownload()
    {
        Options.ChunkCount = 1;
        Options.ParallelCount = 1;
        _parallelSemaphore = new SemaphoreSlim(1, 1);
    }
}
