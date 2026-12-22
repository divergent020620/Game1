using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;

/// <summary>
/// Strict one-way presentation bridge wrapping <see cref="CombatEngine"/>.
/// Issues public commands and consumes immutable <see cref="CombatEvent"/> batches without mutating core state.
/// </summary>
public partial class CombatEventBridge : Node
{
    [Signal]
    public delegate void CombatEventConsumedEventHandler(long sequence, int turnNumber, string eventType, string summary);

    [Signal]
    public delegate void SmokeRunCompletedEventHandler(ulong seed, int turnsPlayed, string outcome, int totalEvents, string stateHash);

    private CombatEngine? _engine;
    private int _totalEvents;
    private readonly List<string> _recentLogLines = new();

    public bool HasActiveCombat => _engine is not null;

    public int TotalEventsConsumed => _totalEvents;

    public IReadOnlyList<string> RecentLogLines => _recentLogLines;

    public CommandResult StartCombat(ulong seed, IReadOnlyList<CardDefinition> starterDeck, IReadOnlyList<EnemyDefinition> enemies)
    {
        return StartCombat(seed, starterDeck, enemies, 60, 3, 5, 0, 60, null, null);
    }

    public CommandResult StartCombat(
        ulong seed,
        IReadOnlyList<CardDefinition> starterDeck,
        IReadOnlyList<EnemyDefinition> enemies,
        int playerMaxHp,
        int baseQiPerTurn,
        int cardsPerTurn,
        int initialInsight,
        int insightThreshold,
        CardCatalog? cardCatalog,
        EnemyCatalog? enemyCatalog)
    {
        _engine = new CombatEngine();
        _totalEvents = 0;
        _recentLogLines.Clear();
        return Consume(_engine.StartCombat(
            seed,
            starterDeck,
            enemies,
            playerMaxHp,
            baseQiPerTurn,
            cardsPerTurn,
            initialInsight,
            insightThreshold,
            cardCatalog,
            enemyCatalog));
    }

    public CommandResult PlayCard(int cardInstanceId, int? targetEnemyIndex = null)
    {
        return Consume(GetEngine().PlayCard(cardInstanceId, targetEnemyIndex));
    }

    public CommandResult AuditLedger()
    {
        return Consume(GetEngine().AuditLedger());
    }

    public CommandResult EndPlayerTurn()
    {
        return Consume(GetEngine().EndPlayerTurn());
    }

    public CombatSnapshot GetSnapshot() => GetEngine().GetSnapshot();

    public EffectiveCardView GetEffectiveCardView(CardInstanceSnapshot card) => GetEngine().GetEffectiveCardView(card);

    public string ComputeStateHash() => GetEngine().ComputeStateHash();

    public (CardCatalog Cards, EnemyCatalog Enemies) LoadSprint2Catalogs()
    {
        string cardsJson = ReadRequiredJson("res://Data/cards_sprint2.json");
        string enemiesJson = ReadRequiredJson("res://Data/enemies_sprint2.json");
        return (JsonDataLoader.LoadCardsFromJson(cardsJson), JsonDataLoader.LoadEnemiesFromJson(enemiesJson));
    }

    public CommandResult StartSprint2InteractiveCombat(ulong seed = 202602, int initialInsight = 0, int insightThreshold = 60)
    {
        var (cardCatalog, enemyCatalog) = LoadSprint2Catalogs();
        IReadOnlyList<CardDefinition> deck = StarterDeckBuilder.BuildStarterDeck(cardCatalog);
        var enemies = new List<EnemyDefinition>();
        if (enemyCatalog.EnemiesById.TryGetValue("enemy_qc_wooden_puppet", out EnemyDefinition? puppet) && puppet is not null)
        {
            enemies.Add(puppet);
        }
        if (enemyCatalog.EnemiesById.TryGetValue("enemy_qc_sword_boy", out EnemyDefinition? swordBoy) && swordBoy is not null)
        {
            enemies.Add(swordBoy);
        }
        if (enemies.Count == 0)
        {
            throw new InvalidOperationException("No Sprint 2 demo enemies found in res://Data/enemies_sprint2.json.");
        }

        return StartCombat(seed, deck, enemies, 60, 3, 5, initialInsight, insightThreshold, cardCatalog, enemyCatalog);
    }

