// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using GeZi.Core.Api;
using GeZi.Core.Support;
using GeZi.Providers;
using GeZi.Providers.Quark;
using GeZi.Providers.Uc;
using GeZi.Providers.Aliyun;
using GeZi.Providers.Xunlei;
using GeZi.Providers.Shared;
using GeZi.Providers.Qr;

using GeZi.Services;
namespace GeZi
{
    /// <summary>一条下载历史记录。字段与 Python 版 records 对齐。</summary>
    [DataContract]
    public class HistoryRecord
    {
        [DataMember(Order = 1)] public string Name { get; set; }
        [DataMember(Order = 2)] public string Size { get; set; }     // 显示用文本（"1.23 GB"），与 Python 一致
        [DataMember(Order = 3)] public string Path { get; set; }     // 本地完整路径，供"打开/定位"
        [DataMember(Order = 4)] public string Status { get; set; }   // 完成 / 失败 / 已取消 ...
        [DataMember(Order = 5)] public string Time { get; set; }     // "yyyy-MM-dd HH:mm:ss"
    }

    /// <summary>一条「解析过的分享」记录（按 h 唤出的历史面板用）。</summary>
    [DataContract]
    public class ShareHistoryEntry
    {
        /// <summary>浅拷贝（Save 加密前克隆用）。</summary>
        public ShareHistoryEntry Clone() { return (ShareHistoryEntry)MemberwiseClone(); }

        [DataMember(Order = 1)] public string PwdId { get; set; }

        /// <summary>提取码；无码时为空串。</summary>
        [DataMember(Order = 2)] public string Passcode { get; set; }

        /// <summary>解析时进入的目录（带 fid 的分享链接才有意义，普通分享是 "0"）。</summary>
        [DataMember(Order = 3)] public string StartFid { get; set; }

        /// <summary>面板里显示的名字：解析后根目录里的**第一个文件夹名**。</summary>
        [DataMember(Order = 4)] public string Name { get; set; }

        /// <summary>上面那个名字是不是文件夹 —— 决定面板里用文件夹图标还是文件图标。</summary>
        [DataMember(Order = 5)] public bool IsFolder { get; set; }

        /// <summary>解析时刻。"yyyy-MM-dd HH:mm:ss"，与下载历史同一个格式。</summary>
        [DataMember(Order = 6)] public string Time { get; set; }

        /// <summary>用户手动「置顶」的标记：置顶的始终排在最前，**不受后续解析的影响**。</summary>
        [DataMember(Order = 7)] public bool Pinned { get; set; }

        /// <summary>这条分享属于哪家网盘（GeZi.Core.Api.PanKind 的整数值，默认 0 = 夸克）。</summary>
        [DataMember(Order = 8)] public int PanKind { get; set; }

        /// <summary>上次校验出来的**有效性**结论，落盘保存：0 = 还不知道，1 = 有效，2 = 已失效。</summary>
        [DataMember(Order = 9)] public int Validity { get; set; }

        /// <summary>上面那次结论的时刻（"yyyy-MM-dd HH:mm:ss"），用来做跨会话的缓存有效期。</summary>
        [DataMember(Order = 10)] public string ValidityAt { get; set; }

        /// <summary>解析时用户粘的**原始链接**。</summary>
        [DataMember(Order = 11)] public string Url { get; set; }

        /// <summary>失效判据版本：2 起才把「失效」结论当可信缓存（旧版本误标过）。</summary>
        [DataMember(Order = 12)] public int ValidityVersion { get; set; }
    }

    /// <summary>下载历史 + 未完成任务记录 + 解析历史的持久化。</summary>
    internal static class HistoryStore
    {
        private const int MaxRecords = 200;   // 与 Python Flet 版一致

        /// <summary>解析历史的上限。比下载历史小得多：它是"最近打开过什么"，翻久了没意义， 而且每条都要在面板里画出来。</summary>
        private const int MaxShareHistory = 50;

