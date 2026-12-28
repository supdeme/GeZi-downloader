// GeZi —— 多网盘下载器 (WPF/net48)

using System;
using GeZi.Core.Api;

namespace GeZi.Core.Support
{
    /// <summary>把「探测分享还活不活着」时抛出的异常，翻译成三态结论。</summary>
    public static class ShareProbeClassifier
    {
        /// <summary>这句是不是「临时性的、过会儿再来可能就好了」。</summary>
        public static bool IsTransientException(QuarkApiException ex)
        {
            if (ex == null) return false;

            int status = ex.HttpStatus ?? 0;
            // 限流 / 服务端故障 / 请求超时：明确的重试类
            if (status == 408 || status == 429 || (status >= 500 && status < 600))
                return true;
            // 401/403：账号或凭据层面（登录态被作废、风控），**不能**代表分享本身被删。
            // 注意：提取码错的 403 会带「密码/提取码」字样，由措辞判据先命中。
            if (status == 401 || status == 403)
                return !LooksInvalidByWording(ex.Message);

            string msg = ex.Message ?? "";
            if (msg.Length == 0) return true;   // 没有任何信息 → 不敢断言失效
            if (LooksLikeAccountIssue(msg)) return true;
            if (msg.IndexOf("超时", StringComparison.Ordinal) >= 0) return true;
            if (msg.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (msg.IndexOf("网络", StringComparison.Ordinal) >= 0) return true;
            if (msg.IndexOf("限流", StringComparison.Ordinal) >= 0) return true;
            if (msg.IndexOf("请求过于频繁", StringComparison.Ordinal) >= 0) return true;
            if (msg.IndexOf("稍后", StringComparison.Ordinal) >= 0) return true;

            return false;
        }

        /// <summary>这句说的是不是**账号/登录态**，而不是分享本身。</summary>
        public static bool LooksLikeAccountIssue(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;

            string[] markers =
            {
                "登录", "账号", "账户", "未登录", "重新登录",
                "凭证", "授权", "session", "unauthorized",
            };

            foreach (string m in markers)
            {
                if (message.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            // token 单独判：中文文案里常写成「token 过期」，与「access_token」都算。
            return message.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>消息里有没有「确定失效」的措辞（分享被取消、不存在）。</summary>
        public static bool LooksInvalidByWording(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;
            if (LooksLikeAccountIssue(message)) return false;
            // 提取码错/缺只说明这次没给对密码，不代表分享被删；交 FromApiException 判 Unknown。
            if (LooksPasscodeError(message)) return false;

            string[] markers =
            {
                "已失效", "失效", "已取消", "取消分享", "不存在", "已删除",
                "invalid", "not found", "not exist", "deleted",
            };

            foreach (string m in markers)
            {
                if (message.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        /// <summary>是不是「提取码给错了」——提到提取码 且 明确说错误。</summary>
        public static bool LooksPasscodeError(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;

            string[] mentions = { "提取码", "访问码", "访问密码", "口令", "passcode", "pass_code", "accesscode", "access_code", "密码", "password" };
            bool mentioned = false;
            foreach (string m in mentions)
            {
                if (message.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) { mentioned = true; break; }
            }
            if (!mentioned) return false;

            // 「还没给」的几种说法 —— 这些都不是错误，只是需要用户填
            string[] missing =
            {
                "需要", "请输入", "未填", "为空", "缺少",
                "required", "missing", "empty", "need", "please input", "please enter",
            };
            foreach (string m in missing)
            {
                if (message.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }

            string[] negative =
            {
                "错误", "不对", "无效", "不正确", "有误",
                "incorrect", "invalid", "wrong", "mismatch", "error",
            };
            foreach (string m in negative)
            {
                if (message.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>把异常翻成探测结论。 只用于原因文案（「夸克云盘」等）。</summary>
        public static ShareProbeResult FromApiException(QuarkApiException ex, string panName)
        {
            string who = string.IsNullOrEmpty(panName) ? "服务端" : panName;

            if (LooksPasscodeError(ex?.Message))
            {
                return new ShareProbeResult
                {
                    Status = ShareProbeStatus.Unknown,
                    Reason = who + "需要提取码或提取码不正确，暂时判断不了",
                };
            }

            if (IsTransientException(ex))
            {
                if (LooksLikeAccountIssue(ex?.Message))
                {
                    return new ShareProbeResult
                    {
                        Status = ShareProbeStatus.Unknown,
                        Reason = who + "暂时判断不了（登录态或账号权限问题），请重新登录后再试",
                    };
                }

                int status = ex?.HttpStatus ?? 0;
                string why = status == 429 || status == 408 ? "被限流或超时"
                    : (status >= 500 ? "服务端临时故障" : "网络没通");
                return new ShareProbeResult
                {
                    Status = ShareProbeStatus.Unknown,
                    Reason = who + "暂时判断不了（" + why + "），过会儿再试",
                };
            }

            if (LooksInvalidByWording(ex?.Message))
            {
                return new ShareProbeResult
                {
                    Status = ShareProbeStatus.Invalid,
                    Reason = "链接已失效",
                };
            }

            // 分不清就先不否定：错标「已失效」比「暂时判断不了」代价大得多。
            return new ShareProbeResult
            {
                Status = ShareProbeStatus.Unknown,
                Reason = who + "给了个说不清的错误，暂时判断不了",
            };
        }
    }
}
