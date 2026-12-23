using WenJianLu.Core.Run;

namespace WenJianLu.Core.Encounters;

/// <summary>
/// Chinese-facing text helpers for run story flags, combat intro barks and run epilogues.
/// Keeps raw developer flag IDs out of UI surfaces.
/// </summary>
public static class StoryClueFormatter
{
    public const string FlagLaoWangClue = "LAOWANG_CLUE_1";
    public const string FlagLedgerExtraPostureBreak = "LEDGER_EXTRA_POSTURE_BREAK";

    public static string FormatFlagName(string flagId)
    {
        if (string.IsNullOrWhiteSpace(flagId))
        {
            return "旧日线索";
        }

        return flagId.Trim().ToUpperInvariant() switch
        {
            FlagLaoWangClue => "老王铁锤图谱",
            FlagLedgerExtraPostureBreak => "墙缝旧欠条",
            _ => "旧日线索",
        };
    }

    public static string FormatFlagsSummary(IEnumerable<string> flags)
    {
        if (flags is null)
        {
            return string.Empty;
        }

        var names = new List<string>();
        foreach (string flag in flags)
        {
            if (string.IsNullOrWhiteSpace(flag)) continue;
            string name = FormatFlagName(flag);
            if (!names.Contains(name, StringComparer.Ordinal))
            {
                names.Add(name);
            }
        }

        return string.Join(" · ", names);
    }

    public static string GetCombatIntroBark(string enemyId, IReadOnlySet<string> storyFlags, bool isCorrupted)
    {
        bool hasLaoWangClue = storyFlags is not null && storyFlags.Contains(FlagLaoWangClue);

        switch (enemyId)
        {
            case "enemy_02_gatekeeper":
                return isCorrupted
                    ? "知客道人手里的印泥泛着黑光：“先讨个手印，再问你一句——后山那个姓王的老王，你可见过？”"
                    : "知客道人把印泥往前一推：“先按手印，再问一句——后山那个老王，你可见过？”";

            case "enemy_04_wooden_puppet":
                return hasLaoWangClue
                    ? "木偶关节咯吱抬起——凹痕与老王崩口铁锤的缺口分毫不差，图谱上的记号对上了。"
                    : "木头人偶缓缓抬臂，肩甲凹痕里嵌着陈年木屑。";

            case "boss_08_qingfeng":
                return hasLaoWangClue
                    ? "清风道长：“王某的八百文，昨天便划了。”你展开老王铁锤图谱，印台缺口与锤痕严丝合缝。"
                    : "清风道长拂尘一摆：“王某的八百文，昨天便划了，你倒来晚了。”";

            case "boss_09_xuanjizi":
                return isCorrupted
                    ? "玄机子提笔在星图上勾画，把你们讨薪匠人的工名一个一个写进了星图。"
                    : "玄机子头也不抬：“讨薪的，工名我早写进星图了，跑不掉的。”";

            default:
                return string.Empty;
        }
    }

    public static string GetRunEndNarrative(RunState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        bool hasLaoWangClue = state.StoryFlags.Contains(FlagLaoWangClue);
        bool hasLedgerClue = state.StoryFlags.Contains(FlagLedgerExtraPostureBreak);

        if (state.Phase == RunPhase.Victory)
        {
            if (hasLaoWangClue)
            {
                return hasLedgerClue
                    ? "青城的盖印凭据落进账本，墙缝旧欠条的落款与三两四钱终于对上，你提锤下山。"
                    : "青城的盖印凭据落进账本，三两四钱的旧账终于结清，你提锤下山。";
            }

            return hasLedgerClue
                ? "青城山门的账目一笔勾销，墙缝旧欠条收进账本，你揣着工钱下山。"
                : "青城山门的账目一笔勾销，你揣着工钱与一身疲累下山。";
        }

        if (state.Phase == RunPhase.Defeat)
        {
            if (hasLaoWangClue)
            {
                return "你倒在山道上，但锤子找回来了，半块硬饼还在布里，这笔账下回接着讨。";
            }

            return hasLedgerClue
                ? "你倒在山道上，怀里那张墙缝旧欠条还带着余温，这笔账下回接着讨。"
                : "你倒在山道上，账本还揣在怀里，这笔账下回接着讨。";
        }

        return "这一趟还没走完，账本仍揣在怀里。";
    }
}