        /// <summary>整个 state.json 的读改写互斥锁。</summary>
        private static readonly object Gate = new object();

        /// <summary>可选的日志出口（由 MainWindow 启动时挂上）。</summary>
        public static Action<string> LogSink { get; set; }

        [DataContract]
        private sealed class State
        {
            [DataMember(Order = 1)] public List<HistoryRecord> Records { get; set; }
            [DataMember(Order = 2)] public List<PendingTask> Pending { get; set; }
            /// <summary>解析历史。⚠️ 老 state.json 里没有这个字段 → 反序列化为 null，Load 里补空表。</summary>
            [DataMember(Order = 3)] public List<ShareHistoryEntry> Shares { get; set; }
        }

        private static string StatePath
        {
            get
            {
                try
                {
                    string dir = Path.GetDirectoryName(SettingsStore.FilePath);
                    return Path.Combine(dir, "GeZi.state.json");
                }
                catch
                {
                    return Path.Combine(Util.GetLocalAppDataDir(), "GeZi.state.json");
                }
            }
        }

        /// <summary>2026-12-26：内存缓存 —— 原来每次 GetPending/SetPending 都读文件+反序列化，续传几十条任务时 UI 线程反复读盘。</summary>
        private static State _cached;
        private static bool _pendingDirty;
        private static bool _saveRunning;

