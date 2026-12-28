// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;

namespace GeZi.DownloadEngine.Framework
{
    /// <summary>「整体限速」判定器：判断当前这轮「大部分连接同时变慢」到底是 **服务端按 IP 的整体配额低**，还是**个别连接掉队**。</summary>
    public class OverallSlowGate
    {
        /// <summary>抑制窗口的截止时刻（UTC 毫秒）。</summary>
        private long _holdUntilMs;

        /// <summary>「整体限速中」提示是否已经打过（只打一次，避免每 2 秒刷屏）。</summary>
        private bool _logged;

        /// <summary>当前是否处于整体限速状态（含粘滞窗口）。</summary>
        public bool Active { get; private set; }

        /// <summary>是否已经打过「整体限速中」的日志。</summary>
        public bool Logged { get { return _logged; } }

        /// <summary>抑制窗口的截止时刻（UTC 毫秒），0 表示从未判定过。</summary>
        public long HoldUntilMs { get { return _holdUntilMs; } }

        /// <summary>判定一轮。</summary>
        /// <param name="sampled">本轮有效样本数（能算出速度的连接数）。</param>
        /// <param name="slowCount">其中低于阈值的条数。</param>
        /// <param name="inflight">当前在飞连接数（用来判收尾期）。</param>
        /// <param name="endgameInflight">收尾期门槛：在飞 ≤ 本值即视为收尾。</param>
        /// <param name="minSamples">判定所需的最少样本数。</param>
        /// <param name="holdMs">判定成立后的粘滞时长（毫秒）。</param>
        /// <param name="nowMs">当前 UTC 毫秒。</param>
        /// <param name="newlyLogged">输出：本次调用**刚刚**打出「整体限速中」提示（调用方据此决定是否写日志）。</param>
        /// <returns>true = 本轮应当**跳过抢占**（整体限速中，抢占无意义且有害）； false = 正常抢占。</returns>
        public bool Evaluate(int sampled, int slowCount, int inflight, int endgameInflight,
            int minSamples, int holdMs, long nowMs, out bool newlyLogged)
        {
            newlyLogged = false;

            // 收尾期（在飞连接很少）：**不做**整体限速判定，永远允许抢占。
            bool endgame = inflight <= endgameInflight;
            if (endgame)
            {
                // ⚠️ 这里**不能**清 _logged：留着它，调用方的 ClearLogged() 才能
                Active = false;
                return false;
            }

            // 样本不足（多在启动爬坡期）：**既不判定也不抢占**。
            if (sampled < minSamples)
                return true;

            // 抑制窗口（粘滞）：判定一旦成立就稳定压住 holdMs，期间只观察不动手。
            bool systemic = nowMs < _holdUntilMs;

            // 过半连接同时低于阈值 → 整体限速。
            if (slowCount * 2 >= sampled)
            {
                systemic = true;
                _holdUntilMs = nowMs + holdMs;
                if (!_logged)
                {
                    _logged = true;
                    newlyLogged = true;
                }
            }

            Active = systemic;
            return systemic;
        }

        /// <summary>标记「整体限速已缓解」（调用方据此写日志）。</summary>
        public bool ClearLogged()
        {
            if (!_logged) return false;
            _logged = false;
            return true;
        }

        /// <summary>重置为初始状态（续传重来 / 自检用）。</summary>
        public void Reset()
        {
            _holdUntilMs = 0;
            _logged = false;
            Active = false;
        }
    }
}
