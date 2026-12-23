using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Map;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Persistence;
using WenJianLu.Core.Rng;

namespace WenJianLu.Core.Run;

/// <summary>
/// Pure C# headless Act 1 run orchestrator:
/// Map navigation -> Combat (with 3-card reward) / Dual-State Encounter / Inn (Rest, Respec, Fusion) / Market -> Act 1 Boss Victory.
/// </summary>
public sealed class RunController
{
    private readonly CardCatalog _mergedCards;
    private readonly CardCatalog _qingChengCards;
    private readonly CardCatalog _commonerCards;
    private readonly EnemyCatalog _act1Enemies;
    private readonly KungFuCatalog _kungFus;
    private readonly EncounterCatalog _act1Encounters;

    private RngContext? _rng;
    private int _combatCounter;

    public RunController(
        CardCatalog mergedCards,
        CardCatalog qingChengCards,
        CardCatalog commonerCards,
        EnemyCatalog act1Enemies,
        KungFuCatalog kungFus,
        EncounterCatalog act1Encounters)
    {
        _mergedCards = mergedCards ?? throw new ArgumentNullException(nameof(mergedCards));
        _qingChengCards = qingChengCards ?? throw new ArgumentNullException(nameof(qingChengCards));
        _commonerCards = commonerCards ?? throw new ArgumentNullException(nameof(commonerCards));
        _act1Enemies = act1Enemies ?? throw new ArgumentNullException(nameof(act1Enemies));
        _kungFus = kungFus ?? throw new ArgumentNullException(nameof(kungFus));
        _act1Encounters = act1Encounters ?? throw new ArgumentNullException(nameof(act1Encounters));
    }

    public RunState State { get; private set; } = null!;

    public CombatEngine? ActiveCombat { get; private set; }

    public bool HasActiveRun => State is not null;

    public void StartNewRun(ulong masterSeed, string archetype = "QINGCHENG", int initialInsight = 0)
    {
        string normalized = string.Equals(archetype, "COMMONER", StringComparison.OrdinalIgnoreCase)
            ? "COMMONER"
            : "QINGCHENG";

        _rng = new RngContext(masterSeed);
        _combatCounter = 0;
        ActiveCombat = null;

        var map = InkScrollMapGenerator.GenerateAct1(_rng.MapRng, masterSeed);
        var activeCatalog = normalized == "COMMONER" ? _commonerCards : _qingChengCards;
        var starterDeck = activeCatalog.StarterDeckCardIds.Count > 0
            ? activeCatalog.StarterDeckCardIds.Select(id => _mergedCards.CardsById[id]).ToArray()
            : activeCatalog.CardsById.Values.Take(12).ToArray();

        var kf = new KungFuManager();
        var ult = new UltimateSlotModule();
        if (normalized == "COMMONER")
        {
            kf.EquipMain(_kungFus.KungfusById["kf_suanpan"]);
            kf.EquipSub(_kungFus.KungfusById["kf_jiaofu"]);
            ult.Equip(_mergedCards.CardsById["sj_zongqingsuan"]);
        }
        else
        {
            kf.EquipMain(_kungFus.KungfusById["kf_zixia"]);
            kf.EquipSub(_kungFus.KungfusById["kf_songtao"]);
            ult.Equip(_mergedCards.CardsById["qc_wanjian"]);
        }

        State = new RunState(
            masterSeed,
            normalized,
            act: 1,
            maxHp: 70,
            initialInsight: initialInsight,
            insightThreshold: InsightService.DefaultThreshold,
            map: map,
            starterDeck: starterDeck,
            kungFu: kf,
            ultimate: ult);
    }

    /// <summary>
    /// Starts an Act 1 run using cross-run <see cref="MetaSaveData"/>:
    /// applies Meridian modifiers (1–4 + 5–8 hooks) and builds the starting deck/kungfu/token
    /// from the validated 12-point loadout over <paramref name="starterCatalog"/>.
    /// </summary>
    public BuiltStartingLoadout StartNewRunWithMeta(
        ulong masterSeed,
        MetaSaveData meta,
        CardCatalog starterCatalog,
        string? archetypeOverride = null,
        int initialInsight = 0,
        int? budgetOverride = null,
        bool borrowTools = false)
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(starterCatalog);

        var modifiers = MeridianService.ComputeRunModifiers(meta);
        var built = LibraryLoadoutService.BuildStartingLoadout(
            meta,
            meta.ActiveLoadout,
            starterCatalog,
            _mergedCards,
            _kungFus,
            budgetOverride);

        string normalized = !string.IsNullOrWhiteSpace(archetypeOverride)
            ? (string.Equals(archetypeOverride, "COMMONER", StringComparison.OrdinalIgnoreCase) ? "COMMONER" : "QINGCHENG")
            : (string.Equals(built.OriginTokenId, LibraryLoadoutService.TokenRedContract, StringComparison.Ordinal) ? "COMMONER" : "QINGCHENG");

        _rng = new RngContext(masterSeed);
        _combatCounter = 0;
        ActiveCombat = null;

        var map = InkScrollMapGenerator.GenerateAct1(_rng.MapRng, masterSeed);
        var kf = new KungFuManager
        {
            BreakthroughThresholdReductionPercent = modifiers.BreakthroughThresholdReductionPercent,
            MaxRespecTraits = modifiers.MaxRespecTraits,
        };
        kf.EquipMain(built.MainKungFu);
        var ult = new UltimateSlotModule();