        private static State Load()
        {
            if (_cached != null) return _cached;
            try
            {
                if (File.Exists(StatePath))
                {
                    using (var fs = File.OpenRead(StatePath))
                    {
                        var ser = new DataContractJsonSerializer(typeof(State));
                        var s = ser.ReadObject(fs) as State;
                        if (s != null)
                        {
                            if (s.Records == null) s.Records = new List<HistoryRecord>();
                            if (s.Pending == null) s.Pending = new List<PendingTask>();
                            if (s.Shares == null) s.Shares = new List<ShareHistoryEntry>();
                            // 2026-12-05：清洗旧版分享 ID 解析 bug 留下的脏数据
                            // （如 `aqzecRA1FGBhttps`），并把能推断的 PanKind 修正过来。
                            SanitizeShares(s.Shares);
                            // 状态文件里存的 Url/Token/Stoken/Passcode 是 DPAPI 密文；
                            // 内存中恢复成明文，UI 与续传逻辑无需感知加密细节。
                            DecryptSecrets(s);
                            _cached = s;
                            return s;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 🚨 原来这里是裸 catch {}：文件读坏了照样返回空 State，
                // 所以读失败时先把坏文件改名留档，再降级成空状态。
                QuarantineBrokenState(ex);
            }
            _cached = new State
            {
                Records = new List<HistoryRecord>(),
                Pending = new List<PendingTask>(),
                Shares = new List<ShareHistoryEntry>(),
            };
            return _cached;
        }

        /// <summary>清洗解析历史里的脏数据。</summary>
        private static void SanitizeShares(List<ShareHistoryEntry> shares)
        {
            if (shares == null) return;
            foreach (var it in shares)
            {
                if (it == null || string.IsNullOrEmpty(it.PwdId)) continue;

                int cut = it.PwdId.IndexOf("http", StringComparison.OrdinalIgnoreCase);
                if (cut > 0) it.PwdId = it.PwdId.Substring(0, cut);

                // 只有当录入值不合法（默认 0 = 夸克）且 ID 形状指向其它一家时才推断，
                // 正常写入的 PanKind 不动。
                if (it.PanKind <= 0)
                {
                    int guessed = GuessPanKind(it.PwdId);
                    if (guessed != 0) it.PanKind = guessed;
                }
            }
        }

        /// <summary>按分享 ID 的形状推断它属于哪家（仅用于修复老脏数据）： · 阿里：11 位 base62，含大写字母（aqzecRA1FGB） · 迅雷：纯数字 · 夸克/UC：12 位小写十六进制 —— 与默认 0 一致，不用改</summary>
        private static int GuessPanKind(string shareId)
        {
            if (string.IsNullOrEmpty(shareId)) return 0;
            bool hasUpper = false, allDigit = true;
            foreach (char c in shareId)
            {
                if (char.IsUpper(c)) hasUpper = true;
                if (!char.IsDigit(c)) allDigit = false;
            }
            if (allDigit) return (int)PanKind.Xunlei;
            if (hasUpper && shareId.Length == 11) return (int)PanKind.Aliyun;
            return 0;
        }


        /// <summary>把读不动的 GeZi.state.json 改名留档（.broken-yyyyMMddHHmmss）。</summary>
        private static void QuarantineBrokenState(Exception cause)
        {
            try
            {
                string path = StatePath;
                if (!File.Exists(path)) return;

                string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                string target = path + ".broken-" + stamp;
                int n = 1;
                while (File.Exists(target))
                {
                    target = path + ".broken-" + stamp + "-" + n;
                    n++;
                }
                File.Move(path, target);

                // 留档成功 → 之后写的都是新文件，不会覆盖用户原有记录。
                // 原始异常文本不写进日志（可能含路径），只记一句人话。
                LogSink?.Invoke("历史记录文件读不动（" + cause.GetType().Name +
                                "），已留档为 " + Path.GetFileName(target) + "，本次以空记录启动。");
            }
            catch
            {
                // 留档失败（文件被占用/无权限）：仍然降级成空状态，
                // 至少保证程序能启动；用户原文件没被删。
            }
        }

        /// <summary>保存状态。返回 false = 没写进磁盘（已记日志）。</summary>
        private static bool Save(State s)
        {
            s = CloneForSave(s);
            string tmp = null;
            Action restore = null;
            try
            {
                string path = StatePath;
                // 唯一临时文件 + Flush(true) + 一次 Replace：
                // 旧实现“删原文件再 Move”，删除与移动之间断电会同时丢掉旧记录和新记录。
                tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                // 落盘前把敏感字段临时换成密文；finally 里立刻恢复内存明文。
                restore = EncryptSecrets(s);
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var ser = new DataContractJsonSerializer(typeof(State));
                    ser.WriteObject(fs, s);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(tmp, path, null);
                else
                    File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                try { if (!string.IsNullOrEmpty(tmp)) File.Delete(tmp); } catch { /* 删不掉临时文件只会留下一个 .tmp 残片；state.json 未被覆盖（Replace/Move 之前失败才会进这里） */ }
                try { FileLog.Write(LogLevel.Detail, "[state] 保存失败: " + ex.GetType().Name + " " + ex.Message); } catch { /* 保存失败已返回 false 交给调用方，连日志都写不进时无处可写，不能反过来抛 */ }
                return false;
            }
            finally
            {
                if (restore != null)
                {
                    try { restore(); } catch { /* finally 里把临时密文字段还原成明文；还原失败时 ProtectField 对已加密值原样返回，下次 Save 不会二次加密 */ }
                }
            }
            return true;
        }

        // ---------------- 敏感字段加解密 ----------------

        /// <summary>把密文字段解回明文。旧版明文（无 enc: 前缀）原样保留。</summary>
        private static void DecryptSecrets(State s)
        {
            if (s == null) return;
            if (s.Pending != null)
            {
                foreach (var p in s.Pending)
                {
                    if (p == null) continue;
                    p.Url = SecretProtector.UnprotectField(p.Url);
                    p.Token = SecretProtector.UnprotectField(p.Token);
                    p.Stoken = SecretProtector.UnprotectField(p.Stoken);
                    p.Passcode = SecretProtector.UnprotectField(p.Passcode);
                }
            }
            if (s.Shares != null)
            {
                foreach (var h in s.Shares)
                {
                    if (h == null) continue;
                    h.Passcode = SecretProtector.UnprotectField(h.Passcode);
                }
            }
        }

        /// <summary>把敏感字段临时加密，返回“还原内存明文”的动作。</summary>
        private static Action EncryptSecrets(State s)
        {
            var restore = new List<Action>();
            if (s == null)
                return () => { };

            if (s.Pending != null)
            {
                foreach (var p in s.Pending)
                {
                    if (p == null) continue;
                    var item = p;
                    string url = item.Url, token = item.Token, stoken = item.Stoken, passcode = item.Passcode;
                    restore.Add(() =>
                    {
                        item.Url = url;
                        item.Token = token;
                        item.Stoken = stoken;
                        item.Passcode = passcode;
                    });
                    item.Url = SecureField(url);
                    item.Token = SecureField(token);
                    item.Stoken = SecureField(stoken);
                    item.Passcode = SecureField(passcode);
                }
            }

            if (s.Shares != null)
            {
                foreach (var h in s.Shares)
                {
                    if (h == null) continue;
                    var item = h;
                    string passcode = item.Passcode;
                    restore.Add(() => { item.Passcode = passcode; });
                    item.Passcode = SecureField(passcode);
                }
            }

            return () =>
            {
                foreach (var r in restore)
                {
                    try { r(); } catch { /* 每个字段的还原互相独立，某个失败不影响其它字段；未还原的那个保持密文，重新加密时原样返回 */ }
                }
            };
        }

        private static string SecureField(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return plain;
            try { return SecretProtector.ProtectField(plain); }
            catch { return ""; }   // DPAPI 不可用 → 不写明文
        }

        // ---------------- 历史记录 ----------------

        public static List<HistoryRecord> GetHistory()
        {
            var s = Load();
            var list = new List<HistoryRecord>(s.Records);
            list.Reverse();   // 新的在前
            return list;
        }

        /// <summary>追加一条历史。超出上限时丢最旧的。</summary>
        public static void AddHistory(string name, string size, string path, string status)
        {
            lock (Gate)
            {
                var s = Load();
                s.Records.Add(new HistoryRecord
                {
                    Name = name,
                    Size = size,
                    Path = path,
                    Status = status,
                    Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                });
                if (s.Records.Count > MaxRecords)
                    s.Records.RemoveRange(0, s.Records.Count - MaxRecords);
                Save(s);
            }
        }

        public static void ClearHistory()
        {
            lock (Gate)
            {
                var s = Load();
                s.Records.Clear();
                Save(s);
            }
        }

        // ---------------- 解析历史（按 h 唤出的面板用） ----------------

        /// <summary>解析历史：**置顶的在最前**，其余按时间倒序（新的在前）。</summary>
        public static List<ShareHistoryEntry> GetShareHistory()
        {
            var s = Load();
            var list = new List<ShareHistoryEntry>(s.Shares);
            list.Reverse();   // 存储是"旧的在前"，给 UI 时翻成"新的在前"
            if (list.TrueForAll(x => !x.Pinned))
                return list;

            // 置顶的提到最前；两段内部都保持"新的在前"
            var result = list.FindAll(x => x.Pinned);
            result.AddRange(list.FindAll(x => !x.Pinned));
            return result;
        }

        /// <summary>记一条解析历史。 pwd_id 相同就把旧的删掉再插到**末尾**（= 最新）—— 再解析一次同一条链接，只是让它回到列表最前面并更新名字/提取码/时间， 而不是堆出好几条一模一样的记录。</summary>
        public static void AddShareHistory(string pwdId, string passcode, string startFid,
            string name, bool isFolder, int panKind = 0, string url = null)
        {
            if (string.IsNullOrEmpty(pwdId)) return;
            try
            {
                lock (Gate)
                {
                var s = Load();
                bool wasPinned = false;
                for (int i = s.Shares.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(s.Shares[i].PwdId, pwdId, StringComparison.Ordinal))
                    {
                        wasPinned = wasPinned || s.Shares[i].Pinned;
                        s.Shares.RemoveAt(i);
                    }
                }
                s.Shares.Add(new ShareHistoryEntry
                {
                    PwdId = pwdId,
                    Passcode = passcode ?? "",
                    StartFid = string.IsNullOrEmpty(startFid) ? "0" : startFid,
                    Name = name ?? "",
                    IsFolder = isFolder,
                    Pinned = wasPinned,
                    PanKind = panKind,
                    Url = url ?? "",
                    Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                });
                if (s.Shares.Count > MaxShareHistory)
                    s.Shares.RemoveRange(0, s.Shares.Count - MaxShareHistory);
                Save(s);
                }
            }
            catch
            {
                // Load 读坏会先留档成空状态、Save 失败自己记 Detail，这里没有需要再处理的异常
            }
        }

        /// <summary>置顶 / 取消置顶某条解析历史。</summary>
        public static void SetSharePinned(string pwdId, bool pinned)
        {
            if (string.IsNullOrEmpty(pwdId)) return;
            try
            {
                lock (Gate)
                {
                    var s = Load();
                    foreach (var e in s.Shares)
                    {
                        if (string.Equals(e.PwdId, pwdId, StringComparison.Ordinal))
                            e.Pinned = pinned;
                    }
                    Save(s);
                }
            }
            catch
            {
                // 置顶只改内存加一次 Save；Save 失败已在内部记 Detail，最坏是这次置顶重启后回退
            }
        }

        /// <summary>把一批「分享是否有效」的校验结论落盘（0 未知 / 1 有效 / 2 失效）。</summary>
        public static void SetShareValidity(IDictionary<string, int> results)
        {
            if (results == null || results.Count == 0) return;
            try
            {
                lock (Gate)
                {
                var s = Load();
                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                bool changed = false;
                foreach (var e in s.Shares)
                {
                    int v;
                    if (e == null || e.PwdId == null) continue;
                    if (!results.TryGetValue(e.PwdId, out v)) continue;
                    if (e.Validity == v && e.ValidityVersion >= 2 && !string.IsNullOrEmpty(e.ValidityAt)) continue;
                    e.Validity = v;
                    e.ValidityAt = now;
                    e.ValidityVersion = 2;
                    changed = true;
                }
                if (changed) Save(s);
                }
            }
            catch
            {
                // 批量结论一次写盘，Save 失败已在内部记 Detail；下次打开面板会重新校验
            }
        }

        /// <summary>删掉某条解析历史（按 pwd_id）。</summary>
        public static void RemoveShareHistory(string pwdId)
        {
            if (string.IsNullOrEmpty(pwdId)) return;
            try
            {
                lock (Gate)
                {
                    var s = Load();
                    for (int i = s.Shares.Count - 1; i >= 0; i--)
                    {
                        if (string.Equals(s.Shares[i].PwdId, pwdId, StringComparison.Ordinal))
                            s.Shares.RemoveAt(i);
                    }
                    Save(s);
                }
            }
            catch
            {
                // 删除同样走 Load 改 Save；Save 失败已在内部记 Detail，最坏是这条记录下次还在
            }
        }

        /// <summary>给某条解析历史改个显示名（用户在右键菜单里「重命名」用）。</summary>
        /// <returns>真的改到并写盘了才返回 true。</returns>
        public static bool RenameShareHistory(string pwdId, string newName)
        {
            if (string.IsNullOrEmpty(pwdId)) return false;
            string name = (newName ?? "").Trim();
            if (name.Length == 0) return false;
            try
            {
                lock (Gate)
                {
                    var s = Load();
                    bool changed = false;
                    foreach (var e in s.Shares)
                    {
                        if (string.Equals(e.PwdId, pwdId, StringComparison.Ordinal))
                        {
                            e.Name = name;
                            changed = true;
                        }
                    }
                    if (changed) Save(s);
                    return changed;
                }
            }
            catch { return false; }
        }
        public static void ClearShareHistory()
        {
            lock (Gate)
            {
                var s = Load();
                s.Shares.Clear();
                Save(s);
            }
        }

        // ---------------- 未完成任务 ----------------

        public static List<PendingTask> GetPending()
        {
            lock (Gate) { return Load().Pending; }
        }

        /// <summary>整体覆盖未完成任务列表（由 UI 在任务状态变化时调用）。2026-12-26：只更新缓存并调度后台合并写盘，UI 线程不再同步写 state.json。</summary>
        public static void SetPending(List<PendingTask> pending)
        {
            lock (Gate)
            {
                var s = Load();
                s.Pending = pending ?? new List<PendingTask>();
                ScheduleSaveLocked();
            }
        }

        public static void ClearPending()
        {
            lock (Gate)
            {
                var s = Load();
                s.Pending.Clear();
                ScheduleSaveLocked();
            }
        }

        /// <summary>后台合并写盘：多次状态变化只写最后一次（150ms 合并窗口）。</summary>
        private static void ScheduleSaveLocked()
        {
            _pendingDirty = true;
            if (_saveRunning) return;
            _saveRunning = true;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => SaveLoop());
        }

        private static void SaveLoop()
        {
            while (true)
            {
                lock (Gate)
                {
                    if (!_pendingDirty)
                    {
                        _saveRunning = false;
                        return;
                    }
                    _pendingDirty = false;
                    Save(_cached);
                }
                try { System.Threading.Thread.Sleep(150); } catch { /* 合并窗口等待失败不影响下一轮写盘 */ }
            }
        }

        /// <summary>克隆一份给 Save 加密用，避免 EncryptSecrets 临时改到内存缓存里的明文。</summary>
        private static State CloneForSave(State s)
        {
            if (s == null) return null;
            var c = new State
            {
                Records = s.Records == null ? null : new List<HistoryRecord>(s.Records),
                Pending = s.Pending == null ? null : new List<PendingTask>(s.Pending.Count),
                Shares = s.Shares == null ? null : new List<ShareHistoryEntry>(s.Shares.Count),
            };
            if (s.Pending != null)
            {
                foreach (var p in s.Pending)
                    c.Pending.Add(p == null ? null : p.Clone());
            }
            if (s.Shares != null)
            {
                foreach (var h in s.Shares)
                    c.Shares.Add(h == null ? null : h.Clone());
            }
            return c;
        }
    }

