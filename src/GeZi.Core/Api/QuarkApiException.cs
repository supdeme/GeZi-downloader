// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.Core.Api
{
    /// <summary>夸克接口的业务错误，携带原始 status/code 以便上层分级处理。</summary>
    public class QuarkApiException : Exception
    {
        public object Code { get; }
        public object Status { get; }
        /// <summary>原始 HTTP 状态码（如 401/412/429），与 JSON 中的 status 区分。</summary>
        public int? HttpStatus { get; set; }

        public QuarkApiException(string message, object code = null, object status = null, int? httpStatus = null)
            : base(message)
        {
            Code = code;
            Status = status;
            HttpStatus = httpStatus;
        }
    }

    /// <summary>分享需要提取码（夸克 code=41008）。</summary>
    public class PasscodeRequiredException : QuarkApiException
    {
        /// <summary>服务端在 data 里顺带返回的分享标题（可能为空）。</summary>
        public string ShareTitle { get; }

        public PasscodeRequiredException(string message, string shareTitle = null,
            object code = null, object status = null)
            : base(message, code, status)
        {
            ShareTitle = shareTitle;
        }
    }
}
