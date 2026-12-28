// GeZi —— 多网盘下载器 (Multi-cloud downloader)

namespace GeZi.Core.Accounts
{
    /// <summary>密钥保险箱：只负责「按引用名存/取/删一段字符串」，不解释这段字符串是什么。</summary>
    public interface ISecretVault
    {
        /// <summary>后端名字（只用于日志与诊断）。</summary>
        string Name { get; }

        /// <summary>取密钥；没有、读不出、解不开都返回 false（不抛异常）。</summary>
        bool TryGet(string reference, out string secret);

        /// <summary>存密钥。返回 false 表示**这个后端收不下**（例如超过凭据管理器 2560 字节上限）， 由链式保险箱继续尝试下一个后端 —— 不是「写失败」。</summary>
        bool Set(string reference, string secret);

        /// <summary>删密钥；本来就不存在也算成功。</summary>
        void Delete(string reference);
    }
}