    /// <summary>未完成任务的跨重启记录。</summary>
    [DataContract]
    public class PendingTask
    {
        /// <summary>浅拷贝（Save 加密前克隆用）。</summary>
        public PendingTask Clone() { return (PendingTask)MemberwiseClone(); }

        [DataMember(Order = 1)] public string Name { get; set; }
        [DataMember(Order = 2)] public string Dest { get; set; }
        [DataMember(Order = 3)] public string Url { get; set; }
        [DataMember(Order = 4)] public string Fid { get; set; }
        [DataMember(Order = 5)] public string Token { get; set; }
        [DataMember(Order = 6)] public bool FromShare { get; set; }
        [DataMember(Order = 7)] public long Size { get; set; }
        [DataMember(Order = 8)] public bool StreamPlay { get; set; }
        [DataMember(Order = 9)] public string Status { get; set; }

        // ---- 以下为续传所需（Order ≥ 10），旧记录里缺省 = 默认值 ----

        /// <summary>分享链接的 pwd_id —— 分享模式下重取链要用。</summary>
        [DataMember(Order = 10)] public string PwdId { get; set; }

        /// <summary>分享的 stoken（取链凭证）—— 分享模式下重取链要用。</summary>
        [DataMember(Order = 11)] public string Stoken { get; set; }

