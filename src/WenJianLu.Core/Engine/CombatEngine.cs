using System.Collections;
using WenJianLu.Core.Actions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;

namespace WenJianLu.Core.Engine;

/// <summary>Single-threaded command boundary for deterministic combat. All returned collections are read-only.</summary>
public sealed class CombatEngine
{
    private const string PlayerId = "player";
    private const string WhisperCardId = "pol_whisper";
    private const string EggCardId = "pol_egg";
    private const string WormServantId = "minion_worm_servant";
    private const int WhisperEndTurnDamage = 3;
    private const int EggHatchTurns = 2;

    private readonly List<CombatEvent> _allEvents = [];
    private readonly ActionQueue _actions;
    private readonly EffectResolver _resolver;
    private CombatState? _state;
    private RngContext? _rng;
    private CombatActionContext? _context;
    private ComboTracker _combo = new();
    private InsightService _insight = new();
    private WageLedgerModule _ledger = new();
    private PostureParryResolver _parry = new();
    private CardCatalog? _cardCatalog;
    private EnemyCatalog? _enemyCatalog;
    private List<CombatEvent>? _batch;
    private long _sequence;
    private bool _commandActive;
    private bool _actionExecuting;
    private int _publishingDepth;
    private int _activeTriggerDepth;
    private string _activeSourceAction = "Command";

    public CombatEngine(int maxTriggerDepth = ActionQueue.DefaultMaxTriggerDepth,
        int maxActionsPerResolution = ActionQueue.DefaultMaxActionsPerResolution, EffectResolver? effectResolver = null)
    {
        _resolver = effectResolver ?? new EffectResolver();
        _actions = new ActionQueue(RecordDirect, NextSeq, () => _state?.TurnNumber ?? 0, maxTriggerDepth, maxActionsPerResolution);
        AllEvents = _allEvents.AsReadOnly();
    }

    public CombatEventBus EventBus { get; } = new();
    public IReadOnlyList<CombatEvent> AllEvents { get; }
    public CombatSnapshot GetSnapshot() => State.Snapshot();
    public string ComputeStateHash() => CombatStateHasher.ComputeHash(State, _rng!);
    private CombatState State => _state ?? throw new InvalidOperationException("Combat has not started.");

    public CommandResult StartCombat(ulong masterSeed, IReadOnlyList<CardDefinition> starterDeck, IReadOnlyList<EnemyDefinition> enemies,
        int playerMaxHp = 60, int baseQiPerTurn = 3, int cardsPerTurn = 5,
        int initialInsight = 0, int insightThreshold = 60,
        CardCatalog? cardCatalog = null, EnemyCatalog? enemyCatalog = null)
    {
        if (_commandActive) return Reject("A combat command is already resolving.");
        if (_state?.Outcome == CombatOutcome.Ongoing) return Reject("Combat is already running.");
        if (starterDeck is null || enemies is null || playerMaxHp <= 0 || baseQiPerTurn < 0 || cardsPerTurn < 0)
            return Reject("Invalid initial combat parameters.");
        if (insightThreshold < 1) return Reject("Invalid insight threshold.");
        if (!AreCardDefinitionsValid(starterDeck) || !AreEnemyDefinitionsValid(enemies))
            return Reject("Invalid card or enemy definition.");

        return RunCommand(() =>
        {
            _sequence = 0;
            _allEvents.Clear();
            _rng = new RngContext(masterSeed);
            _cardCatalog = cardCatalog;
            _enemyCatalog = enemyCatalog;
            _combo = new ComboTracker();
            _insight = new InsightService(initialInsight, insightThreshold);
            _ledger = new WageLedgerModule();
            _parry = new PostureParryResolver();

            var cards = starterDeck.Select((definition, i) => new CardInstance(i + 1, definition)).ToList();
            DeckShuffler.Shuffle(cards, _rng.DeckRng);
            var ids = new HashSet<string>(StringComparer.Ordinal) { PlayerId };
            var runtimeEnemies = enemies.Select(definition =>
            {
                string id = definition.Id;
                int suffix = 1;
                while (!ids.Add(id)) id = $"{definition.Id}#{++suffix}";
                return new EnemyState(id, definition);
            }).ToArray();
            var player = new PlayerState
            {
                MaxHp = playerMaxHp,
                Hp = playerMaxHp,
                BaseQiPerTurn = baseQiPerTurn,
                CardsPerTurn = cardsPerTurn,
                Insight = _insight.CurrentInsight,
            };
            _state = new CombatState(player, runtimeEnemies, new DeckZoneManager(cards), _combo, _insight, _ledger, _parry);
            _context = new CombatActionContext(State, _rng, Emit, NextSeq, CheckOutcome, () => _commandActive && _actionExecuting,
                EnqueueDerivedCore, _combo, _insight, _ledger, _parry, cardCatalog, enemyCatalog)
            {
                Resolver = _resolver,
            };

            Emit(new CombatStartedEvent(NextSeq(), State.TurnNumber, masterSeed, playerMaxHp, new EnemyIdList(runtimeEnemies.Select(e => e.EnemyId))));
            foreach (var enemy in State.Enemies)
            {
                InitializeEnemyDualState(enemy);
                DeclareIntent(enemy);
            }
            CheckOutcome();
            if (State.Outcome == CombatOutcome.Ongoing) StartPlayerTurn();
        });
    }

