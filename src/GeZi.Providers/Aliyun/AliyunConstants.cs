// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Providers.Aliyun
{
    /// <summary>阿里云盘（aliyundrive.com / alipan.com）端点与指纹。</summary>
    public static class AliyunConstants
    {
        /// <summary>OAuth 换 token 的主机（与业务 API 不同域）。</summary>
        public const string AuthBase = "https://auth.aliyundrive.com";

        /// <summary>新版网页用的 OAuth 端点主机。</summary>
        public const string OpenAuthBase = "https://open.aliyundrive.com";

        /// <summary>新版网页换 token 时带的固定 client_id（网页版 adrive）。</summary>
        public const string WebClientId = "abe7fc1e4df241678bf7d422e0d930da";

        /// <summary>业务 API 主机。</summary>
        public const string ApiBase = "https://api.aliyundrive.com";

        public const string Referer = "https://www.aliyundrive.com/";
        public const string Origin = "https://www.aliyundrive.com";

        /// <summary>下载直链（OSS）必须使用的 Referer。</summary>
        public const string DownloadReferer = "https://www.alipan.com/";

        /// <summary>网页版 UA。阿里对 UA 一致性要求没有夸克那么苛刻，但保持同族仍更稳。</summary>
        public const string ApiUa =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

        public const string DlUa = ApiUa;

        /// <summary>列目录的默认页大小（阿里上限 100）。</summary>
        public const int PageSize = 100;

        /// <summary>分享 token 请求头名。</summary>
        public const string ShareTokenHeader = "x-share-token";

        /// <summary>取直链时的有效期（秒）。</summary>
        public const int DownloadUrlExpireSec = 14400;

        // ---------------- 设备会话（secp256k1 签名） ----------------

        /// <summary>创建设备会话的路径（挂在业务 API 主机下）。</summary>
        public const string DeviceSessionPath = "/users/v1/users/device/create_session";

        /// <summary>列自有网盘的接口路径（注意是 adrive/v3，不是 v2）。</summary>
        public const string OwnFileListPath = "/adrive/v3/file/list";

        /// <summary>查容量用量的接口路径（返回 personal_space_info）。</summary>
        public const string SpaceInfoPath = "/v2/databox/get_personal_info";

        /// <summary>把分享文件转存到自己网盘。</summary>
        public const string FileCopyPath = "/file/copy";

        /// <summary>在自己网盘建目录（转存用的临时目录），type=folder。</summary>
        public const string FileCreatePath = "/adrive/v2/file/createWithFolders";

        /// <summary>转存用的**中转文件夹名**（网盘根目录下）。</summary>
        public const string TransitFolderName = "GeZi";

        /// <summary>阿里批量操作网关。</summary>
        public const string BatchPath = "/adrive/v4/batch";

        /// <summary>异步任务查询（批量操作可能返回 async_task_id，要轮询到 succeed）。</summary>
        public const string AsyncTaskGetPath = "/v2/async_task/get";

        /// <summary>取自己网盘内文件的直链。</summary>
        public const string OwnDownloadUrlPath = "/v2/file/get_download_url";

        /// <summary>把文件丢进回收站（清理转存临时文件用；不是物理删除，用户还能找回）。</summary>
        public const string RecyclebinTrashPath = "/v2/recyclebin/trash";

        /// <summary>用户域接口基址（/v2/user/driveMigrate 挂在这里，不是业务 API 主机）。</summary>
        public const string UserBase = "https://user.aliyundrive.com";

        /// <summary>补取「资源盘 / 备份盘」id 的接口路径。</summary>
        public const string DriveMigratePath = "/v2/user/driveMigrate";

        /// <summary>业务请求的 X-Canary 头（阿里按它判定「网页版客户端」）。</summary>
        public const string Canary = "client=web,app=adrive,version=v6.8.12";

        /// <summary>设备会话里登记的设备名（服务端「已登录设备」列表会显示它）。</summary>
        public const string DeviceName = "GeZi";

        /// <summary>设备会话里登记的设备型号。</summary>
        public const string DeviceModel = "Windows网页版";

        /// <summary>设备会话有效期（分钟）。</summary>
        public const int DeviceSessionMinutes = 25;

        /// <summary>列自有网盘的单页条数（adrive/v3 上限 200）。</summary>
        public const int OwnPageSize = 200;
    }
}