        /// <summary>分享提取码；无码时为空串。</summary>
        [DataMember(Order = 12)] public string Passcode { get; set; }

        /// <summary>该任务的相对目录（用于重建目标路径，保持目录结构）。</summary>
        [DataMember(Order = 13)] public string RelDir { get; set; }

        /// <summary>分享链接的进入目录 fid（带 fid 的分享链接才有意义，普通分享是 "0"）。</summary>
        [DataMember(Order = 15)] public string StartFid { get; set; }

        /// <summary>文件在分享内的**完整相对目录**（相对 ，不是相对浏览目录）。</summary>
        [DataMember(Order = 16)] public string ShareRelDir { get; set; }

        /// <summary>内容哈希；重启后续传仍用同一组期望值校验。</summary>
        [DataMember(Order = 17)] public string Md5 { get; set; }
        [DataMember(Order = 18)] public string Sha1 { get; set; }
        [DataMember(Order = 19)] public string Sha256 { get; set; }

        /// <summary>写入模式是否为"边下边播"（独立分片+边合并）。</summary>
        [DataMember(Order = 14)] public bool StreamPlayMode { get; set; }

        /// <summary>该任务来自哪个网盘。旧记录没有这个字段 → 反序列化得到 0 = 夸克， 正好是历史数据的真实来源，所以天然向后兼容。</summary>
        [DataMember(Order = 20)] public int PanKindValue { get; set; }

