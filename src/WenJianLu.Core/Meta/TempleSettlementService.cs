using WenJianLu.Core.Run;

namespace WenJianLu.Core.Meta;

public sealed record TempleSettlementReport(
    RunPhase Outcome,
    int VisitedNodes,
    int FinalInsight,
    int CombatInsightGained,
    int MartialScrollsGained,
    int HighInsightBonusScrolls,
    IReadOnlyList<string> NewlySeenCardIds,
    IReadOnlyList<string> NewlySeenKungFuIds);

/// <summary>
/// 破庙败退 / 胜利结算服务：按推进节点数、结局与窥真值发放「实战感悟」与「武学残卷」，
/// 并将本局见过的卡牌与内功记入藏经阁图鉴。
/// </summary>
public static class TempleSettlementService
{
    public const int HighInsightThreshold = 60;

    public static TempleSettlementReport SettleRun(MetaSaveData meta, RunState runState)
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(runState);

        bool isVictory = runState.Phase == RunPhase.Victory;
        int visited = Math.Max(0, runState.VisitedNodeIds.Count);

        int combatInsightGain = visited * 12 + (isVictory ? 60 : 15) + Math.Max(0, runState.CombatInsightPoints);
        int baseScrolls = Math.Max(2, visited / 2 + (isVictory ? 8 : 2));
        int highInsightBonus = runState.Insight >= HighInsightThreshold
            ? (isVictory ? 6 : 3)
            : 0;
        int totalScrolls = baseScrolls + highInsightBonus;

        meta.Currencies.CombatInsight += combatInsightGain;
        meta.Currencies.MartialScrolls += totalScrolls;

        meta.NarrativeFlags.CompletedRuns++;
        if (isVictory)
        {
            meta.NarrativeFlags.Victories++;
        }

        if (runState.Act > meta.NarrativeFlags.HighestActReached)
        {
            meta.NarrativeFlags.HighestActReached = runState.Act;
        }

        foreach (string flag in runState.StoryFlags)
        {
            meta.NarrativeFlags.StoryFlags.Add(flag);
        }

        var newlySeenCards = new List<string>();
        foreach (var card in runState.Deck)
        {
            if (card.IsPollution) continue;
            if (meta.Codex.SeenCardIds.Add(card.Id))
            {
                newlySeenCards.Add(card.Id);
            }
        }

        var newlySeenKungFus = new List<string>();
        if (runState.KungFu.MainSlot is not null)
        {
            string mainId = runState.KungFu.MainSlot.Definition.Id;
            if (meta.Codex.SeenKungFuIds.Add(mainId))
            {
                newlySeenKungFus.Add(mainId);
            }
        }

        if (runState.KungFu.SubSlot is not null)
        {
            string subId = runState.KungFu.SubSlot.Definition.Id;
            if (meta.Codex.SeenKungFuIds.Add(subId))
            {
                newlySeenKungFus.Add(subId);
            }
        }

        return new TempleSettlementReport(
            Outcome: runState.Phase,
            VisitedNodes: visited,
            FinalInsight: runState.Insight,
            CombatInsightGained: combatInsightGain,
            MartialScrollsGained: totalScrolls,
            HighInsightBonusScrolls: highInsightBonus,
            NewlySeenCardIds: newlySeenCards,
            NewlySeenKungFuIds: newlySeenKungFus);
    }
}
