// GeZi - 鸽子下载器

using System.Collections.Generic;

namespace GeZi.DownloadEngine.Validation;

/// <summary>一次哈希尝试的实测结果。</summary>
public sealed class HashProbe
{
    public string Algorithm { get; set; } = "";

    public string Expected { get; set; } = "";

    /// <summary>实际摘要；null = 计算失败（见 ）。</summary>
    public string Actual { get; set; }

    /// <summary>计算失败的原因（仅 为 null 时有意义）。</summary>
    public string Error { get; set; } = "";

    public bool Computed => Actual != null;

    public bool Matched =>
        Computed && string.Equals(Actual, Expected, System.StringComparison.OrdinalIgnoreCase);
}

/// <summary>内容校验的全部事实（只描述观测到的结果，不含任何判定策略）。</summary>
public sealed class VerifyFacts
{
    /// <summary>待校验文件是否存在。</summary>
    public bool FileExists { get; set; } = true;

    /// <summary>文件实际长度；-1 表示读不到（未知）。</summary>
    public long ActualLength { get; set; } = -1;

    /// <summary>接口声明的期望长度；0 表示未提供（不参与判定）。</summary>
    public long ExpectedLength { get; set; }

    /// <summary>按可信度从高到低排好的哈希尝试结果。</summary>
    public List<HashProbe> Probes { get; set; } = new List<HashProbe>(3);
}

/// <summary>内容校验的纯判定函数。</summary>
public static class VerifyDecision
{
    /// <summary>把观测事实翻译成唯一一份校验结论。</summary>
    public static VerifyOutcome Decide(VerifyFacts facts)
    {
        if (facts == null)
        {
            return VerifyOutcome.Fail("", "内容校验缺少观测数据");
        }

        if (!facts.FileExists)
        {
            return VerifyOutcome.Fail("", "待校验文件不存在");
        }

        // ① 长度是硬事实，先于哈希判断 —— 长度不对时连哈希都不用算。
        if (facts.ExpectedLength > 0 && facts.ActualLength >= 0
            && facts.ActualLength != facts.ExpectedLength)
        {
            return VerifyOutcome.Fail("长度",
                string.Format("文件长度不符（期望 {0} 字节，实际 {1} 字节），文件没有下载完整。请重新下载或续传。",
                    facts.ExpectedLength, facts.ActualLength));
        }

        List<HashProbe> probes = facts.Probes;
        int probeCount = probes?.Count ?? 0;

        if (probeCount == 0)
        {
            // 接口没给哈希：这是「未校验」，不是「通过」。上层据此显示未校验文案。
            return VerifyOutcome.Skip("未校验（接口未提供哈希）");
        }

        // ② 任一算法匹配即通过（夸克的 md5 元数据不可信，sha1/sha256 才是真的）。
        for (int i = 0; i < probeCount; i++)
        {
            HashProbe probe = probes[i];
            if (probe == null || !probe.Matched)
            {
                continue;
            }

            // 首选算法直接过 → 用默认文案；靠后面的算法救回来 → 把过程写清楚，便于排查。
            if (i == 0)
            {
                return VerifyOutcome.Pass(probe.Algorithm);
            }

            return VerifyOutcome.Pass(probe.Algorithm + "（多算法复核，其余算法不符）");
        }

        // ③ 一次比较都没发生（全部计算失败）→ 未校验。
        //    🚨 这是本函数存在的主要理由：原实现把「读取失败」写成「不一致」。
        bool anyCompared = false;
        var details = new List<string>(probeCount);
        foreach (HashProbe probe in probes)
        {
            if (probe == null)
            {
                continue;
            }

            if (probe.Computed)
            {
                anyCompared = true;
                details.Add(probe.Algorithm + " 不一致（期望 " + probe.Expected + "，实际 " + probe.Actual + "）");
            }
            else
            {
                details.Add(probe.Algorithm + " 计算失败：" + (probe.Error ?? ""));
            }
        }

        if (!anyCompared)
        {
            return VerifyOutcome.Skip("未校验（哈希无法计算：" + string.Join("；", details) + "）");
        }

        // ④ 真的算了、真的不等。仍然不直接判失败：网盘接口的哈希可能只是上传时的元数据
        //    （实测夸克就是这样），上层要用抽样逐字节复核来区分「元数据不可信」与「真损坏」。
        return VerifyOutcome.Warn(string.Join("；", details));
    }
}