    /// <summary>
    /// Deterministic 7-step play pipeline: lock effective dual-state snapshot, validate unplayable/cost/recursive targets,
    /// predict the combo, pay qi and move to limbo, resolve effects in order with the fixed post-action checks,
    /// then commit the combo transition and archive the card.
    /// </summary>
    public CommandResult PlayCard(int cardInstanceId, int? targetEnemyIndex = null)
    {
        var rejection = ValidatePlayerCommand();
        if (rejection is not null) return Reject(rejection);
        var card = State.Deck.Hand.FirstOrDefault(c => c.InstanceId == cardInstanceId);
        if (card is null) return Reject("Card is not in hand.");
        if (card.Definition.Unplayable) return Reject("This card cannot be played.");

        // Lock the effective face once before any state mutation (dual-state snapshot contract).
        var effectiveState = _insight.GetEffectiveCardState(card.Definition);
        if (State.Player.CurrentQi < effectiveState.Cost) return Reject("Insufficient qi.");
        var targetError = ValidateEffectTargets(effectiveState.Effects, targetEnemyIndex);
        if (targetError is not null) return Reject(targetError);

        return RunCommand(() =>
        {
            var comboContext = _combo.EvaluateForPlay(card.Definition);
            _context!.CurrentComboContext = comboContext;
            try
            {
                int costPaid = effectiveState.Cost;
                State.Player.CurrentQi -= costPaid;
                State.Deck.Move(card, CardZone.Hand, CardZone.Limbo, "Play", Emit, NextSeq, State.TurnNumber);
                Emit(new CardPlayedEvent(NextSeq(), State.TurnNumber, card.InstanceId, card.Definition.Id, costPaid, targetEnemyIndex));

                foreach (var effect in effectiveState.Effects)
                {
                    _actions.EnqueueTail(new QueuedAction(
                        new EffectAction(effect, PlayerId, targetEnemyIndex, card.Upgraded, card.Definition.Id),
                        0,
                        card.Definition.Id));
                }
                ResolveActions();

                // Commit the predicted combo transition once the card has resolved.
                int chainBefore = _combo.ChainCount;
                var (previousStage, newStage) = _combo.AdvanceAfterPlay(card.Definition, comboContext);
                if (previousStage != newStage || chainBefore != _combo.ChainCount)
                {
                    Emit(new ComboStateChangedEvent(NextSeq(), State.TurnNumber, previousStage, newStage, _combo.ChainCount, comboContext.CardRole));
                }

                if (State.Deck.Limbo.Contains(card))
                {
                    if (card.Definition.ExhaustOnPlay)
                        State.Deck.Move(card, CardZone.Limbo, CardZone.ExhaustPile, "ExhaustOnPlay", Emit, NextSeq, State.TurnNumber);
                    else
                        State.Deck.Move(card, CardZone.Limbo, CardZone.DiscardPile, "Resolved", Emit, NextSeq, State.TurnNumber);
                }
                // A zone-change listener can schedule a final derived action after archive.
                ResolveActions();
            }
            finally
            {
                _context!.CurrentComboContext = null;
            }
        });
    }