        // 🚨 为什么必须加这几项：原来只有 FromShare 一个 bool，却要表达**三种**语义 ——
        // 一个 bool 分不清，续传就会判错分支 → 必然失败。

        /// <summary>这条任务的**来源类型**（见 ）。</summary>
        [DataMember(Order = 21)] public int Source { get; set; }

        /// <summary>原始分享链接（完整 URL，含提取码若有）。</summary>
        [DataMember(Order = 22)] public string ShareUrl { get; set; }

        /// <summary>转存后的文件 fid（分享已转存到自己网盘时才有值）。</summary>
        [DataMember(Order = 23)] public string SavedFid { get; set; }

        /// <summary>上一次续传失败的真实原因（人话，直接显示在界面上）。</summary>
        [DataMember(Order = 24)] public string ResumeHint { get; set; }

        /// <summary>任务创建时刻（本地时间 ticks，UTC 基准的 DateTime.Ticks + 本地偏移已折算）。</summary>
        [DataMember(Order = 25)] public long CreatedAtTicks { get; set; }

        /// <summary>这条任务属于**哪个账号**（同一家网盘可能有多个账号）。</summary>
        [DataMember(Order = 26)] public string AccountTag { get; set; }

        /// <summary>上次下载用的直链 + 请求头的**加密快照**（见 LinkSnapshot）。</summary>
        [DataMember(Order = 27)] public string LinkSnapshot { get; set; }

