// GeZi —— 多网盘下载器 (WPF/net48)

using GeZi.Core.Api;
using GeZi.Providers.Quark;

namespace GeZi
{
    /// <summary>当前这个分享会话的状态（2026-12-05 从宿主收口出来）：解析出来的是谁、 拿什么凭证、进哪个子目录、转存到哪个中转目录。</summary>
    internal sealed class ShareSession
    {

        /// <summary>**解析/浏览分享**专用的夸克系客户端，与「当前登录账号」的客户端分开。</summary>
        public QuarkClient Client { get; set; }

        public string PwdId { get; set; }

        public string Stoken { get; set; }


        /// <summary>当前解析的**原始分享链接**（完整 URL，含提取码若有）。</summary>
        public string ShareUrl { get; set; }


        /// <summary>当前解析的分享属于哪个网盘。</summary>
        public PanKind Kind { get; set; } = PanKind.Quark;


        /// <summary>非夸克网盘的客户端。夸克走账号客户端，这里为 null。</summary>
        public IPanProvider Provider { get; set; }


        /// <summary>非夸克网盘的分享引用（夸克用 + ）。</summary>
        public PanShareRef ShareRef { get; set; }


        /// <summary>当前分享的进入目录 fid（普通分享 "0"，带 fid 的链接指向子目录）。</summary>
        public string StartFid { get; set; } = "0";


        /// <summary>当前分享的提取码。下载器回调跑在线程池线程， 不能读 PassBox.Text，重解析分享（换 stoken）只能从字段拿。</summary>
        public string Passcode { get; set; } = "";


        /// <summary>中转文件夹 fid 缓存（一次运行内路径不变）。</summary>
        public string TransitFolderFid { get; set; }


        /// <summary>缓存归属的账号凭据；换账号后必须作废，否则会把文件转存到上一个账号的目录。</summary>
        public string TransitFolderOwner { get; set; }
    }
}