        State = new RunState(
            masterSeed,
            normalized,
            act: 1,
            maxHp: modifiers.BaseMaxHp,
            initialInsight: initialInsight,
            insightThreshold: InsightService.DefaultThreshold,
            map: map,
            starterDeck: built.StartingDeck,
            kungFu: kf,
            ultimate: ult)
        {
            Silver = 40 + modifiers.StartingSilverBonus,
            MaxPotionSlots = modifiers.PotionSlots,
            PostCombatHeal = modifiers.PostCombatHeal,
            InnHealPercent = modifiers.InnHealPercent,
            MarketCardPrice = Math.Max(10, 55 * (100 - modifiers.MarketDiscountPercent) / 100),
            MarketRemoveCost = Math.Max(15, 60 - modifiers.MarketRemoveDiscount),
            FreeMarketRefreshRemaining = modifiers.FreeMarketRefreshCount,
            OriginTokenId = built.OriginTokenId,
            SubKungFuSlotUnlocked = modifiers.SubKungFuSlotUnlocked,
            MaxRespecTraits = modifiers.MaxRespecTraits,
            UltimateSlotUnlocked = modifiers.UltimateSlotUnlocked,
            UltimateStartReady = modifiers.UltimateStartReady,
            BreakthroughThresholdReductionPercent = modifiers.BreakthroughThresholdReductionPercent,
            InnMartialFusionUnlocked = modifiers.InnMartialFusionUnlocked,
            FirstTurnExtraDraw = modifiers.FirstTurnExtraDraw,
            StartingGrudge = modifiers.StartingGrudge,
        };

        if (borrowTools)
        {
            ApplyBorrowedToolsOpening(meta);
        }