        /// <summary>按本地日期返回分组标签。</summary>
        public string DateGroupLabel()
        {
            return GeZi.Core.Support.PendingDateGroup.Label(CreatedAtTicks);
        }

        /// <summary>分组排序键。判据只在 Core 的 PendingDateGroup 里有一份。</summary>
        public int DateGroupOrder()
        {
            return GeZi.Core.Support.PendingDateGroup.Order(CreatedAtTicks);
        }

        /// <summary>解析出**真正**的来源类型（兼容旧记录）。</summary>
        public PendingSource ResolveSource()
        {
            // 新记录直接采信（>0 说明是明确写过的）
            if (Source > 0)
                return (PendingSource)Source;

            // 与读侧这里原来是两份实现，注释都写着「必须一致」，但一份用魔数 2/3、
            return PendingSourceRules.From(FromShare, PanKindValue, SavedFid);
        }

        /// <summary>是否具备"可自动重取链"的完整信息。</summary>
        public bool CanResume
        {
            get
            {
                // 🚨 2026-11-02 撤销 2026-11-01 的 Size<=0 禁选 —— 那两个理由都是错的：
                // 必须把 PanKindValue 一起传进去：阿里/迅雷的分享任务不需要 stoken
                return Check().Can;
            }
        }

        /// <summary>续传可行性**完整检查**（能不能 + 为什么 + 怎么办）。</summary>
        public GeZi.Core.Models.ResumePolicy.ResumeCheckResult Check()
        {
            return GeZi.Core.Models.ResumePolicy.Check(
                Dest, Fid, FromShare, Token, PwdId, Stoken, PanKindValue, ShareUrl);
        }
    }
}