    /// <summary>Spends grudge to invoke 核对账目: burns every pollution card in hand and arms 债契清算.</summary>
    public CommandResult AuditLedger()
    {
        var rejection = ValidatePlayerCommand();
        if (rejection is not null) return Reject(rejection);
        if (!_ledger.CanAudit) return Reject("Insufficient grudge.");

        return RunCommand(() =>
        {
            _ledger.TrySpendForAudit(out int spentGrudge);
            Emit(new LedgerGrudgeChangedEvent(NextSeq(), State.TurnNumber, -spentGrudge, _ledger.Grudge, _ledger.MaxGrudge, "AuditLedger"));
            var burned = State.Deck.BurnPollutionInHand(Emit, NextSeq, State.TurnNumber, "AuditLedger");
            Emit(new LedgerAuditedEvent(NextSeq(), State.TurnNumber, spentGrudge, burned.Count, _ledger.AuditBonusTrueDamage, WageLedgerModule.DefaultAuditBark));
            ResolveActions();
        });
    }

    public CommandResult EndPlayerTurn()
    {
        var rejection = ValidatePlayerCommand();
        if (rejection is not null) return Reject(rejection);
        return RunCommand(() =>
        {
            // Fixed end-of-turn order: 呓语 damage (truncates on defeat) -> 活卵 counters/hatching -> discard -> enemy turn.
            if (!ResolveHandPollutionAtEndOfTurn()) return;
            State.Deck.DiscardHand(Emit, NextSeq, State.TurnNumber);
            Emit(new TurnEndedEvent(NextSeq(), State.TurnNumber, CombatSide.Player));
            ResolveActions();
            if (State.Outcome != CombatOutcome.Ongoing) return;
            RunEnemyTurn();
        });
    }

    /// <summary>Read-only pre-resolved card face for the UI: dual-state text/cost, combo highlight, and targeting hint.</summary>
    public EffectiveCardView GetEffectiveCardView(CardInstanceSnapshot card)
    {
        ArgumentNullException.ThrowIfNull(card);
        _ = State; // Combat must have started.
        var definition = card.Definition;
        var effective = _insight.GetEffectiveCardState(definition);
        var comboRole = ComboTracker.ParseComboRole(definition.ComboRole);
        var stage = _combo.Stage;
        bool highlightOpener = comboRole == ComboRole.Opener && (stage == ComboStage.Idle || stage == ComboStage.Finished);
        bool highlightChainer = comboRole == ComboRole.Chainer && (stage == ComboStage.Opened || stage == ComboStage.Chained);
        bool highlightFinisher = comboRole == ComboRole.Finisher && stage == ComboStage.Chained;

        return new EffectiveCardView(
            card.InstanceId,
            definition.Id,
            effective.Name,
            effective.FlavorText,
            effective.Cost,
            definition.CardType,
            comboRole,
            PostureParryResolver.ParseParryStyle(definition.ParryStyle),
            definition.IsPollution,
            definition.Unplayable,
            _insight.IsCardCorrupted(definition),
            _insight.IsCardPurifyAwakened(definition),
            highlightChainer,
            highlightFinisher,
            highlightOpener,
            RequiresEnemyTarget(effective.Effects),
            card.RuntimeCounter);
    }

    /// <summary>Only synchronous event listeners inside an active resolution may inject derived actions.</summary>
    public bool EnqueueDerivedAction(ICombatAction action, bool atFront = false)
        => _publishingDepth > 0 && EnqueueDerivedCore(action, atFront);

