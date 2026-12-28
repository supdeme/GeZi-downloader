// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Core.Models
{
    /// <summary>一条「未完成任务」记录能否续传的**纯判据**。</summary>
    public static class ResumePolicy
    {
        /// <summary>判断能否续传。</summary>
        /// <param name="dest">本地目标路径。为空 = 不知道往哪写，不可续传。</param>
        /// <param name="fid">网盘文件 id。为空 = 不知道取哪个文件，不可续传。</param>
        /// <param name="fromShare">是否来自分享（分享必须持有 stoken/token 才能重取直链）。</param>
        /// <param name="token">分享的 share_fid_token。</param>
        /// <param name="pwdId">分享的 pwd_id。</param>
        /// <param name="stoken">分享的 stoken。</param>
        /// <remarks>
        /// <para>
        /// ⚠️ **文件大小 <c>size</c> 刻意不参与判断**（2026-11-02 明确）：
        /// 2026-11-01 曾加过「size &lt;= 0 就不可续传」，两个理由后来都被证伪：
        /// </para>
        /// <list type="number">
        /// <item><c>ThreadAllocator</c> 对未知大小会**退回平分**（n==1 时直接给满），
        /// 不会把任务饿死 —— 这是它注释里写明的行为；</item>
        /// <item>续传时的总长度来自引擎自己 <c>GetFileSize()</c> 探测，
        /// 与这条记录里存的 size **毫无关系**。</item>
        /// </list>
        /// <para>
        /// 而「刚点下载、一个字节都没写盘就重启」的记录，size 必然是 0 ——
        /// 禁选等于把最常见的场景挡在门外。
        /// </para>
        /// </remarks>
        public static bool CanResume(string dest, string fid, bool fromShare,
            string token, string pwdId, string stoken, int panKind = 0)
        {
            return Check(dest, fid, fromShare, token, pwdId, stoken, panKind, null).Can;
        }

        /// <summary>续传可行性检查的**完整结果**：能不能 + 为什么 + 用户该怎么办。</summary>
        public sealed class ResumeCheckResult
        {
            /// <summary>能不能续传。</summary>
            public bool Can;

            /// <summary>不能续传时的**原因**（人话，直接显示给用户）。</summary>
            public string Reason;

            /// <summary>用户该做什么（人话）。空 = 无需操作。</summary>
            public string NextAction;

            /// <summary>简短徽章文字（界面右上角小标签），空 = 不显示。</summary>
            public string Badge;
        }

        /// <summary>检查能否续传，并给出原因与下一步动作。</summary>
        /// <param name="shareUrl">原始分享链接。有它就能重新解析分享拿全套凭证 —— 这是「百分百能续传」的兜底。</param>
        public static ResumeCheckResult Check(string dest, string fid, bool fromShare,
            string token, string pwdId, string stoken, int panKind = 0,
            string shareUrl = null)
        {
            if (string.IsNullOrEmpty(dest))
            {
                return new ResumeCheckResult
                {
                    Can = false,
                    Reason = "这条记录没存下载路径，不知道文件该写到哪。",
                    NextAction = "回到「下载」页重新下载这个文件。",
                    Badge = "缺下载路径",
                };
            }

            if (string.IsNullOrEmpty(fid))
            {
                return new ResumeCheckResult
                {
                    Can = false,
                    Reason = "这条记录没存文件 ID，没法向网盘要直链。",
                    NextAction = "回到「下载」页重新解析并下载这个文件。",
                    Badge = "缺文件信息",
                };
            }

            if (fromShare)
            {
                // 🚨🚨 2026-11-02 修复「阿里/迅雷分享任务永远不可续传」：
                // · 夸克 / UC（0/1）：重取直链必须带 pwd_id + stoken + share_fid_token，
                if (panKind == 2 || panKind == 3)
                {
                    // ⚠️ 但有个真实失败场景：记录是 2026-11-02 之前建的，
                    return new ResumeCheckResult { Can = true };
                }

                // 夸克 / UC 分享：必须有 pwd_id + stoken + share_fid_token 三件套。
                bool hasCred = !string.IsNullOrEmpty(token)
                    && !string.IsNullOrEmpty(pwdId)
                    && !string.IsNullOrEmpty(stoken);
                if (hasCred)
                    return new ResumeCheckResult { Can = true };

                if (!string.IsNullOrEmpty(shareUrl))
                {
                    // 凭证过期但链接还在 → 续传时会自动重解析，用户无感。
                    return new ResumeCheckResult { Can = true };
                }

                return new ResumeCheckResult
                {
                    Can = false,
                    Reason = "这条记录缺分享信息（分享 ID / 凭证），也没存原始分享链接，没法重新取直链。",
                    NextAction = "回到「下载」页把这个分享重新解析一次，再点下载 —— 分片都还在，会接着下，不会重下。",
                    Badge = "需重新解析",
                };
            }

            // 我的网盘：有 fid + dest 就够（直链可以重取）
            return new ResumeCheckResult { Can = true };
        }
    }
}
