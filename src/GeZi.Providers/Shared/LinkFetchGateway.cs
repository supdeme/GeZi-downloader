// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;
using GeZi.Providers.Quark;

namespace GeZi.Providers.Shared
{
    /// <summary>取链网关：**唯一一处**「按路由决定调哪个客户端/哪个方法」。</summary>
    public static class LinkFetchGateway
    {
        /// <summary>按路由取一批（只做分派，不做重试/缓存 —— 那两件事在 ）。</summary>
        public static Task<List<DownloadLink>> FetchAsync(
            LinkFetchRoute route, LinkFetchContext ctx, CancellationToken ct = default(CancellationToken))
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));

            switch (route)
            {
                case LinkFetchRoute.Transit:
                    return FetchTransitAsync(ctx.TransitClient, ctx.Batch, ct);
                case LinkFetchRoute.PanProviderShare:
                    return FetchProviderShareAsync(ctx.ShareProvider, ctx.ShareRef, ctx.Batch, ct);
                case LinkFetchRoute.QuarkShare:
                    return FetchQuarkShareAsync(ctx.ShareClient, ctx.PwdId, ctx.Stoken, ctx.Batch, ct);
                default:
                    return FetchQuarkOwnAsync(ctx.OwnQuarkClient, ctx.Batch, ct);
            }
        }

        /// <summary>转存到中转文件夹之后取链（归属分享那一家的账号）。</summary>
        public static async Task<List<DownloadLink>> FetchTransitAsync(
            QuarkClient transit, IList<LinkTarget> batch, CancellationToken ct = default(CancellationToken))
        {
            if (transit == null)
                throw new InvalidOperationException("转存目标网盘客户端未就绪，无法取直链。");
            return await transit.GetDownloadAsync(FidsOf(batch), false, ct).ConfigureAwait(false);
        }

        /// <summary>分享内直链（夸克/UC，带 share_fid_token）。</summary>
        public static async Task<List<DownloadLink>> FetchQuarkShareAsync(
            QuarkClient shareClient, string pwdId, string stoken, IList<LinkTarget> batch,
            CancellationToken ct = default(CancellationToken))
        {
            if (shareClient == null)
                throw new InvalidOperationException("分享客户端未就绪，无法取直链。");
            return await shareClient
                .GetShareDownloadAsync(FidsOf(batch), TokensOf(batch), pwdId, stoken)
                .ConfigureAwait(false);
        }

        /// <summary>阿里/迅雷分享：免转存取直链。</summary>
        public static async Task<List<DownloadLink>> FetchProviderShareAsync(
            IPanProvider provider, PanShareRef shareRef, IList<LinkTarget> batch,
            CancellationToken ct = default(CancellationToken))
        {
            if (provider == null || shareRef == null)
                throw new InvalidOperationException("多网盘客户端未就绪。");

            var files = PanEntryMapper.ToPanEntries(ToQuarkEntries(batch));
            var links = await provider.GetShareDownloadLinksAsync(shareRef, files, ct).ConfigureAwait(false);

            var result = new List<DownloadLink>();
            if (links != null)
                result.AddRange(links);
            return result;
        }

        /// <summary>自有网盘（夸克/UC）取直链。</summary>
        public static async Task<List<DownloadLink>> FetchQuarkOwnAsync(
            QuarkClient client, IList<LinkTarget> batch, CancellationToken ct = default(CancellationToken))
        {
            if (client == null)
                throw new InvalidOperationException("取链客户端未就绪，无法取直链。");
            return await client.GetDownloadAsync(FidsOf(batch), false, ct).ConfigureAwait(false);
        }

        /// <summary>自有网盘（阿里/迅雷）取直链。</summary>
        public static async Task<List<DownloadLink>> FetchProviderOwnAsync(
            IPanProvider provider, IList<LinkTarget> batch, CancellationToken ct = default(CancellationToken))
        {
            if (provider == null)
                throw new InvalidOperationException("多网盘客户端未就绪。");

            var files = PanEntryMapper.ToPanEntries(ToQuarkEntries(batch));
            var links = await provider.GetOwnDownloadLinksAsync(files, ct).ConfigureAwait(false);

            var result = new List<DownloadLink>();
            if (links != null)
                result.AddRange(links);
            return result;
        }

        /// <summary>批量目标 → fid 列表（保持输入顺序；接口要的是 IList&lt;string&gt;）。</summary>
        public static List<string> FidsOf(IList<LinkTarget> batch)
        {
            if (batch == null) return new List<string>();
            var fids = new List<string>(batch.Count);
            foreach (var t in batch)
                fids.Add(t.Fid);
            return fids;
        }

        /// <summary>批量目标 → share_fid_token 列表（null 折成空串，顺序与 fid 一一对应）。</summary>
        public static List<string> TokensOf(IList<LinkTarget> batch)
        {
            if (batch == null) return new List<string>();
            var tokens = new List<string>(batch.Count);
            foreach (var t in batch)
                tokens.Add(t.Token ?? "");
            return tokens;
        }

        private static List<QuarkFileEntry> ToQuarkEntries(IList<LinkTarget> batch)
        {
            var entries = new List<QuarkFileEntry>(batch == null ? 0 : batch.Count);
            if (batch == null) return entries;
            foreach (var t in batch)
                entries.Add(new QuarkFileEntry { Fid = t.Fid, Name = t.Name, Size = t.Size, Token = t.Token ?? "" });
            return entries;
        }
    }

    /// <summary>一次取链要用的上下文：**只有数据，没有行为**。</summary>
    public sealed class LinkFetchContext
    {
        public IList<LinkTarget> Batch { get; set; }

        public QuarkClient TransitClient { get; set; }
        public QuarkClient ShareClient { get; set; }
        public QuarkClient OwnQuarkClient { get; set; }

        public IPanProvider ShareProvider { get; set; }
        public PanShareRef ShareRef { get; set; }
        public IPanProvider OwnProvider { get; set; }

        public string PwdId { get; set; }
        public string Stoken { get; set; }
    }
}