    private bool EnqueueDerivedCore(ICombatAction action, bool atFront)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!_commandActive || _state is null || State.Outcome != CombatOutcome.Ongoing) return false;
        var queued = new QueuedAction(action, _activeTriggerDepth + 1, _activeSourceAction);
        return atFront ? _actions.EnqueueFront(queued) : _actions.EnqueueTail(queued);
    }

    private CommandResult RunCommand(Action body)
    {
        _commandActive = true;
        _batch = [];
        _activeTriggerDepth = 0;
        _activeSourceAction = "Command";
        _actions.BeginResolution();
        try
        {
            body();
            State.Deck.AssertInvariants();
            return new CommandResult(true, null, Array.AsReadOnly(_batch.ToArray()));
        }
        finally
        {
            _actionExecuting = false;
            _activeTriggerDepth = 0;
            _activeSourceAction = "Command";
            _commandActive = false;
            _batch = null;
        }
    }

    private void StartPlayerTurn()
    {
        State.Phase = CombatPhase.PlayerTurn;
        State.Player.Block = 0;
        State.Player.CurrentQi = State.Player.BaseQiPerTurn;
        var previousStage = _combo.Stage;
        _combo.ResetTurn();
        _parry.ResetTurn();
        if (previousStage != ComboStage.Idle)
        {
            Emit(new ComboStateChangedEvent(NextSeq(), State.TurnNumber, previousStage, _combo.Stage, _combo.ChainCount, ComboRole.None));
        }
        _context!.CurrentComboContext = null;
        Emit(new TurnStartedEvent(NextSeq(), State.TurnNumber, CombatSide.Player, State.Player.CurrentQi));
        State.Deck.Draw(State.Player.CardsPerTurn, _rng!.DeckRng, Emit, NextSeq, State.TurnNumber);
        ResolveActions();
    }

    private void ResolveActions()
    {
        while (State.Outcome == CombatOutcome.Ongoing && _actions.TryDequeue(out var queued))
        {
            int triggerDepth = queued.TriggerDepth;
            int insightBefore = _insight.CurrentInsight;
            bool wasCorruptedBefore = _insight.IsCorruptedTier;
            _activeTriggerDepth = triggerDepth;
            _activeSourceAction = queued.SourceAction;
            try
            {
                _actionExecuting = true;
                try { queued.Action.Execute(_context!); }
                finally { _actionExecuting = false; }
                RunPostActionChecks(insightBefore, wasCorruptedBefore, triggerDepth);
            }
            finally
            {
                _activeTriggerDepth = 0;
                _activeSourceAction = "Command";
            }
        }
    }

    /// <summary>Fixed post-action verification order: deaths/outcome truncation -> posture-zero stagger interrupt -> insight tier sync.</summary>
    private void RunPostActionChecks(int insightBefore, bool wasCorruptedBefore, int triggerDepth)
    {
        // 1) Enemy deaths feed grudge; player death or all enemies dead ends combat and drops the rest of the queue.
        foreach (var enemy in State.Enemies)
        {
            if (enemy.Hp > 0 || enemy.DeathRecorded) continue;
            enemy.DeathRecorded = true;
            int applied = _ledger.AddGrudge(1);
            Emit(new LedgerGrudgeChangedEvent(NextSeq(), State.TurnNumber, applied, _ledger.Grudge, _ledger.MaxGrudge, "EnemyKilled"));
        }
        CheckOutcome();
        if (State.Outcome != CombatOutcome.Ongoing) return;

        // 2) Living, unstunned enemies at zero posture get a front-inserted stagger break.
        for (int i = State.Enemies.Count - 1; i >= 0; i--)
        {
            var enemy = State.Enemies[i];
            if (enemy.Hp <= 0 || enemy.IsStunned || enemy.Posture > 0 || enemy.StaggerBreakQueued) continue;
            enemy.StaggerBreakQueued = true;
            _actions.EnqueueFront(new QueuedAction(new StaggerBreakAction(enemy.EnemyId), triggerDepth + 1, enemy.EnemyId));
        }

        // 3) Insight crossing the threshold in either direction refreshes living enemies immediately.
        bool isCorruptedNow = _insight.IsCorruptedTier;
        if (wasCorruptedBefore != isCorruptedNow)
        {
            Emit(new InsightTierChangedEvent(NextSeq(), State.TurnNumber, insightBefore, _insight.CurrentInsight, _insight.Threshold, isCorruptedNow));
            foreach (var enemy in State.Enemies)
            {
                if (enemy.Hp <= 0) continue;
                RefreshEnemyDualState(enemy);
            }
        }
    }

    private void CheckOutcome()
    {
        if (State.Outcome != CombatOutcome.Ongoing) return;
        var outcome = State.Player.Hp <= 0 ? CombatOutcome.Defeat : State.Enemies.All(e => e.Hp <= 0) ? CombatOutcome.Victory : CombatOutcome.Ongoing;
        if (outcome == CombatOutcome.Ongoing) return;
        State.Outcome = outcome;
        State.Phase = CombatPhase.Ended;
        _actions.Clear();
        Emit(new CombatEndedEvent(NextSeq(), State.TurnNumber, outcome));
    }

    private bool ResolveHandPollutionAtEndOfTurn()
    {
        // 呓语: each copy deals 3 piercing damage; lethal damage truncates egg hatching and discard.
        foreach (var card in State.Deck.Hand.ToArray())
        {
            if (State.Outcome != CombatOutcome.Ongoing) return false;
            if (card.Definition.Id != WhisperCardId) continue;
            ExecuteInline(() => _context!.DealDamage(WhisperCardId, PlayerId, WhisperEndTurnDamage, ignoreBlock: true));
            CheckOutcome();
            if (State.Outcome != CombatOutcome.Ongoing) return false;
        }

        // 活卵: count held end turns; at 2 it exhausts itself and hatches a 15-HP worm servant.
        foreach (var card in State.Deck.Hand.ToArray())
        {
            if (State.Outcome != CombatOutcome.Ongoing) return false;
            if (card.Definition.Id != EggCardId) continue;
            card.IncrementRuntimeCounter();
            if (card.RuntimeCounter >= EggHatchTurns)
            {
                HatchEgg(card);
            }
        }

        return State.Outcome == CombatOutcome.Ongoing;
    }

    private void HatchEgg(CardInstance egg)
    {
        if (State.Deck.Hand.Any(c => ReferenceEquals(c, egg)))
        {
            State.Deck.ExhaustCard(egg, CardZone.Hand, "EggHatch", Emit, NextSeq, State.TurnNumber);
        }

        var definition = BuiltinDefinitions.GetEnemy(WormServantId, _enemyCatalog);
        string id = definition.Id;
        int suffix = 1;
        while (id == PlayerId || State.Enemies.Any(e => e.EnemyId == id)) id = $"{definition.Id}#{++suffix}";
        var enemy = new EnemyState(id, definition);
        State.AddEnemy(enemy);
        InitializeEnemyDualState(enemy);
        Emit(new EnemySpawnedEvent(NextSeq(), State.TurnNumber, enemy.EnemyId, definition.Id, enemy.MaxHp, "EggHatch"));
        DeclareIntent(enemy);
    }

    private void RunEnemyTurn()
    {
        State.Phase = CombatPhase.EnemyTurn;
        Emit(new TurnStartedEvent(NextSeq(), State.TurnNumber, CombatSide.Enemy, 0));
        foreach (var enemy in State.Enemies)
        {
            if (enemy.Hp > 0) enemy.Block = 0;
        }
        ResolveActions();

        foreach (var enemy in State.Enemies.ToArray())
        {
            if (State.Outcome != CombatOutcome.Ongoing) return;
            if (enemy.Hp <= 0) continue;

            if (enemy.IsStunned)
            {
                RecoverFromStun(enemy);
                ResolveActions();
                continue;
            }

            var intent = enemy.CurrentIntent;
            int hits = Math.Max(1, intent.Hits);
            bool hitActionNeeded = intent.Damage > 0
                || intent.InternalInjury > 0
                || (!string.IsNullOrWhiteSpace(intent.InjectCardId) && intent.InjectCount > 0);
            if (hitActionNeeded)
            {
                for (int hit = 0; hit < hits; hit++)
                {
                    if (State.Outcome != CombatOutcome.Ongoing) return;
                    if (enemy.Hp <= 0 || enemy.IsStunned) break;
                    _actions.EnqueueTail(new QueuedAction(new EnemyHitAction(enemy.EnemyId, intent), 0, enemy.EnemyId));
                    ResolveActions();
                }
            }
            if (State.Outcome != CombatOutcome.Ongoing) return;
            if (enemy.Hp <= 0) continue;
            // Staggered mid-intent by a parry counter: the cancelled intent stops; stun recovery happens on its next turn.
            if (enemy.IsStunned) continue;

            if (intent.Block > 0)
            {
                _actions.EnqueueTail(new QueuedAction(new EnemyBlockAction(enemy.EnemyId, intent.Block), 0, enemy.EnemyId));
                ResolveActions();
            }
            if (State.Outcome != CombatOutcome.Ongoing) return;
            if (enemy.Hp <= 0) continue;

            AdvanceIntent(enemy);
            ResolveActions();
        }

        if (State.Outcome != CombatOutcome.Ongoing) return;
        Emit(new TurnEndedEvent(NextSeq(), State.TurnNumber, CombatSide.Enemy));
        ResolveActions();
        if (State.Outcome != CombatOutcome.Ongoing) return;
        State.TurnNumber++;
        StartPlayerTurn();
    }

    private void AdvanceIntent(EnemyState enemy)
    {
        int count = enemy.Definition.LoopActions.Count;
        if (count == 0) return;
        enemy.IntentLoopIndex = (enemy.IntentLoopIndex + 1) % count;
        enemy.CurrentIntent = _insight.GetEffectiveEnemyIntent(enemy.Definition.LoopActions[enemy.IntentLoopIndex]);
        DeclareIntent(enemy);
    }

    private void RecoverFromStun(EnemyState enemy)
    {
        enemy.IsStunned = false;
        enemy.VulnerableTurns = 0;
        enemy.StaggerBreakQueued = false;
        enemy.Posture = Math.Max(1, enemy.MaxPosture);
        AdvanceIntent(enemy);
    }

    private void InitializeEnemyDualState(EnemyState enemy)
    {
        enemy.IsCorruptedTier = _insight.IsCorruptedTier;
        enemy.EffectiveName = _insight.GetEffectiveEnemyName(enemy.Definition);
        int maxPosture = Math.Max(1, _insight.GetEffectiveEnemyMaxPosture(enemy.Definition));
        enemy.MaxPosture = maxPosture;
        enemy.Posture = maxPosture;
        enemy.IntentLoopIndex = 0;
        enemy.CurrentIntent = _insight.GetEffectiveEnemyIntent(enemy.Definition.LoopActions[0]);
        enemy.IsStunned = false;
        enemy.VulnerableTurns = 0;
    }

    private void RefreshEnemyDualState(EnemyState enemy)
    {
        enemy.IsCorruptedTier = _insight.IsCorruptedTier;
        enemy.EffectiveName = _insight.GetEffectiveEnemyName(enemy.Definition);
        int newMaxPosture = Math.Max(1, _insight.GetEffectiveEnemyMaxPosture(enemy.Definition));
        enemy.MaxPosture = newMaxPosture;
        if (enemy.Posture > newMaxPosture) enemy.Posture = newMaxPosture;
        if (enemy.IsStunned || enemy.Definition.LoopActions.Count == 0) return;
        var effectiveIntent = _insight.GetEffectiveEnemyIntent(enemy.Definition.LoopActions[enemy.IntentLoopIndex]);
        bool changed = !ReferenceEquals(enemy.CurrentIntent, effectiveIntent);
        enemy.CurrentIntent = effectiveIntent;
        if (changed) DeclareIntent(enemy);
    }

    private void ExecuteInline(Action action)
    {
        _actionExecuting = true;
        try { action(); }
        finally { _actionExecuting = false; }
    }

    private string? ValidateEffectTargets(IReadOnlyList<CardEffectDefinition>? effects, int? targetEnemyIndex)
    {
        if (effects is null) return null;
        foreach (var effect in effects)
        {
            if (effect is null) continue;
            switch (effect.Target)
            {
                case "SELF":
                    break;
                case "SINGLE_ENEMY":
                case "ATTACKER":
                    if (targetEnemyIndex is not int index || index < 0 || index >= State.Enemies.Count || State.Enemies[index].Hp <= 0)
                        return "A living enemy target is required.";
                    break;
                default:
                    return "Invalid card effect target.";
            }
            if (ValidateEffectTargets(effect.Then, targetEnemyIndex) is { } thenError) return thenError;
            if (ValidateEffectTargets(effect.IfTrue, targetEnemyIndex) is { } trueError) return trueError;
            if (ValidateEffectTargets(effect.IfFalse, targetEnemyIndex) is { } falseError) return falseError;
        }
        return null;
    }

    private static bool RequiresEnemyTarget(IReadOnlyList<CardEffectDefinition>? effects)
    {
        if (effects is null) return false;
        foreach (var effect in effects)
        {
            if (effect is null) continue;
            if (effect.Target is "SINGLE_ENEMY" or "ATTACKER") return true;
            if (RequiresEnemyTarget(effect.Then) || RequiresEnemyTarget(effect.IfTrue) || RequiresEnemyTarget(effect.IfFalse)) return true;
        }
        return false;
    }

    private bool AreCardDefinitionsValid(IReadOnlyList<CardDefinition> deck)
    {
        foreach (var card in deck)
        {
            if (card is null) return false;
            if (!IsCardStateValid(card.NormalState)) return false;
            if (card.AltState is not null && !IsCardStateValid(card.AltState)) return false;
        }
        return true;
    }

    private bool IsCardStateValid(CardStateDefinition state)
    {
        if (state is null || state.Cost < 0 || state.Effects is null) return false;
        return AreEffectsValid(state.Effects);
    }

    private bool AreEffectsValid(IReadOnlyList<CardEffectDefinition> effects)
    {
        foreach (var effect in effects)
        {
            if (effect is null) return false;
            if (!_resolver.Supports(effect.Op)) return false;
            // MODIFY_INSIGHT may be negative (insight falling back below the threshold); all other ops are non-negative.
            if (effect.Op != "MODIFY_INSIGHT" && (effect.Base < 0 || effect.Upgraded < 0)) return false;
            if (effect.Hits < 1) return false;
            if (effect.PerStackBonus < 0 || effect.PerStackUpgradedBonus < 0) return false;
            if (effect.CounterReflectPercent is < 0 or > 100) return false;
            if (effect.Count < 0) return false;
            if (effect.Then is not null && !AreEffectsValid(effect.Then)) return false;
            if (effect.IfTrue is not null && !AreEffectsValid(effect.IfTrue)) return false;
            if (effect.IfFalse is not null && !AreEffectsValid(effect.IfFalse)) return false;
            if (effect.ParryCounterEffects is not null && !AreEffectsValid(effect.ParryCounterEffects)) return false;
        }
        return true;
    }

    private static bool AreEnemyDefinitionsValid(IReadOnlyList<EnemyDefinition> enemies)
    {
        foreach (var enemy in enemies)
        {
            if (enemy is null || enemy.BaseMaxHp <= 0 || enemy.BaseMaxPosture < 0 || enemy.LoopActions.Count == 0)
                return false;
            if (enemy.BaseBoneArmor < 0 || enemy.OnStaggerBreakSelfDamage < 0) return false;
            foreach (var action in enemy.LoopActions)
            {
                if (action is null || !IsIntentValid(action.Normal)) return false;
                if (action.Corrupted is not null && !IsIntentValid(action.Corrupted)) return false;
            }
        }
        return true;
    }

    private static bool IsIntentValid(EnemyIntentDefinition? intent)
        => intent is not null && intent.Damage >= 0 && intent.Block >= 0 && intent.Hits >= 1
            && intent.InternalInjury >= 0 && intent.InjectCount >= 0;

    private void DeclareIntent(EnemyState enemy) => Emit(new EnemyIntentDeclaredEvent(NextSeq(), State.TurnNumber, enemy.EnemyId,
        enemy.CurrentIntent.Name, enemy.CurrentIntent.Style, enemy.CurrentIntent.Damage, enemy.CurrentIntent.Block));

    private string? ValidatePlayerCommand()
    {
        if (_commandActive) return "A combat command is already resolving.";
        if (_state is null) return "Combat has not started.";
        if (State.Outcome != CombatOutcome.Ongoing) return "Combat has ended.";
        return State.Phase != CombatPhase.PlayerTurn ? "It is not the player's turn." : null;
    }

    private long NextSeq() => ++_sequence;
    private void RecordDirect(CombatEvent combatEvent)
    {
        _allEvents.Add(combatEvent);
        _batch!.Add(combatEvent);
    }
    private void Emit(CombatEvent combatEvent)
    {
        RecordDirect(combatEvent);
        _publishingDepth++;
        try { EventBus.Publish(combatEvent); }
        finally { _publishingDepth--; }
    }
    private static CommandResult Reject(string reason) => new(false, reason, Array.Empty<CombatEvent>());

    private sealed record EnemyHitAction(string EnemyId, EnemyIntentDefinition Intent) : ICombatAction
    {
        public void Execute(CombatActionContext context) => context.ExecuteEnemyHit(EnemyId, Intent);
    }
    private sealed record EnemyBlockAction(string EnemyId, int Amount) : ICombatAction
    {
        public void Execute(CombatActionContext context) => context.GainBlock(EnemyId, Amount);
    }
    private sealed record StaggerBreakAction(string EnemyId) : ICombatAction
    {
        public void Execute(CombatActionContext context) => context.ExecuteStaggerBreak(EnemyId);
    }

    // CombatStartedEvent's list payload needs value equality for record event replay comparisons.
    private sealed class EnemyIdList(IEnumerable<string> ids) : IReadOnlyList<string>
    {
        private readonly string[] _ids = ids.ToArray();
        public int Count => _ids.Length;
        public string this[int index] => _ids[index];
        public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)_ids).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public override bool Equals(object? obj) => obj is EnemyIdList other && _ids.SequenceEqual(other._ids);
        public override int GetHashCode()
        {
            var hash = new HashCode();
            foreach (var id in _ids) hash.Add(id, StringComparer.Ordinal);
            return hash.ToHashCode();
        }
    }
}
