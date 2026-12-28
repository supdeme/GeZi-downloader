// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System.Collections.Generic;
using GeZi.Core.Api;

namespace GeZi.Core.Accounts
{
    /// <summary>账号仓库：元数据 + 密钥的**唯一真相源**。</summary>
    public interface IAccountRepository
    {
        /// <summary>记录总数（诊断用）。</summary>
        int Count { get; }

        /// <summary>全部账号（按网盘、主账号、最近使用排序）。</summary>
        IReadOnlyList<AccountRecord> ListAll();

        /// <summary>某家网盘的全部账号。</summary>
        IReadOnlyList<AccountRecord> List(PanKind kind);

        /// <summary>按网盘 + Key 找；没有返回 null。</summary>
        AccountRecord Find(PanKind kind, string key);

        /// <summary>这家网盘的主账号；没有返回 null。</summary>
        AccountRecord FindPrimary(PanKind kind);

        /// <summary>写入（新增或覆盖）元数据，并在给了 时同时写密钥。</summary>
        AccountRecord Upsert(AccountRecord record, string secret);

        /// <summary>只轮换密钥（续期/刷新令牌时用），元数据不动。</summary>
        void RotateSecret(PanKind kind, string key, string secret);

        /// <summary>取密钥；读不出返回 null（调用方据此标 ）。</summary>
        string ReadSecret(PanKind kind, string key);

        /// <summary>把某条设为主账号，同家其它记录自动取消。</summary>
        void SetPrimary(PanKind kind, string key);

        /// <summary>删除账号**及其密钥**；返回是否真的删掉了记录。</summary>
        bool Remove(PanKind kind, string key);
    }
}
