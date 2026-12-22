using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Map;

namespace WenJianLu.Core.Run;

public enum RunPhase
{
    MapNavigation,
    InCombat,
    CombatReward,
    InEncounter,
    InInn,
    InMarket,
    Victory,
    Defeat
}

/// <summary>
/// Pure C# node-snapshot state for a single Roguelike run (adheres to Engineering Red Line #3:
/// persisted only between map nodes / before combat, never mid-turn action queues).
/// </summary>
public sealed class RunState
{
    public RunState(
        ulong masterSeed,
        string archetype,
        int act,
        int maxHp,
        int initialInsight,
        int insightThreshold,
        ActMap map,
        IReadOnlyList<CardDefinition> starterDeck,
        KungFuManager kungFu,
        UltimateSlotModule ultimate)
    {
        MasterSeed = masterSeed;
        Archetype = archetype;
        Act = act;
        MaxHp = maxHp;
        CurrentHp = maxHp;
        Insight = Math.Max(0, initialInsight);
        InsightThreshold = insightThreshold;
        Map = map;
        Deck = new List<CardDefinition>(starterDeck);
        KungFu = kungFu;
        Ultimate = ultimate;
    }

    public ulong MasterSeed { get; }
    public string Archetype { get; }
    public int Act { get; }
    public int MaxHp { get; internal set; }
    public int CurrentHp { get; internal set; }
    public int Silver { get; internal set; } = 40;
    public int Insight { get; internal set; }
    public int InsightThreshold { get; }
    public int CombatInsightPoints { get; internal set; }
    public List<CardDefinition> Deck { get; }
    public KungFuManager KungFu { get; }
    public UltimateSlotModule Ultimate { get; }
    public HashSet<string> StoryFlags { get; } = new(StringComparer.Ordinal);
    public ActMap Map { get; }
    public string? CurrentNodeId { get; internal set; }
    public List<string> VisitedNodeIds { get; } = new();
    public HashSet<string> CompletedEncounterIds { get; } = new(StringComparer.Ordinal);
    public RunPhase Phase { get; internal set; } = RunPhase.MapNavigation;
    public List<CardDefinition> PendingRewardCards { get; } = new();
    public EncounterDefinition? ActiveEncounter { get; internal set; }
    public string? LastEncounterResultText { get; internal set; }
    public List<CardDefinition> MarketCards { get; } = new();
    public int MarketCardPrice { get; internal set; } = 55;
    public int MarketRemoveCost { get; internal set; } = 60;
    public int PostCombatHeal { get; internal set; }
    public int InnHealPercent { get; internal set; } = 30;
    public string? OriginTokenId { get; internal set; }
    public bool IsAmbushCombat { get; internal set; }
}