    public void RunDeterministicSmokeDemo(ulong seed = 202601, int maxTurns = 3)
    {
        if (maxTurns <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxTurns), "At least one turn must be played.");
        }

        string cardsJson = ReadRequiredJson("res://Data/cards_starter.json");
        string enemiesJson = ReadRequiredJson("res://Data/enemies_dummy.json");
        CardCatalog cardCatalog = JsonDataLoader.LoadCardsFromJson(cardsJson);
        EnemyCatalog enemyCatalog = JsonDataLoader.LoadEnemiesFromJson(enemiesJson);
        IReadOnlyList<CardDefinition> starterDeck = StarterDeckBuilder.BuildStarterDeck(cardCatalog);
        if (!enemyCatalog.EnemiesById.TryGetValue("dummy_qingcheng_puppet", out EnemyDefinition? dummy) || dummy is null)
        {
            throw new InvalidOperationException("Dummy enemy 'dummy_qingcheng_puppet' was not found in res://Data/enemies_dummy.json.");
        }

        CommandResult startResult = StartCombat(seed, starterDeck, new[] { dummy });
        EnsureAccepted(startResult, "StartCombat");

        int turnsPlayed = 0;
        CombatSnapshot snapshot = GetSnapshot();
        while (snapshot.Outcome == CombatOutcome.Ongoing && turnsPlayed < maxTurns)
        {
            while (snapshot.Phase == CombatPhase.PlayerTurn && snapshot.Outcome == CombatOutcome.Ongoing)
            {
                var card = snapshot.Hand.FirstOrDefault(candidate => candidate.Definition.NormalState.Cost == 0)
                    ?? snapshot.Hand.FirstOrDefault(candidate => candidate.Definition.NormalState.Cost <= snapshot.Player.CurrentQi);
                if (card is null)
                {
                    break;
                }

                int? target = card.Definition.NormalState.Effects.Any(effect => effect.Target == "SINGLE_ENEMY") ? 0 : null;
                CommandResult playResult = PlayCard(card.InstanceId, target);
                EnsureAccepted(playResult, $"PlayCard({card.InstanceId})");
                snapshot = GetSnapshot();
            }

            if (snapshot.Outcome != CombatOutcome.Ongoing || snapshot.Phase != CombatPhase.PlayerTurn)
            {
                break;
            }

            CommandResult endTurnResult = EndPlayerTurn();
            EnsureAccepted(endTurnResult, "EndPlayerTurn");
            turnsPlayed++;
            snapshot = GetSnapshot();
        }

        string outcome = GetSnapshot().Outcome.ToString();
        string stateHash = ComputeStateHash();
        EmitSignal(SignalName.SmokeRunCompleted, seed, turnsPlayed, outcome, _totalEvents, stateHash);
        GD.Print($"[WenJianLu] GodotBridgeSmokeComplete seed={seed} turns={turnsPlayed} outcome={outcome} events={_totalEvents} hash={stateHash}");
    }

    private CommandResult Consume(CommandResult result)
    {
        if (!result.Accepted && !string.IsNullOrEmpty(result.RejectionReason))
        {
            AppendLog($"[拒绝] {result.RejectionReason}");
            return result;
        }

        foreach (CombatEvent combatEvent in result.Events)
        {
            string summary = FormatEventSummary(combatEvent);
            AppendLog($"#{combatEvent.Sequence} T{combatEvent.TurnNumber} {summary}");
            EmitSignal(SignalName.CombatEventConsumed, combatEvent.Sequence, combatEvent.TurnNumber, combatEvent.EventType, summary);
            GD.Print($"[WenJianLu] Event #{combatEvent.Sequence} turn={combatEvent.TurnNumber} type={combatEvent.EventType}: {combatEvent}");
            _totalEvents++;
        }

        return result;
    }

    private void AppendLog(string line)
    {
        _recentLogLines.Add(line);
        if (_recentLogLines.Count > 24)
        {
            _recentLogLines.RemoveAt(0);
        }
    }

    private static string FormatEventSummary(CombatEvent e) => e switch
    {
        CardPlayedEvent p => $"打出 {p.CardId} (费{p.CostPaid})",
        DamageDealtEvent d => $"{d.SourceId} → {d.TargetId} 伤{d.RawAmount}(挡{d.BlockedAmount}/血-{d.HpLoss})",
        BlockGainedEvent b => $"{b.TargetId} 架势+{b.Amount}({b.TotalBlock})",
        ComboStateChangedEvent c => $"连招 {c.PreviousStage} → {c.CurrentStage} (链{c.ChainCount})",
        PostureChangedEvent p => $"{p.EnemyId} 定力{p.Delta:+#;-#;0} ({p.CurrentPosture}/{p.MaxPosture})",
        StaggerBreakTriggeredEvent s => $"【门户大开】{s.EnemyId} 意图[{s.CancelledIntentName}]作废，眩晕+易伤!",
        ParryTriggeredEvent pt => $"【破招反制】{pt.ParryStyle} 反击 {pt.AttackerId} (反伤{pt.CounterDamage}/削定{pt.PostureBroken})",
        InsightTierChangedEvent it => $"【窥真跨线】{it.OldInsight}→{it.NewInsight} ({(it.IsCorruptedTier ? "画皮剥落" : "重归画皮")})",
        LedgerAuditedEvent la => $"【核对账目】焚毁污染×{la.BurnedPollutionCount}：{la.BarkText}",
        PollutionBurnedEvent pb => $"焚毁污染 [{pb.CardId}] ({pb.SourceReason})",
        CardInjectedEvent ci => $"注入 [{ci.CardId}] → {ci.TargetZone}",
        EnemySpawnedEvent es => $"孵化敌方 [{es.DefinitionId}] HP {es.MaxHp}",
        CombatEndedEvent ce => $"战斗结束：{ce.Outcome}",
        _ => e.EventType
    };

    private static string ReadRequiredJson(string path)
    {
        if (!Godot.FileAccess.FileExists(path))
        {
            throw new InvalidOperationException($"Required combat data file does not exist: {path}");
        }

        string json = Godot.FileAccess.GetFileAsString(path);
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException($"Required combat data file is empty: {path}");
        }

        return json;
    }

    private CombatEngine GetEngine()
    {
        return _engine ?? throw new InvalidOperationException("Combat has not been started through CombatEventBridge.");
    }

    private static void EnsureAccepted(CommandResult result, string commandName)
    {
        if (!result.Accepted)
        {
            throw new InvalidOperationException($"Smoke command '{commandName}' was rejected: {result.RejectionReason}");
        }
    }
}
