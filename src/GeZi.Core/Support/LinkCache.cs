// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Linq;
using GeZi.Core.Models;

namespace GeZi.Core.Support
{
    /// <summary>直链短时缓存。沿用早期原型定下的 `LINK_TTL = 600`（10 分钟）。</summary>
    public sealed class LinkCache
    {
        /// <summary>直链缓存有效期（秒）。取自 ， 必须小于服务端有效期，否则缓存命中时会直接发出死链。</summary>
        private const int TtlSeconds = LinkLifetime.CacheSeconds;

        private sealed class Entry
        {
            public string Url;
            /// <summary>写入时缓存所处的账号作用域（见 ）。</summary>
            public string Scope;
            public string Md5;
            public string Sha1;
            public string Sha256;
            public DateTime Stamp;
        }

        /// <summary>缓存条目上限（2026-12-04 优化）。</summary>
        private const int MaxEntries = 4096;

        /// <summary>账号作用域（2026-12-04）。</summary>
        public string Scope
        {
            get { return _scope; }
            set
            {
                string next = value ?? "";
                if (string.Equals(_scope, next, StringComparison.Ordinal))
                    return;
                _scope = next;
                Clear();
            }
        }

        private string _scope = "";

        private readonly Dictionary<string, Entry> _map =
            new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly object _lock = new object();

        /// <summary>命中且未过期时返回直链，否则返回 null。</summary>
        public string Get(string fid)
        {
            var link = GetLink(fid);
            return link == null ? null : link.DownloadUrl;
        }

        /// <summary>命中且未过期时返回带哈希的完整取链结果，否则返回 null。</summary>
        public DownloadLink GetLink(string fid)
        {
            if (string.IsNullOrEmpty(fid))
                return null;
            lock (_lock)
            {
                Entry e;
                if (!_map.TryGetValue(fid, out e))
                    return null;
                if (!string.Equals(e.Scope, _scope, StringComparison.Ordinal))
                {
                    // 不是这个账号写的 → 当成没有。宁可多取一次链，也不能把别家的链喂给下载器。
                    _map.Remove(fid);
                    return null;
                }
                if ((DateTime.UtcNow - e.Stamp).TotalSeconds > TtlSeconds)
                {
                    _map.Remove(fid);
                    return null;
                }
                return new DownloadLink
                {
                    Fid = fid,
                    DownloadUrl = e.Url,
                    Md5 = e.Md5,
                    Sha1 = e.Sha1,
                    Sha256 = e.Sha256,
                };
            }
        }

        /// <summary>写入（或刷新）一条直链。</summary>
        public void Put(string fid, string url)
        {
            PutLink(new DownloadLink { Fid = fid, DownloadUrl = url });
        }

        /// <summary>写入（或刷新）一条完整取链结果，保留内容哈希。</summary>
        public void PutLink(DownloadLink link)
        {
            if (link == null || string.IsNullOrEmpty(link.Fid) || string.IsNullOrEmpty(link.DownloadUrl))
                return;
            lock (_lock)
            {
                if (_map.Count >= MaxEntries)
                    TrimLocked();

                _map[link.Fid] = new Entry
                {
                    Url = link.DownloadUrl,
                    Scope = _scope,
                    Md5 = link.Md5,
                    Sha1 = link.Sha1,
                    Sha256 = link.Sha256,
                    Stamp = DateTime.UtcNow,
                };
            }
        }

        /// <summary>容量治理（必须持锁调用）：先删过期项，仍超上限就丢掉最旧的四分之一。</summary>
        private void TrimLocked()
        {
            DateTime now = DateTime.UtcNow;
            var expired = new List<string>();
            foreach (var kv in _map)
            {
                if ((now - kv.Value.Stamp).TotalSeconds > TtlSeconds)
                    expired.Add(kv.Key);
            }
            foreach (string key in expired)
                _map.Remove(key);

            if (_map.Count < MaxEntries)
                return;

            int drop = _map.Count / 4 + 1;
            foreach (var kv in _map.OrderBy(x => x.Value.Stamp).Take(drop).ToList())
                _map.Remove(kv.Key);
        }

        /// <summary>清空缓存。切换账号、重新解析分享时必须调用 —— 否则会拿旧账号的链。</summary>
        public void Clear()
        {
            lock (_lock)
                _map.Clear();
        }

        /// <summary>移除单条（下载器判定该链已失效时调用，避免继续命中坏链）。</summary>
        public void Invalidate(string fid)
        {
            if (string.IsNullOrEmpty(fid))
                return;
            lock (_lock)
                _map.Remove(fid);
        }
    }
}
