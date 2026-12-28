// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.IO;
using GeZi.Core.Accounts;
using GeZi.Core.Api;
using LiteDB;

namespace GeZi.Services.Accounts
{
    /// <summary>账号仓库的 LiteDB 实现：元数据进 accounts.db，密钥进 。</summary>
    public sealed class LiteDbAccountRepository : IAccountRepository, IDisposable
    {
        private const string CollectionName = "accounts";

        private readonly LiteDatabase _db;
        private readonly ISecretVault _vault;
        private readonly Action<string> _log;
        private readonly object _lock = new object();
        private bool _disposed;

        public LiteDbAccountRepository(string dbPath, ISecretVault vault, Action<string> log = null)
        {
            if (string.IsNullOrEmpty(dbPath))
                throw new ArgumentNullException("dbPath");
            if (vault == null)
                throw new ArgumentNullException("vault");

            try
            {
                string dir = Path.GetDirectoryName(dbPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                _db = new LiteDatabase(new ConnectionString
                {
                    Filename = dbPath,
                    Connection = ConnectionType.Direct,
                });
                _db.GetCollection(CollectionName).EnsureIndex("Kind");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("账号库打不开：" + dbPath, ex);
            }

            _vault = vault;
            _log = log;
        }

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    ThrowIfDisposed();
                    return Collection.Count();
                }
            }
        }

        public IReadOnlyList<AccountRecord> ListAll()
        {
            lock (_lock)
            {
                ThrowIfDisposed();
                var list = new List<AccountRecord>();
                foreach (var doc in Collection.FindAll())
                    list.Add(FromDoc(doc));

                list.Sort(CompareRecords);
                return list;
            }
        }

        public IReadOnlyList<AccountRecord> List(PanKind kind)
        {
            lock (_lock)
            {
                ThrowIfDisposed();
                var list = new List<AccountRecord>();
                foreach (var doc in Collection.Find(Query.EQ("Kind", (int)kind)))
                    list.Add(FromDoc(doc));

                list.Sort(CompareRecords);
                return list;
            }
        }

        public AccountRecord Find(PanKind kind, string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;

            lock (_lock)
            {
                ThrowIfDisposed();
                var doc = Collection.FindById(IdOf(kind, key));
                return doc == null ? null : FromDoc(doc);
            }
        }

        public AccountRecord FindPrimary(PanKind kind)
        {
            lock (_lock)
            {
                ThrowIfDisposed();
                var docs = Collection.Find(Query.EQ("Kind", (int)kind));
                foreach (var doc in docs)
                {
                    if (doc.TryGetValue("IsPrimary", out BsonValue v) && v.AsBoolean)
                        return FromDoc(doc);
                }
                return null;
            }
        }

        public AccountRecord Upsert(AccountRecord record, string secret)
        {
            if (record == null)
                throw new ArgumentNullException("record");
            if (string.IsNullOrEmpty(record.Key))
                throw new ArgumentException("账号 Key 不能为空", "record");

            lock (_lock)
            {
                ThrowIfDisposed();

                string id = IdOf(record.Kind, record.Key);
                var existingDoc = Collection.FindById(id);
                AccountRecord existing = existingDoc == null ? null : FromDoc(existingDoc);

                record.SecretRef = AccountRefs.For(record.Kind, record.Key);

                if (!string.IsNullOrEmpty(secret))
                {
                    if (!_vault.Set(record.SecretRef, secret))
                        throw new InvalidOperationException("密钥保管失败：" + record.SecretRef);
                }

                if (string.IsNullOrEmpty(record.Identity))
                {
                    record.Identity = existing != null ? existing.Identity : "";
                    if (string.IsNullOrEmpty(record.Identity) && !string.IsNullOrEmpty(secret))
                    {
                        record.Identity = CredentialPolicies.For(record.Kind)
                            .Fingerprint(secret, record.AccountId);
                    }
                }

                DateTime now = DateTime.UtcNow;
                if (existing != null)
                {
                    record.CreatedUtc = existing.CreatedUtc;
                    if (record.LastUsedUtc == default(DateTime))
                        record.LastUsedUtc = existing.LastUsedUtc;
                }
                else
                {
                    if (record.CreatedUtc == default(DateTime))
                        record.CreatedUtc = now;
                    if (record.LastUsedUtc == default(DateTime))
                        record.LastUsedUtc = now;
                }

                Collection.Upsert(ToDoc(record));

                if (record.IsPrimary)
                    SetPrimaryCore(record.Kind, record.Key);

                return record;
            }
        }

        public void RotateSecret(PanKind kind, string key, string secret)
        {
            if (string.IsNullOrEmpty(secret))
                throw new ArgumentException("新密钥不能为空", "secret");

            lock (_lock)
            {
                ThrowIfDisposed();

                var doc = Collection.FindById(IdOf(kind, key));
                if (doc == null)
                    throw new InvalidOperationException("账号不存在：" + kind + "/" + key);

                string reference = AccountRefs.For(kind, key);
                if (!_vault.Set(reference, secret))
                    throw new InvalidOperationException("密钥保管失败：" + reference);

                doc["SecretRef"] = reference;
                doc["LastUsedUtc"] = DateTime.UtcNow;
                doc["State"] = (int)AccountState.Ok;
                Collection.Update(doc);
            }
        }

        public string ReadSecret(PanKind kind, string key)
        {
            lock (_lock)
            {
                ThrowIfDisposed();

                var doc = Collection.FindById(IdOf(kind, key));
                if (doc == null)
                    return null;

                string reference = doc.TryGetValue("SecretRef", out BsonValue v) && v.IsString
                    ? v.AsString
                    : AccountRefs.For(kind, key);

                string secret;
                if (_vault.TryGet(reference, out secret) && !string.IsNullOrEmpty(secret))
                    return secret;

                if (_log != null)
                    _log("账号密钥读不出来：" + reference);
                return null;
            }
        }

        public void SetPrimary(PanKind kind, string key)
        {
            lock (_lock)
            {
                ThrowIfDisposed();

                var doc = Collection.FindById(IdOf(kind, key));
                if (doc == null)
                    throw new InvalidOperationException("账号不存在：" + kind + "/" + key);

                SetPrimaryCore(kind, key);
            }
        }

        public bool Remove(PanKind kind, string key)
        {
            lock (_lock)
            {
                ThrowIfDisposed();

                string id = IdOf(kind, key);
                bool existed = Collection.FindById(id) != null;

                // 🚨 先删记录再删密钥：反过来一旦删密钥后进程被杀，
                // 会留下一条「记录在、密钥没了」的幽灵账号。
                Collection.Delete(id);

                try { _vault.Delete(AccountRefs.For(kind, key)); }
                catch (Exception ex)
                {
                    if (_log != null)
                        _log("账号记录已删，但密钥清理失败：" + AccountRefs.For(kind, key) + " " + ex.Message);
                }

                return existed;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                try { _db.Dispose(); } catch { /* Dispose 失败只可能是句柄已释放；再抛会污染退出流程 */ }
            }
        }

        private ILiteCollection<BsonDocument> Collection
        {
            get { return _db.GetCollection(CollectionName); }
        }

        private void SetPrimaryCore(PanKind kind, string key)
        {
            string keepId = IdOf(kind, key);
            foreach (var doc in Collection.Find(Query.EQ("Kind", (int)kind)))
            {
                bool want = string.Equals(doc["_id"].AsString, keepId, StringComparison.Ordinal);
                bool has = doc.TryGetValue("IsPrimary", out BsonValue v) && v.AsBoolean;
                if (has == want) continue;

                doc["IsPrimary"] = want;
                Collection.Update(doc);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException("LiteDbAccountRepository");
        }

        private static int CompareRecords(AccountRecord a, AccountRecord b)
        {
            int byKind = ((int)a.Kind).CompareTo((int)b.Kind);
            if (byKind != 0) return byKind;

            int byPrimary = b.IsPrimary.CompareTo(a.IsPrimary);
            if (byPrimary != 0) return byPrimary;

            return b.LastUsedUtc.CompareTo(a.LastUsedUtc);
        }

        private static string IdOf(PanKind kind, string key)
        {
            return ((int)kind).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + key;
        }

        private static BsonDocument ToDoc(AccountRecord r)
        {
            var doc = new BsonDocument();
            doc["_id"] = IdOf(r.Kind, r.Key);
            doc["Key"] = r.Key ?? "";
            doc["Kind"] = (int)r.Kind;
            doc["AccountId"] = r.AccountId ?? "";
            doc["Identity"] = r.Identity ?? "";
            doc["Nick"] = r.Nick ?? "";
            doc["AvatarUrl"] = r.AvatarUrl ?? "";
            doc["Remark"] = r.Remark ?? "";
            doc["IsPrimary"] = r.IsPrimary;
            doc["State"] = (int)r.State;
            doc["SecretRef"] = r.SecretRef ?? "";
            doc["CreatedUtc"] = r.CreatedUtc;
            doc["LastUsedUtc"] = r.LastUsedUtc;
            return doc;
        }

        private static AccountRecord FromDoc(BsonDocument doc)
        {
            var r = new AccountRecord();
            r.Key = Str(doc, "Key");
            r.Kind = (PanKind)Int(doc, "Kind");
            r.AccountId = Str(doc, "AccountId");
            r.Identity = Str(doc, "Identity");
            r.Nick = Str(doc, "Nick");
            r.AvatarUrl = Str(doc, "AvatarUrl");
            r.Remark = Str(doc, "Remark");
            r.IsPrimary = Bool(doc, "IsPrimary");
            r.State = (AccountState)Int(doc, "State");
            r.SecretRef = Str(doc, "SecretRef");
            r.CreatedUtc = Time(doc, "CreatedUtc");
            r.LastUsedUtc = Time(doc, "LastUsedUtc");
            return r;
        }

        private static string Str(BsonDocument doc, string name)
        {
            BsonValue v;
            return doc.TryGetValue(name, out v) && v != null && v.IsString ? v.AsString : "";
        }

        private static int Int(BsonDocument doc, string name)
        {
            BsonValue v;
            return doc.TryGetValue(name, out v) && v != null && v.IsInt32 ? v.AsInt32 : 0;
        }

        private static bool Bool(BsonDocument doc, string name)
        {
            BsonValue v;
            return doc.TryGetValue(name, out v) && v != null && v.IsBoolean && v.AsBoolean;
        }

        private static DateTime Time(BsonDocument doc, string name)
        {
            BsonValue v;
            if (!doc.TryGetValue(name, out v) || v == null || !v.IsDateTime)
                return default(DateTime);

            DateTime t = v.AsDateTime;
            // LiteDB 读出来的若是本地时间（Kind=Local），必须先换回 UTC 再标 Kind；
            if (t.Kind == DateTimeKind.Local)
                return t.ToUniversalTime();
            return t.Kind == DateTimeKind.Utc ? t : DateTime.SpecifyKind(t, DateTimeKind.Utc);
        }
    }
}
