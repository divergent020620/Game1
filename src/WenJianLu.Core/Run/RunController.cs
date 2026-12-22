using System.Security.Cryptography;
using System.Text;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Map;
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
                StartCombatForNode(PickNormalEnemies(), isEliteOrBoss: false);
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
        State.Silver += silverGain;
        State.IsAmbushCombat = false;
        PopulateRewardCards(3);
        State.Phase = RunPhase.CombatReward;
        return true;
    }

    public bool ChooseCardReward(int index)
    {
        EnsureRun();
        if (State.Phase != RunPhase.CombatReward) return false;
        if (index < 0 || index >= State.PendingRewardCards.Count) return false;
        State.Deck.Add(State.PendingRewardCards[index]);
        State.PendingRewardCards.Clear();
        State.Phase = RunPhase.MapNavigation;
        return true;
    }

    public bool SkipCardReward()
    {
        EnsureRun();
        if (State.Phase != RunPhase.CombatReward) return false;
        State.PendingRewardCards.Clear();
        State.Phase = RunPhase.MapNavigation;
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
        int heal = Math.Max(1, State.MaxHp * 30 / 100);
        int before = State.CurrentHp;
        State.CurrentHp = Math.Min(State.MaxHp, State.CurrentHp + heal);
        return State.CurrentHp - before;
    }

    public RespecResult InnRespecKungFu(bool isSubSlot)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InInn)
            throw new InvalidOperationException("Respec is only available at an Inn.");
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
        State.MarketCards.RemoveAt(index);
        return true;
    }

    public bool RemoveMarketCard(int deckIndex)
    {
        EnsureRun();
        if (State.Phase != RunPhase.InMarket) return false;
        if (State.Deck.Count <= 5 || deckIndex < 0 || deckIndex >= State.Deck.Count) return false;
        if (State.Silver < State.MarketRemoveCost) return false;

        State.Silver -= State.MarketRemoveCost;
        State.Deck.RemoveAt(deckIndex);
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
            foreach (var c in State.Deck) writer.Write(c.Id);
            writer.Write(State.StoryFlags.Count);
            foreach (var f in State.StoryFlags.OrderBy(x => x, StringComparer.Ordinal)) writer.Write(f);
            writer.Write(State.VisitedNodeIds.Count);
            foreach (var v in State.VisitedNodeIds) writer.Write(v);
        }
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    private void StartCombatForNode(IReadOnlyList<EnemyDefinition> enemies, bool isEliteOrBoss)
    {
        _combatCounter++;
        ulong combatSeed = unchecked(State.MasterSeed + (ulong)_combatCounter * 0x9E3779B97F4A7C15UL);
        var engine = new CombatEngine();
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
            ultimateSlot: State.Ultimate,
            isEliteOrBossEncounter: isEliteOrBoss,
            initialHp: State.CurrentHp);

        if (!res.Accepted)
            throw new InvalidOperationException($"Failed to start node combat: {res.RejectionReason}");

        ActiveCombat = engine;
        State.Phase = RunPhase.InCombat;
    }

    private IReadOnlyList<EnemyDefinition> PickNormalEnemies()
    {
        int roll = _rng!.MapRng.NextInt(5);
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
        State.MarketCards.Clear();
        var pool = GetArchetypeCardPool();
        for (int i = 0; i < 3 && pool.Length > 0; i++)
        {
            State.MarketCards.Add(pool[_rng!.MapRng.NextInt(pool.Length)]);
        }
        State.Phase = RunPhase.InMarket;
    }

    private void PopulateRewardCards(int count)
    {
        State.PendingRewardCards.Clear();
        var pool = GetArchetypeCardPool();
        for (int i = 0; i < count && pool.Length > 0; i++)
        {
            State.PendingRewardCards.Add(pool[_rng!.MapRng.NextInt(pool.Length)]);
        }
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
