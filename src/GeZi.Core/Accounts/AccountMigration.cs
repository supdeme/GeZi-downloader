// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using GeZi.Core.Api;

namespace GeZi.Core.Accounts
{
    /// <summary>旧档案（accounts/{kind}/{key}.xml）在迁移时的一个快照。</summary>
    public sealed class LegacyAccount
    {
        public PanKind Kind { get; set; }
        public string Key { get; set; }
        public string Nick { get; set; }

        /// <summary>已解密的凭证原文（Cookie / rt:xxx / xlrec:xxx）。</summary>
        public string Secret { get; set; }

        public string AccountId { get; set; }
        public string Remark { get; set; }
        public string AvatarUrl { get; set; }
        public bool IsPrimary { get; set; }
        public DateTime SavedUtc { get; set; }
    }

    /// <summary>把旧档案一次性搬进仓库。</summary>
    public static class AccountMigration
    {
        /// <summary>执行迁移，返回写入/覆盖的条数。</summary>
        public static int Import(IAccountRepository repo, IEnumerable<LegacyAccount> legacy, DateTime nowUtc)
        {
            if (repo == null)
                throw new ArgumentNullException("repo");
            if (legacy == null)
                return 0;

            if (nowUtc.Kind != DateTimeKind.Utc)
                nowUtc = nowUtc.ToUniversalTime();

            int imported = 0;
            var primaries = new List<LegacyAccount>();

            foreach (var old in legacy)
            {
                if (old == null || string.IsNullOrEmpty(old.Key) || string.IsNullOrEmpty(old.Secret))
                    continue;

                AccountRecord existing = repo.Find(old.Kind, old.Key);
                var record = new AccountRecord
                {
                    Key = old.Key,
                    Kind = old.Kind,
                    AccountId = old.AccountId ?? "",
                    Identity = CredentialPolicies.For(old.Kind).Fingerprint(old.Secret, old.AccountId),
                    Nick = old.Nick ?? "",
                    AvatarUrl = old.AvatarUrl ?? "",
                    Remark = old.Remark ?? "",
                    // 主账号先全部关掉，循环结束后统一设置 —— 避免迁移中途出现两个主账号。
                    IsPrimary = false,
                    State = AccountState.Ok,
                    SecretRef = AccountRefs.For(old.Kind, old.Key),
                    CreatedUtc = existing != null
                        ? existing.CreatedUtc
                        : (old.SavedUtc == default(DateTime) ? nowUtc : old.SavedUtc.ToUniversalTime()),
                    LastUsedUtc = existing != null ? existing.LastUsedUtc : nowUtc,
                };

                repo.Upsert(record, old.Secret);
                imported++;

                if (old.IsPrimary)
                    primaries.Add(old);
            }

            for (int i = 0; i < primaries.Count; i++)
            {
                repo.SetPrimary(primaries[i].Kind, primaries[i].Key);
            }

            return imported;
        }
    }
}
