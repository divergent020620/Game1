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
        DeckUpgradedFlags = Enumerable.Repeat(false, Deck.Count).ToList();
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
    public List<bool> DeckUpgradedFlags { get; }
    public List<string> Potions { get; } = new();
    public int MaxPotionSlots { get; internal set; } = 2;
    public KungFuManager KungFu { get; }
    public UltimateSlotModule Ultimate { get; }
    public HashSet<string> StoryFlags { get; } = new(StringComparer.Ordinal);
    public ActMap Map { get; }
    public string? CurrentNodeId { get; internal set; }
    public List<string> VisitedNodeIds { get; } = new();
    public HashSet<string> CompletedEncounterIds { get; } = new(StringComparer.Ordinal);
    public RunPhase Phase { get; internal set; } = RunPhase.MapNavigation;
    public List<CardDefinition> PendingRewardCards { get; } = new();
    public int PendingRewardSilver { get; internal set; }
    public string? PendingRewardPotionId { get; internal set; }
    public bool RewardSilverClaimed { get; internal set; }
    public bool RewardPotionClaimed { get; internal set; }
    public bool RewardCardClaimed { get; internal set; }
    public EncounterDefinition? ActiveEncounter { get; internal set; }
    public string? LastEncounterResultText { get; internal set; }
    public List<CardDefinition> MarketCards { get; } = new();
    public string? MarketPotionId { get; internal set; }
    public int MarketCardPrice { get; internal set; } = 55;
    public int MarketRemoveCost { get; internal set; } = 60;
    public int MarketRemovalCount { get; internal set; }
    public int FreeMarketRefreshRemaining { get; internal set; }
    public bool InnActionUsed { get; internal set; }
    public int PostCombatHeal { get; internal set; }
    public int InnHealPercent { get; internal set; } = 30;
    public string? OriginTokenId { get; internal set; }
    public bool SubKungFuSlotUnlocked { get; internal set; } = true;
    public int MaxRespecTraits { get; internal set; } = 2;
    public bool UltimateSlotUnlocked { get; internal set; } = true;
    public bool UltimateStartReady { get; internal set; } = true;
    public int BreakthroughThresholdReductionPercent { get; internal set; }
    public bool InnMartialFusionUnlocked { get; internal set; } = true;
    public int FirstTurnExtraDraw { get; internal set; }
    public int StartingGrudge { get; internal set; }
    public bool IsAmbushCombat { get; internal set; }
    /// <summary>True when the run was started with the first-run "带上家伙事" borrowed-tools opener.</summary>
    public bool BorrowedToolsActive { get; set; }
    /// <summary>Forces the first Act 1 row-0 combat to face the gatekeeper (first-run borrowed-tools onboarding).</summary>
    public bool ForceOpeningGatekeeper { get; set; }

    public bool IsDeckCardUpgraded(int index)
        => index >= 0 && index < DeckUpgradedFlags.Count && DeckUpgradedFlags[index];

    internal void SyncDeckUpgradeFlags()
    {
        while (DeckUpgradedFlags.Count < Deck.Count) DeckUpgradedFlags.Add(false);
        while (DeckUpgradedFlags.Count > Deck.Count) DeckUpgradedFlags.RemoveAt(DeckUpgradedFlags.Count - 1);
    }
}