        return built;
    }

    /// <summary>
    /// First-run "带上家伙事" opener: swaps up to three still-present basic strikes for the
    /// commoner trio (敲门催债 / 扁担横扫 / 结清零头) without overwriting library loadout picks.
    /// </summary>
    private void ApplyBorrowedToolsOpening(MetaSaveData meta)
    {
        string[] loanerIds = ["sj_qiaomen", "sj_biandan", "sj_lingtou"];
        int loanerIndex = 0;
        for (int i = 0; i < State.Deck.Count && loanerIndex < loanerIds.Length; i++)
        {
            if (!string.Equals(State.Deck[i].Id, "base_strike", StringComparison.Ordinal))
            {
                continue;
            }

            if (!_mergedCards.CardsById.TryGetValue(loanerIds[loanerIndex], out var loaner))
            {
                continue;
            }

            State.Deck[i] = loaner;
            loanerIndex++;
        }

        State.BorrowedToolsActive = true;
        if (meta.NarrativeFlags is { CompletedRuns: 0 })
        {
            State.ForceOpeningGatekeeper = true;
        }
    }

    /// <summary>
    /// Captures a node-boundary <see cref="RunStateSnapshot"/> for <c>run_state.json</c>.
    /// Refuses mid-combat snapshots to uphold Engineering Red Line #3.
    /// </summary>
    public RunStateSnapshot CaptureNodeSnapshot()
    {
        EnsureRun();
        if (State.Phase == RunPhase.InCombat || ActiveCombat is not null)
        {
            throw new InvalidOperationException("Cannot capture run_state.json mid-combat; save only at map node boundaries.");
        }

        return new RunStateSnapshot
        {
            SaveVersion = RunStateSnapshot.CurrentSaveVersion,
            MasterSeed = State.MasterSeed.ToString(CultureInfo.InvariantCulture),
            Archetype = State.Archetype,
            Act = State.Act,
            Phase = State.Phase.ToString(),
            MaxHp = State.MaxHp,
            CurrentHp = State.CurrentHp,
            Silver = State.Silver,
            Insight = State.Insight,
            InsightThreshold = State.InsightThreshold,
            CombatInsightPoints = State.CombatInsightPoints,
            PostCombatHeal = State.PostCombatHeal,
            InnHealPercent = State.InnHealPercent,
            MarketCardPrice = State.MarketCardPrice,
            MarketRemoveCost = State.MarketRemoveCost,
            OriginTokenId = State.OriginTokenId,
            CurrentNodeId = State.CurrentNodeId,
            VisitedNodeIds = new List<string>(State.VisitedNodeIds),
            CompletedEncounterIds = State.CompletedEncounterIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            StoryFlags = State.StoryFlags.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            DeckCardIds = State.Deck.Select(c => c.Id).ToList(),
            DeckUpgradedFlags = new List<bool>(State.DeckUpgradedFlags),
            Potions = new List<string>(State.Potions),
            MaxPotionSlots = State.MaxPotionSlots,
            PendingRewardCardIds = State.PendingRewardCards.Select(c => c.Id).ToList(),
            PendingRewardSilver = State.PendingRewardSilver,
            PendingRewardPotionId = State.PendingRewardPotionId,
            RewardSilverClaimed = State.RewardSilverClaimed,
            RewardPotionClaimed = State.RewardPotionClaimed,
            RewardCardClaimed = State.RewardCardClaimed,
            MarketCardIds = State.MarketCards.Select(c => c.Id).ToList(),
            MarketPotionId = State.MarketPotionId,
            MarketRemovalCount = State.MarketRemovalCount,
            FreeMarketRefreshRemaining = State.FreeMarketRefreshRemaining,
            InnActionUsed = State.InnActionUsed,
            SubKungFuSlotUnlocked = State.SubKungFuSlotUnlocked,
            MaxRespecTraits = State.MaxRespecTraits,
            UltimateSlotUnlocked = State.UltimateSlotUnlocked,
            UltimateStartReady = State.UltimateStartReady,
            BreakthroughThresholdReductionPercent = State.BreakthroughThresholdReductionPercent,
            InnMartialFusionUnlocked = State.InnMartialFusionUnlocked,
            FirstTurnExtraDraw = State.FirstTurnExtraDraw,
            StartingGrudge = State.StartingGrudge,
            ActiveEncounterId = State.ActiveEncounter?.Id,
            LastEncounterResultText = State.LastEncounterResultText,
            IsAmbushCombat = State.IsAmbushCombat,
            BorrowedToolsActive = State.BorrowedToolsActive,
            ForceOpeningGatekeeper = State.ForceOpeningGatekeeper,
            MainKungFu = State.KungFu.MainSlot is { } main
                ? new KungFuSlotDto { Id = main.Definition.Id, Level = main.Level, BreakthroughProgress = main.BreakthroughProgress }
                : null,
            SubKungFu = State.KungFu.SubSlot is { } sub
                ? new KungFuSlotDto { Id = sub.Definition.Id, Level = sub.Level, BreakthroughProgress = sub.BreakthroughProgress }
                : null,
            PermanentTraitIds = State.KungFu.PermanentTraitIds.ToList(),
            UltimateCardId = State.Ultimate.SlottedUltimate?.Id,
            CombatCounter = _combatCounter,
            MapRngState = RngStateDto.FromTuple(_rng!.MapRng.GetState()),
            DeckRngState = RngStateDto.FromTuple(_rng!.DeckRng.GetState()),
            AiRngState = RngStateDto.FromTuple(_rng!.AiRng.GetState()),
        };
    }

    /// <summary>Restores this controller from a persisted <see cref="RunStateSnapshot"/> with bit-identical RNG state.</summary>
    public void RestoreFromSnapshot(RunStateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (!ulong.TryParse(snapshot.MasterSeed, NumberStyles.None, CultureInfo.InvariantCulture, out ulong masterSeed))
        {
            throw new InvalidDataException($"Invalid masterSeed '{snapshot.MasterSeed}'.");
        }

        if (!Enum.TryParse<RunPhase>(snapshot.Phase, ignoreCase: true, out var phase) || phase == RunPhase.InCombat)
        {
            throw new InvalidDataException($"Invalid node snapshot phase '{snapshot.Phase}'.");
        }

        var mapGenRng = new RngContext(masterSeed);
        var map = InkScrollMapGenerator.GenerateAct1(mapGenRng.MapRng, masterSeed);

        var restoredRng = new RngContext(masterSeed);
        var mapState = snapshot.MapRngState.ToTuple();
        var deckState = snapshot.DeckRngState.ToTuple();
        var aiState = snapshot.AiRngState.ToTuple();
        restoredRng.MapRng.RestoreState(mapState.S0, mapState.S1, mapState.S2, mapState.S3);
        restoredRng.DeckRng.RestoreState(deckState.S0, deckState.S1, deckState.S2, deckState.S3);
        restoredRng.AiRng.RestoreState(aiState.S0, aiState.S1, aiState.S2, aiState.S3);

        var deck = snapshot.DeckCardIds.Select(id => _mergedCards.CardsById[id]).ToArray();

        var kf = new KungFuManager
        {
            BreakthroughThresholdReductionPercent = snapshot.BreakthroughThresholdReductionPercent,
            MaxRespecTraits = snapshot.MaxRespecTraits,
        };
        if (snapshot.MainKungFu is not null)
        {
            kf.EquipMain(_kungFus.KungfusById[snapshot.MainKungFu.Id], snapshot.MainKungFu.Level, snapshot.MainKungFu.BreakthroughProgress);
        }

        if (snapshot.SubKungFu is not null)
        {
            kf.EquipSub(_kungFus.KungfusById[snapshot.SubKungFu.Id], snapshot.SubKungFu.Level, snapshot.SubKungFu.BreakthroughProgress);
        }

        foreach (string traitId in snapshot.PermanentTraitIds)
        {
            var matchingKf = _kungFus.Kungfus.FirstOrDefault(k => string.Equals(k.RespecInheritance.TraitId, traitId, StringComparison.Ordinal));
            if (matchingKf is not null)
            {
                kf.AddPermanentTrait(matchingKf.RespecInheritance);
            }
        }

        var ult = new UltimateSlotModule();
        if (!string.IsNullOrWhiteSpace(snapshot.UltimateCardId))
        {
            ult.Equip(_mergedCards.CardsById[snapshot.UltimateCardId]);
        }

        var state = new RunState(
            masterSeed,
            snapshot.Archetype,
            snapshot.Act,
            snapshot.MaxHp,
            snapshot.Insight,
            snapshot.InsightThreshold,
            map,
            deck,
            kf,
            ult)
        {
            CurrentHp = snapshot.CurrentHp,
            Silver = snapshot.Silver,
            CombatInsightPoints = snapshot.CombatInsightPoints,
            PostCombatHeal = snapshot.PostCombatHeal,
            InnHealPercent = snapshot.InnHealPercent,
            MarketCardPrice = snapshot.MarketCardPrice,
            MarketRemoveCost = snapshot.MarketRemoveCost,
            MarketRemovalCount = snapshot.MarketRemovalCount,
            MarketPotionId = snapshot.MarketPotionId,
            FreeMarketRefreshRemaining = snapshot.FreeMarketRefreshRemaining,
            InnActionUsed = snapshot.InnActionUsed,
            MaxPotionSlots = Math.Max(1, snapshot.MaxPotionSlots),
            PendingRewardSilver = snapshot.PendingRewardSilver,
            PendingRewardPotionId = snapshot.PendingRewardPotionId,
            RewardSilverClaimed = snapshot.RewardSilverClaimed,
            RewardPotionClaimed = snapshot.RewardPotionClaimed,
            RewardCardClaimed = snapshot.RewardCardClaimed,
            SubKungFuSlotUnlocked = snapshot.SubKungFuSlotUnlocked,
            MaxRespecTraits = snapshot.MaxRespecTraits,
            UltimateSlotUnlocked = snapshot.UltimateSlotUnlocked,
            UltimateStartReady = snapshot.UltimateStartReady,
            BreakthroughThresholdReductionPercent = snapshot.BreakthroughThresholdReductionPercent,
            InnMartialFusionUnlocked = snapshot.InnMartialFusionUnlocked,
            FirstTurnExtraDraw = snapshot.FirstTurnExtraDraw,
            StartingGrudge = snapshot.StartingGrudge,
            OriginTokenId = snapshot.OriginTokenId,
            CurrentNodeId = snapshot.CurrentNodeId,
            Phase = phase,
            ActiveEncounter = !string.IsNullOrWhiteSpace(snapshot.ActiveEncounterId)
                ? _act1Encounters.EncountersById[snapshot.ActiveEncounterId]
                : null,
            LastEncounterResultText = snapshot.LastEncounterResultText,
            IsAmbushCombat = snapshot.IsAmbushCombat,
            BorrowedToolsActive = snapshot.BorrowedToolsActive,
            ForceOpeningGatekeeper = snapshot.ForceOpeningGatekeeper,
        };

        state.VisitedNodeIds.AddRange(snapshot.VisitedNodeIds);
        state.DeckUpgradedFlags.Clear();
        if (snapshot.DeckUpgradedFlags is { Count: > 0 })
        {
            state.DeckUpgradedFlags.AddRange(snapshot.DeckUpgradedFlags);
        }
        state.SyncDeckUpgradeFlags();
        if (snapshot.Potions is { Count: > 0 })
        {
            state.Potions.AddRange(snapshot.Potions);
        }
        foreach (string encId in snapshot.CompletedEncounterIds) state.CompletedEncounterIds.Add(encId);
        foreach (string flag in snapshot.StoryFlags) state.StoryFlags.Add(flag);
        foreach (string cardId in snapshot.PendingRewardCardIds) state.PendingRewardCards.Add(_mergedCards.CardsById[cardId]);
        foreach (string cardId in snapshot.MarketCardIds) state.MarketCards.Add(_mergedCards.CardsById[cardId]);

        _rng = restoredRng;
        _combatCounter = snapshot.CombatCounter;
        ActiveCombat = null;
        State = state;
    }

    public IReadOnlyList<string> GetSelectableNodeIds()
    {
        EnsureRun();
        if (State.Phase != RunPhase.MapNavigation) return Array.Empty<string>();
        if (State.CurrentNodeId is null)
        {
            return State.Map.GetStartNodes().Select(n => n.NodeId).ToArray();
        }
        return State.Map.GetNode(State.CurrentNodeId).NextNodeIds;
    }

    public bool SelectMapNode(string nodeId)
    {
        EnsureRun();
        if (State.Phase != RunPhase.MapNavigation) return false;
        var selectable = GetSelectableNodeIds();
        if (!selectable.Contains(nodeId, StringComparer.Ordinal)) return false;

        var node = State.Map.GetNode(nodeId);
        State.CurrentNodeId = node.NodeId;
        State.VisitedNodeIds.Add(node.NodeId);
        State.IsAmbushCombat = false;

        switch (node.NodeType)
        {
            case MapNodeType.Combat:
                StartCombatForNode(PickNormalEnemies(node.Row), isEliteOrBoss: false);
                break;
            case MapNodeType.Elite:
                StartCombatForNode(PickEliteEnemies(), isEliteOrBoss: true);
                break;
            case MapNodeType.Boss:
                var bossDef = _act1Enemies.EnemiesById[node.BossId ?? State.Map.BossId];
                StartCombatForNode([bossDef], isEliteOrBoss: true);
                break;
            case MapNodeType.Encounter:
                EnterEncounter(node);
                break;
            case MapNodeType.Inn:
                State.InnActionUsed = false;
                State.Phase = RunPhase.InInn;
                break;
            case MapNodeType.Market:
                EnterMarket();
                break;
        }
        return true;
    }

    public bool SyncCombatOutcome()
    {
        EnsureRun();
        if (State.Phase != RunPhase.InCombat || ActiveCombat is null) return false;
        var snap = ActiveCombat.GetSnapshot();
        if (snap.Outcome == CombatOutcome.Ongoing) return false;

        State.CurrentHp = Math.Clamp(snap.Player.Hp, 0, State.MaxHp);
        State.Insight = snap.Player.Insight;
        ActiveCombat = null;

        if (snap.Outcome == CombatOutcome.Defeat)
        {
            State.Phase = RunPhase.Defeat;
            return true;
        }

        var currentNode = State.CurrentNodeId is not null ? State.Map.GetNode(State.CurrentNodeId) : null;
        if (!State.IsAmbushCombat && currentNode?.NodeType == MapNodeType.Boss)
        {
            State.Silver += 100;
            State.Phase = RunPhase.Victory;
            return true;
        }

        int silverGain = State.IsAmbushCombat ? 20 : currentNode?.NodeType == MapNodeType.Elite ? 45 : 25;
        State.PendingRewardSilver = silverGain;
        State.RewardSilverClaimed = false;
        State.RewardPotionClaimed = false;
        State.RewardCardClaimed = false;
        State.PendingRewardPotionId = _rng!.MapRng.NextInt(100) < 45
            ? PotionCatalog.AllPotions[_rng.MapRng.NextInt(PotionCatalog.AllPotions.Count)].Id
            : null;
        if (State.PostCombatHeal > 0)
        {
            State.CurrentHp = Math.Min(State.MaxHp, State.CurrentHp + State.PostCombatHeal);
        }
        State.IsAmbushCombat = false;
        PopulateRewardCards(3);
        State.Phase = RunPhase.CombatReward;
        return true;
    }

    public bool ClaimRewardSilver()
    {
        EnsureRun();
        if (State.Phase != RunPhase.CombatReward || State.RewardSilverClaimed || State.PendingRewardSilver <= 0)
            return false;
        State.Silver += State.PendingRewardSilver;
        State.RewardSilverClaimed = true;
        return true;
    }

    public bool ClaimRewardPotion()
    {
        EnsureRun();
        if (State.Phase != RunPhase.CombatReward || State.RewardPotionClaimed || string.IsNullOrWhiteSpace(State.PendingRewardPotionId))
            return false;
        if (State.Potions.Count >= State.MaxPotionSlots)
            return false;
        State.Potions.Add(State.PendingRewardPotionId);
        State.RewardPotionClaimed = true;
        return true;
    }

    public bool ChooseCardReward(int index)
    {
        EnsureRun();
        if (State.Phase != RunPhase.CombatReward) return false;
        if (index < 0 || index >= State.PendingRewardCards.Count) return false;
        if (!State.RewardSilverClaimed && State.PendingRewardSilver > 0)
        {
            State.Silver += State.PendingRewardSilver;
            State.RewardSilverClaimed = true;
        }
        State.Deck.Add(State.PendingRewardCards[index]);
        State.DeckUpgradedFlags.Add(false);
        State.PendingRewardCards.Clear();
        State.RewardCardClaimed = true;
        State.Phase = RunPhase.MapNavigation;
        return true;
    }

    public bool SkipCardReward()
    {
        EnsureRun();
        if (State.Phase != RunPhase.CombatReward) return false;
        if (!State.RewardSilverClaimed && State.PendingRewardSilver > 0)
        {
            State.Silver += State.PendingRewardSilver;
            State.RewardSilverClaimed = true;
        }
        State.PendingRewardCards.Clear();
        State.RewardCardClaimed = true;
        State.Phase = RunPhase.MapNavigation;
        return true;
    }

    public bool LeaveCombatReward() => SkipCardReward();

    public bool UsePotion(int slotIndex, int? targetEnemyIndex = null)
    {
        EnsureRun();
        if (slotIndex < 0 || slotIndex >= State.Potions.Count) return false;
        string potionId = State.Potions[slotIndex];
        if (!PotionCatalog.TryGet(potionId, out var potion) || potion is null) return false;

        if (State.Phase == RunPhase.InCombat && ActiveCombat is not null)
        {
            var res = ActiveCombat.UsePotion(potionId, targetEnemyIndex);
            if (!res.Accepted) return false;
            State.Potions.RemoveAt(slotIndex);
            if (ActiveCombat.GetSnapshot().Outcome != CombatOutcome.Ongoing)
            {
                SyncCombatOutcome();
            }
            return true;
        }

        if (potion.CombatOnly) return false;
        if (potion.Id == PotionCatalog.IdJinChuang)
        {
            State.CurrentHp = Math.Min(State.MaxHp, State.CurrentHp + 15);
            State.Potions.RemoveAt(slotIndex);
            return true;
        }

        return false;
    }

    public bool DiscardPotion(int slotIndex)
    {
        EnsureRun();
        if (slotIndex < 0 || slotIndex >= State.Potions.Count) return false;
        State.Potions.RemoveAt(slotIndex);
        return true;
    }

    public EncounterResolutionResult ResolveEncounterOption(string optionId)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InEncounter || State.ActiveEncounter is null)
            throw new InvalidOperationException("No active encounter.");

        var option = State.ActiveEncounter.Options.FirstOrDefault(o => string.Equals(o.Id, optionId, StringComparison.Ordinal))
            ?? throw new ArgumentException($"Unknown option '{optionId}'.", nameof(optionId));

        var result = EncounterResolver.ApplyOption(option, State, _mergedCards, _kungFus, _rng!.MapRng);
        State.CompletedEncounterIds.Add(State.ActiveEncounter.Id);
        State.ActiveEncounter = null;

        if (!string.IsNullOrWhiteSpace(result.AmbushEnemyId)
            && _act1Enemies.EnemiesById.TryGetValue(result.AmbushEnemyId!, out var ambushEnemy))
        {
            State.IsAmbushCombat = true;
            StartCombatForNode([ambushEnemy], isEliteOrBoss: true);
        }
        else
        {
            State.Phase = RunPhase.MapNavigation;
        }

        return result;
    }

    public int InnRest()
    {
        EnsureRun();
        if (State.Phase != RunPhase.InInn) return 0;
        int heal = Math.Max(1, State.MaxHp * State.InnHealPercent / 100);
        int before = State.CurrentHp;
        State.CurrentHp = Math.Min(State.MaxHp, State.CurrentHp + heal);
        State.InnActionUsed = true;
        return State.CurrentHp - before;
    }

    /// <summary>StS2 campfire forge equivalent: upgrades one non-upgraded card in the player's deck (+).</summary>
    public bool InnUpgradeCard(int deckIndex)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InInn) return false;
        State.SyncDeckUpgradeFlags();
        if (deckIndex < 0 || deckIndex >= State.Deck.Count) return false;
        if (State.Deck[deckIndex].IsPollution || State.DeckUpgradedFlags[deckIndex]) return false;
        State.DeckUpgradedFlags[deckIndex] = true;
        State.InnActionUsed = true;
        return true;
    }

    public RespecResult InnRespecKungFu(bool isSubSlot)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InInn)
            throw new InvalidOperationException("Respec is only available at an Inn.");
        State.KungFu.MaxRespecTraits = State.MaxRespecTraits;
        int insight = State.Insight;
        var res = State.KungFu.RespecKungFu(isSubSlot, ref insight);
        State.Insight = insight;
        return res;
    }

    public FusionResult InnFuseMartial(string commonerCardId, string eldritchUltimateId, string? customName = null)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InInn)
            throw new InvalidOperationException("Martial fusion is only available at an Inn.");
        if (!State.InnMartialFusionUnlocked)
            throw new InvalidOperationException("Martial fusion requires unlocking Dai Meridian Tier 3.");
        var commoner = _mergedCards.CardsById[commonerCardId];
        var eldritch = _mergedCards.CardsById[eldritchUltimateId];
        var res = MartialFusionService.Fuse(commoner, eldritch, customName);
        State.Ultimate.Equip(res.FusedUltimate);
        return res;
    }

    public bool LeaveInn()
    {
        EnsureRun();
        if (State.Phase != RunPhase.InInn) return false;
        State.Phase = RunPhase.MapNavigation;
        return true;
    }

    public bool BuyMarketCard(int index)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InMarket) return false;
        if (index < 0 || index >= State.MarketCards.Count) return false;
        if (State.Silver < State.MarketCardPrice) return false;

        State.Silver -= State.MarketCardPrice;
        State.Deck.Add(State.MarketCards[index]);
        State.DeckUpgradedFlags.Add(false);
        State.MarketCards.RemoveAt(index);
        return true;
    }

    public bool BuyMarketPotion()
    {
        EnsureRun();
        if (State.Phase != RunPhase.InMarket || string.IsNullOrWhiteSpace(State.MarketPotionId)) return false;
        if (State.Potions.Count >= State.MaxPotionSlots) return false;
        if (!PotionCatalog.TryGet(State.MarketPotionId, out var potion) || potion is null) return false;
        if (State.Silver < potion.Price) return false;

        State.Silver -= potion.Price;
        State.Potions.Add(potion.Id);
        State.MarketPotionId = null;
        return true;
    }

    public bool RefreshMarket()
    {
        EnsureRun();
        if (State.Phase != RunPhase.InMarket || State.FreeMarketRefreshRemaining <= 0) return false;
        State.FreeMarketRefreshRemaining--;
        PopulateMarketStock();
        return true;
    }

    public bool RemoveMarketCard(int deckIndex)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InMarket) return false;
        State.SyncDeckUpgradeFlags();
        if (State.Deck.Count <= 5 || deckIndex < 0 || deckIndex >= State.Deck.Count) return false;
        if (State.Silver < State.MarketRemoveCost) return false;

        State.Silver -= State.MarketRemoveCost;
        State.Deck.RemoveAt(deckIndex);
        State.DeckUpgradedFlags.RemoveAt(deckIndex);
        State.MarketRemovalCount++;
        State.MarketRemoveCost += 25;
        return true;
    }

    public bool LeaveMarket()
    {
        EnsureRun();
        if (State.Phase != RunPhase.InMarket) return false;
        State.MarketCards.Clear();
        State.Phase = RunPhase.MapNavigation;
        return true;
    }

    /// <summary>Explicit developer-debug command for adjusting coins or insight outside combat.</summary>
    public void ApplyDebugAdjustments(int silverDelta = 0, int insightDelta = 0)
    {
        EnsureRun();
        if (silverDelta != 0)
        {
            State.Silver = Math.Max(0, State.Silver + silverDelta);
        }
        if (insightDelta != 0)
        {
            State.Insight = Math.Clamp(State.Insight + insightDelta, 0, 100);
        }
    }

    /// <summary>Runs the deterministic combat bot on <see cref="ActiveCombat"/> until Victory/Defeat and syncs outcome.</summary>
    public CombatOutcome RunAutomatedBotCombat(int maxTurns = 50, int maxPlaysPerTurn = 32)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InCombat || ActiveCombat is null)
            throw new InvalidOperationException("Not in combat.");

        var engine = ActiveCombat;
        int turns = 0;
        while (turns < maxTurns && engine.GetSnapshot().Outcome == CombatOutcome.Ongoing)
        {
            int plays = 0;
            while (plays < maxPlaysPerTurn && engine.GetSnapshot().Outcome == CombatOutcome.Ongoing && engine.GetSnapshot().Phase == CombatPhase.PlayerTurn)
            {
                var snap = engine.GetSnapshot();
                int? targetIdx = PickLowestHpEnemy(snap);

                if (snap.Player.LedgerGrudge >= 1
                    && (snap.Hand.Any(c => c.Definition.IsPollution)
                        || snap.Enemies.Any(e => e.Hp > 0 && e.ActiveAuraId == BossAiController.AuraBalanceBooks && e.AuraSuspendedTurns == 0)
                        || snap.Player.LedgerGrudge >= snap.Player.LedgerMaxGrudge))
                {
                    if (engine.AuditLedger().Accepted) { plays++; continue; }
                }

                if (snap.UltimateSlot is { IsReady: true } ultSnap && snap.Player.CurrentQi >= ultSnap.Cost)
                {
                    int? ultTarget = ultSnap.RequiresEnemyTarget ? targetIdx : null;
                    if (!ultSnap.RequiresEnemyTarget || ultTarget.HasValue)
                    {
                        if (engine.CastUltimate(ultTarget).Accepted) { plays++; continue; }
                    }
                }

                var chosen = PickBestCard(engine, snap, targetIdx);
                if (chosen is null) break;
                var view = engine.GetEffectiveCardView(chosen);
                int? cardTarget = view.RequiresEnemyTarget ? targetIdx : null;
                if (!engine.PlayCard(chosen.InstanceId, cardTarget).Accepted) break;
                plays++;
            }

            if (engine.GetSnapshot().Outcome != CombatOutcome.Ongoing) break;
            if (!engine.EndPlayerTurn().Accepted) break;
            turns++;
        }

        var outcome = engine.GetSnapshot().Outcome;
        if (outcome != CombatOutcome.Ongoing)
        {
            SyncCombatOutcome();
        }
        return outcome;
    }

    public string ComputeRunHash()
    {
        EnsureRun();
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(State.MasterSeed);
            writer.Write(State.Archetype);
            writer.Write(State.Act);
            writer.Write((int)State.Phase);
            writer.Write(State.MaxHp);
            writer.Write(State.CurrentHp);
            writer.Write(State.Silver);
            writer.Write(State.Insight);
            writer.Write(State.CombatInsightPoints);
            writer.Write(State.CurrentNodeId ?? string.Empty);
            writer.Write(State.Map.ComputeMapHash());
            writer.Write(State.Deck.Count);
            State.SyncDeckUpgradeFlags();
            for (int i = 0; i < State.Deck.Count; i++)
            {
                writer.Write(State.Deck[i].Id);
                writer.Write(State.DeckUpgradedFlags[i]);
            }
            writer.Write(State.Potions.Count);
            foreach (var p in State.Potions) writer.Write(p);
            writer.Write(State.StoryFlags.Count);
            foreach (var f in State.StoryFlags.OrderBy(x => x, StringComparer.Ordinal)) writer.Write(f);
            writer.Write(State.VisitedNodeIds.Count);
            foreach (var v in State.VisitedNodeIds) writer.Write(v);
        }
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    private void StartCombatForNode(IReadOnlyList<EnemyDefinition> enemies, bool isEliteOrBoss)
    {
        State.SyncDeckUpgradeFlags();
        _combatCounter++;
        ulong combatSeed = unchecked(State.MasterSeed + (ulong)_combatCounter * 0x9E3779B97F4A7C15UL);
        var engine = new CombatEngine();
        var options = new CombatStartOptions(
            FirstTurnExtraDraw: State.FirstTurnExtraDraw,
            StartingGrudge: State.StartingGrudge,
            UltimateStartReady: State.UltimateStartReady,
            BreakthroughThresholdReductionPercent: State.BreakthroughThresholdReductionPercent,
            OriginTokenId: State.OriginTokenId,
            LedgerExtraPostureBreak: State.StoryFlags.Contains("LEDGER_EXTRA_POSTURE_BREAK"),
            DeckUpgradedFlags: State.DeckUpgradedFlags.ToArray(),
            EnableWhisperInsightPressure: true);

        var res = engine.StartCombat(
            combatSeed,
            State.Deck,
            enemies,
            playerMaxHp: State.MaxHp,
            baseQiPerTurn: 3,
            cardsPerTurn: 5,
            initialInsight: State.Insight,
            insightThreshold: State.InsightThreshold,
            cardCatalog: _mergedCards,
            enemyCatalog: _act1Enemies,
            kungFuManager: State.KungFu,
            ultimateSlot: State.UltimateSlotUnlocked ? State.Ultimate : null,
            isEliteOrBossEncounter: isEliteOrBoss,
            initialHp: State.CurrentHp,
            startOptions: options);

        if (!res.Accepted)
            throw new InvalidOperationException($"Failed to start node combat: {res.RejectionReason}");

        ActiveCombat = engine;
        State.Phase = RunPhase.InCombat;
    }

    private IReadOnlyList<EnemyDefinition> PickNormalEnemies(int row)
    {
        // First-run borrowed-tools onboarding: the very first row-0 fight is always the gatekeeper.
        if (State.ForceOpeningGatekeeper && _combatCounter == 0 && row == 0)
        {
            State.ForceOpeningGatekeeper = false;
            return [_act1Enemies.EnemiesById["enemy_02_gatekeeper"]];
        }

        // Tiered Act 1 normal pool: rows 0..2 use introductory 3-enemy pool to prevent zero-meta walling.
        int maxRoll = row <= 2 ? 3 : 5;
        int roll = _rng!.MapRng.NextInt(maxRoll);
        return roll switch
        {
            0 => [_act1Enemies.EnemiesById["enemy_01_sword_boy"]],
            1 => [_act1Enemies.EnemiesById["enemy_02_gatekeeper"]],
            2 => [_act1Enemies.EnemiesById["enemy_03_sweeper"]],
            3 => [_act1Enemies.EnemiesById["enemy_04_wooden_puppet"]],
            _ => [_act1Enemies.EnemiesById["enemy_05_scribe_left"], _act1Enemies.EnemiesById["enemy_05_scribe_right"]],
        };
    }

    private IReadOnlyList<EnemyDefinition> PickEliteEnemies()
    {
        return _rng!.MapRng.NextInt(2) == 0
            ? [_act1Enemies.EnemiesById["enemy_06_discipline_elder"]]
            : [_act1Enemies.EnemiesById["enemy_07_alchemy_nun"]];
    }

    private void EnterEncounter(MapNode node)
    {
        EncounterDefinition chosen;
        if (string.Equals(node.SpecialTag, InkScrollMapGenerator.LaoWangHammerTag, StringComparison.Ordinal)
            && _act1Encounters.EncountersById.TryGetValue("enc_02_collapsed_shed", out var laoWangEnc))
        {
            chosen = laoWangEnc;
        }
        else
        {
            var pool = _act1Encounters.EncountersById.Values
                .Where(e => !State.CompletedEncounterIds.Contains(e.Id) && e.SpecialTag != InkScrollMapGenerator.LaoWangHammerTag)
                .OrderBy(e => e.Id, StringComparer.Ordinal)
                .ToArray();
            if (pool.Length == 0)
            {
                pool = _act1Encounters.EncountersById.Values.OrderBy(e => e.Id, StringComparer.Ordinal).ToArray();
            }
            chosen = pool[_rng!.MapRng.NextInt(pool.Length)];
        }

        State.ActiveEncounter = chosen;
        State.Phase = RunPhase.InEncounter;
    }

    private void EnterMarket()
    {
        PopulateMarketStock();
        State.Phase = RunPhase.InMarket;
    }

    private void PopulateMarketStock()
    {
        State.MarketCards.Clear();
        var pool = GetArchetypeCardPool();
        if (pool.Length == 0) return;

        var chosen = PickDistinctCards(pool, Math.Min(3, pool.Length));
        State.MarketCards.AddRange(chosen);
        State.MarketPotionId = PotionCatalog.AllPotions[_rng!.MapRng.NextInt(PotionCatalog.AllPotions.Count)].Id;
    }

    private void PopulateRewardCards(int count)
    {
        State.PendingRewardCards.Clear();
        var pool = GetArchetypeCardPool();
        if (pool.Length == 0 || count <= 0) return;

        int target = Math.Min(count, pool.Length);
        var selected = new List<CardDefinition>(target);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);

        // First combat reward guarantees at least 1 OPENER and 1 CHAINER so zero-meta runs experience 3-stage combos early.
        if (State.VisitedNodeIds.Count <= 2 && count >= 3)
        {
            var openers = pool.Where(c => string.Equals(c.ComboRole, "OPENER", StringComparison.OrdinalIgnoreCase)).ToArray();
            var chainers = pool.Where(c => string.Equals(c.ComboRole, "CHAINER", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (openers.Length > 0)
            {
                var opener = openers[_rng!.MapRng.NextInt(openers.Length)];
                if (usedIds.Add(opener.Id)) selected.Add(opener);
            }

            if (chainers.Length > 0)
            {
                var availableChainers = chainers.Where(c => !usedIds.Contains(c.Id)).ToArray();
                if (availableChainers.Length > 0)
                {
                    var chainer = availableChainers[_rng!.MapRng.NextInt(availableChainers.Length)];
                    if (usedIds.Add(chainer.Id)) selected.Add(chainer);
                }
            }
        }

        while (selected.Count < target)
        {
            var candidate = pool[_rng!.MapRng.NextInt(pool.Length)];
            if (!usedIds.Add(candidate.Id)) continue;
            selected.Add(candidate);
        }

        State.PendingRewardCards.AddRange(selected);
    }

    private List<CardDefinition> PickDistinctCards(CardDefinition[] pool, int count)
    {
        var selected = new List<CardDefinition>(count);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        while (selected.Count < count)
        {
            var candidate = pool[_rng!.MapRng.NextInt(pool.Length)];
            if (!usedIds.Add(candidate.Id)) continue;
            selected.Add(candidate);
        }
        return selected;
    }

    private CardDefinition[] GetArchetypeCardPool()
    {
        var catalog = State.Archetype == "COMMONER" ? _commonerCards : _qingChengCards;
        return catalog.CardsById.Values
            .Where(c => !c.CanSlotAsUltimate && !c.IsPollution)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private static int? PickLowestHpEnemy(CombatSnapshot snap)
    {
        int best = -1;
        int minHp = int.MaxValue;
        for (int i = 0; i < snap.Enemies.Count; i++)
        {
            if (snap.Enemies[i].Hp > 0 && snap.Enemies[i].Hp < minHp)
            {
                minHp = snap.Enemies[i].Hp;
                best = i;
            }
        }
        return best >= 0 ? best : null;
    }

    private static CardInstanceSnapshot? PickBestCard(CombatEngine engine, CombatSnapshot snap, int? targetIdx)
    {
        CardInstanceSnapshot? best = null;
        int bestScore = int.MinValue;
        foreach (var card in snap.Hand)
        {
            var view = engine.GetEffectiveCardView(card);
            if (view.Unplayable || view.Cost > snap.Player.CurrentQi) continue;
            if (view.RequiresEnemyTarget && targetIdx is null) continue;

            int score = 0;
            if (string.Equals(view.CardType, "POWER", StringComparison.OrdinalIgnoreCase)) score += 90;
            if (view.ComboHighlightFinisher) score += 85;
            else if (view.ComboHighlightChainer) score += 75;
            else if (view.ComboHighlightOpener) score += 70;
            if (view.Cost == 0) score += 30;
            if (string.Equals(view.CardType, "ATTACK", StringComparison.OrdinalIgnoreCase)) score += 20;
            else if (string.Equals(view.CardType, "PARRY", StringComparison.OrdinalIgnoreCase)) score += 15;
            else if (string.Equals(view.CardType, "SKILL", StringComparison.OrdinalIgnoreCase)) score += 10;

            if (score > bestScore)
            {
                bestScore = score;
                best = card;
            }
        }
        return best;
    }

    private void EnsureRun()
    {
        if (State is null) throw new InvalidOperationException("Run has not started.");
    }
}
