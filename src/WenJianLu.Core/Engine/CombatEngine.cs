using System.Collections;
using WenJianLu.Core.Actions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;
using WenJianLu.Core.Run;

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
    private KungFuManager? _kungFu;
    private UltimateSlotModule? _ultimate;
    private IDisposable? _kungFuSubscription;
    private IDisposable? _powerSubscription;
    private CardCatalog? _cardCatalog;
    private EnemyCatalog? _enemyCatalog;
    private CombatStartOptions _startOptions = new();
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
        CardCatalog? cardCatalog = null, EnemyCatalog? enemyCatalog = null,
        KungFuManager? kungFuManager = null, UltimateSlotModule? ultimateSlot = null,
        bool isEliteOrBossEncounter = true, int? initialHp = null,
        CombatStartOptions? startOptions = null)
    {
        if (_commandActive) return Reject("A combat command is already resolving.");
        if (_state?.Outcome == CombatOutcome.Ongoing) return Reject("Combat is already running.");
        if (starterDeck is null || enemies is null || playerMaxHp <= 0 || baseQiPerTurn < 0 || cardsPerTurn < 0)
            return Reject("Invalid initial combat parameters.");
        if (insightThreshold < 1) return Reject("Invalid insight threshold.");
        if (!AreCardDefinitionsValid(starterDeck) || !AreEnemyDefinitionsValid(enemies))
            return Reject("Invalid card or enemy definition.");
        if (ultimateSlot?.SlottedUltimate is { } ultDef && !AreCardDefinitionsValid([ultDef]))
            return Reject("Invalid slotted ultimate card definition.");

        return RunCommand(() =>
        {
            _kungFuSubscription?.Dispose();
            _kungFuSubscription = null;
            _powerSubscription?.Dispose();
            _powerSubscription = null;

            _sequence = 0;
            _allEvents.Clear();
            _rng = new RngContext(masterSeed);
            _cardCatalog = cardCatalog;
            _enemyCatalog = enemyCatalog;
            _combo = new ComboTracker();
            _insight = new InsightService(initialInsight, insightThreshold);
            _ledger = new WageLedgerModule();
            _parry = new PostureParryResolver();
            _kungFu = kungFuManager;
            _ultimate = ultimateSlot;
            _startOptions = startOptions ?? new CombatStartOptions();
            if (_kungFu is not null && _startOptions.BreakthroughThresholdReductionPercent > 0)
            {
                _kungFu.BreakthroughThresholdReductionPercent = _startOptions.BreakthroughThresholdReductionPercent;
            }

            // Apply permanent trait MaxHp adjustments before initializing PlayerState.
            int effectiveMaxHp = playerMaxHp;
            if (_kungFu is not null)
            {
                foreach (var effect in _kungFu.GetActiveRespecTraitEffects("ON_ACQUIRE_PERMANENT"))
                {
                    if (string.Equals(effect.Op, "MODIFY_MAX_HP", StringComparison.OrdinalIgnoreCase))
                    {
                        effectiveMaxHp += effect.Base;
                    }
                }
                effectiveMaxHp = Math.Max(1, effectiveMaxHp);
                _kungFu.CheckAndApplyYanhuoPermanentPurify(_insight);
            }

            var cards = starterDeck.Select((definition, i) =>
            {
                bool upgraded = _startOptions.DeckUpgradedFlags is { } flags && i < flags.Count && flags[i];
                return new CardInstance(i + 1, definition, upgraded);
            }).ToList();
            DeckShuffler.Shuffle(cards, _rng.DeckRng);
            var ids = new HashSet<string>(StringComparer.Ordinal) { PlayerId };
            var runtimeEnemies = enemies.Select(definition =>
            {
                string id = definition.Id;
                int suffix = 1;
                while (!ids.Add(id)) id = $"{definition.Id}#{++suffix}";
                return new EnemyState(id, definition);
            }).ToArray();
            int startingHp = initialHp.HasValue ? Math.Clamp(initialHp.Value, 1, effectiveMaxHp) : effectiveMaxHp;
            var player = new PlayerState
            {
                MaxHp = effectiveMaxHp,
                Hp = startingHp,
                BaseQiPerTurn = baseQiPerTurn,
                CardsPerTurn = cardsPerTurn,
                Insight = _insight.CurrentInsight,
            };
            _state = new CombatState(player, runtimeEnemies, new DeckZoneManager(cards), _combo, _insight, _ledger, _parry, _kungFu, _ultimate);
            _context = new CombatActionContext(State, _rng, Emit, NextSeq, CheckOutcome, () => _commandActive && _actionExecuting,
                EnqueueDerivedCore, _combo, _insight, _ledger, _parry, cardCatalog, enemyCatalog, _kungFu, _ultimate)
            {
                Resolver = _resolver,
            };

            if (_kungFu is not null)
            {
                _kungFuSubscription = _kungFu.BindToEventBus(EventBus, OnKungFuBreakthroughReady, isEliteOrBossEncounter);
            }
            _powerSubscription = BindPowerEventBusListeners();

            Emit(new CombatStartedEvent(NextSeq(), State.TurnNumber, masterSeed, effectiveMaxHp, new EnemyIdList(runtimeEnemies.Select(e => e.EnemyId))));
            foreach (var enemy in State.Enemies)
            {
                InitializeEnemyDualState(enemy);
                DeclareIntent(enemy);
            }

            // Combat-start KungFu & PermanentTrait effects
            ApplyCombatStartKungFuAndTraits();

            // Sprint 5B: Meridian & Origin Token combat-start hooks
            ApplyCombatStartOptionsHooks();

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
        bool whisperTemporarilyPlayable = card.Definition.Id == WhisperCardId && State.Player.WhisperPlayableCost0ThisTurn;
        if (card.Definition.Unplayable && !whisperTemporarilyPlayable) return Reject("This card cannot be played.");

        // Lock the effective face once before any state mutation (dual-state snapshot contract).
        var effectiveState = _insight.GetEffectiveCardState(card.Definition);
        if (GetPlayConditionRejection(card.Definition, effectiveState) is { } conditionRejection)
            return Reject(conditionRejection);
        int effectiveCost = ComputeEffectiveCardCost(card.Definition, card.TurnCostOverride ?? effectiveState.Cost, out bool discountApplies);
        if (State.Player.CurrentQi < effectiveCost) return Reject("Insufficient qi.");
        var targetError = ValidateEffectTargets(effectiveState.Effects, targetEnemyIndex);
        if (targetError is not null) return Reject(targetError);

        return RunCommand(() =>
        {
            var comboContext = _combo.EvaluateForPlay(card.Definition);
            _context!.CurrentComboContext = comboContext;
            _context.ActiveSourceCard = card.Definition;
            _context.ActiveSourceCardId = card.Definition.Id;
            _context.LastEffectTargetsHitCount = 0;
            _context.LastEffectKilledTarget = false;
            _context.LastEffectTriggeredStaggerBreak = false;
            try
            {
                if (discountApplies)
                {
                    State.Player.NextCardCostDelta = 0;
                    State.Player.NextCardCostFilterTag = null;
                }

                int costPaid = effectiveCost;
                State.Player.CurrentQi -= costPaid;
                State.Deck.Move(card, CardZone.Hand, CardZone.Limbo, "Play", Emit, NextSeq, State.TurnNumber);
                Emit(new CardPlayedEvent(NextSeq(), State.TurnNumber, card.InstanceId, card.Definition.Id, costPaid, targetEnemyIndex));

                foreach (var effect in effectiveState.Effects)
                {
                    _actions.EnqueueTail(new QueuedAction(
                        new EffectAction(effect, PlayerId, targetEnemyIndex, card.Upgraded, card.Definition.Id, card.Definition),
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

                // Trigger Sprint 3 KungFu, Power, and Ultimate cooldown hooks after card resolution.
                if (State.Outcome == CombatOutcome.Ongoing)
                {
                    TriggerPostCardPlayHooks(card.Definition, comboContext, newStage, targetEnemyIndex);
                    ResolveActions();
                }

                if (State.Deck.Limbo.Contains(card))
                {
                    bool exhaust = card.Definition.ExhaustOnPlay
                        || string.Equals(card.Definition.CardType, "POWER", StringComparison.OrdinalIgnoreCase);
                    if (exhaust)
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
                _context.ActiveSourceCard = null;
                _context.ActiveSourceCardId = null;
            }
        });
    }

    /// <summary>Casts the card equipped in 1 号独立绝学槽 without placing it into draw/hand/discard piles.</summary>
    public CommandResult CastUltimate(int? targetEnemyIndex = null)
    {
        var rejection = ValidatePlayerCommand();
        if (rejection is not null) return Reject(rejection);
        if (_ultimate is null || !_ultimate.HasUltimate || _ultimate.SlottedUltimate is null)
            return Reject("No ultimate card is equipped in the ultimate slot.");
        if (!_ultimate.IsReady)
            return Reject($"Ultimate is on cooldown ({_ultimate.CooldownRemaining} turn(s) remaining).");

        var card = _ultimate.SlottedUltimate;
        var effectiveState = _insight.GetEffectiveCardState(card);
        int effectiveCost = ComputeEffectiveCardCost(card, effectiveState.Cost, out bool discountApplies);
        if (State.Player.CurrentQi < effectiveCost) return Reject("Insufficient qi.");
        var targetError = ValidateEffectTargets(effectiveState.Effects, targetEnemyIndex);
        if (targetError is not null) return Reject(targetError);

        return RunCommand(() =>
        {
            var comboContext = _combo.EvaluateForPlay(card);
            _context!.CurrentComboContext = comboContext;
            _context.ActiveSourceCard = card;
            _context.ActiveSourceCardId = card.Id;
            _context.LastEffectTargetsHitCount = 0;
            _context.LastEffectKilledTarget = false;
            _context.LastEffectTriggeredStaggerBreak = false;
            try
            {
                if (discountApplies)
                {
                    State.Player.NextCardCostDelta = 0;
                    State.Player.NextCardCostFilterTag = null;
                }

                int costPaid = effectiveCost;
                State.Player.CurrentQi -= costPaid;
                _ultimate.OnCast();
                Emit(new UltimateCastEvent(NextSeq(), State.TurnNumber, card.Id, effectiveState.Name, costPaid, targetEnemyIndex));

                foreach (var effect in effectiveState.Effects)
                {
                    _actions.EnqueueTail(new QueuedAction(
                        new EffectAction(effect, PlayerId, targetEnemyIndex, Upgraded: false, card.Id, card),
                        0,
                        card.Id));
                }
                ResolveActions();

                int chainBefore = _combo.ChainCount;
                var (previousStage, newStage) = _combo.AdvanceAfterPlay(card, comboContext);
                if (previousStage != newStage || chainBefore != _combo.ChainCount)
                {
                    Emit(new ComboStateChangedEvent(NextSeq(), State.TurnNumber, previousStage, newStage, _combo.ChainCount, comboContext.CardRole));
                }

                if (State.Outcome == CombatOutcome.Ongoing)
                {
                    TriggerPostCardPlayHooks(card, comboContext, newStage, targetEnemyIndex, reduceUltimateCooldown: false);
                    ResolveActions();
                }
            }
            finally
            {
                _context!.CurrentComboContext = null;
                _context.ActiveSourceCard = null;
                _context.ActiveSourceCardId = null;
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
            if (burned.Count > 0)
            {
                ExecuteInline(() => _context!.OnPollutionBurnedHooks(burned.Count));
            }
            Emit(new LedgerAuditedEvent(NextSeq(), State.TurnNumber, spentGrudge, burned.Count, _ledger.AuditBonusTrueDamage, WageLedgerModule.DefaultAuditBark));

            // 《人间烟火经》：每次发动工钱账本回复 1 点真气并抽 1 张牌
            if (_context!.HasActiveKungFuNormal(KungFuManager.YanhuoKungFuId))
            {
                ExecuteInline(() =>
                {
                    _context.GainQi(1);
                    _context.DrawCards(1);
                });
            }

            // Sprint 4: Boss & Act 1 enemy Wage Ledger counter hooks (e.g., QingFeng -4 posture & suspend 平账)
            ExecuteInline(() => _context!.ExecuteLedgerAuditBossHooks());

            // Sprint 5B: enc_06_wall_iou story flag LEDGER_EXTRA_POSTURE_BREAK -> -2 posture to all living enemies
            if (_startOptions.LedgerExtraPostureBreak)
            {
                ExecuteInline(() =>
                {
                    foreach (var enemy in State.Enemies)
                    {
                        if (State.Outcome != CombatOutcome.Ongoing) return;
                        if (enemy.Hp > 0)
                        {
                            _context!.BreakPosture(enemy.EnemyId, 2);
                        }
                    }
                });
            }

            ResolveActions();
        });
    }

    /// <summary>Uses a Wuxia potion during the player's turn, emitting standard combat events.</summary>
    public CommandResult UsePotion(string potionId, int? targetEnemyIndex = null)
    {
        var rejection = ValidatePlayerCommand();
        if (rejection is not null) return Reject(rejection);
        if (!PotionCatalog.TryGet(potionId, out var potion) || potion is null)
            return Reject($"Unknown potion '{potionId}'.");
        if (potion.RequiresEnemyTarget)
        {
            if (targetEnemyIndex is null || targetEnemyIndex.Value < 0 || targetEnemyIndex.Value >= State.Enemies.Count)
                return Reject("Potion requires a valid living enemy target.");
            if (State.Enemies[targetEnemyIndex.Value].Hp <= 0)
                return Reject("Target enemy is already defeated.");
        }

        return RunCommand(() =>
        {
            ExecuteInline(() =>
            {
                switch (potion.Id)
                {
                    case PotionCatalog.IdJinChuang:
                        _context!.Heal(PlayerId, 15);
                        break;
                    case PotionCatalog.IdHuoQi:
                        _context!.GainQi(2);
                        break;
                    case PotionCatalog.IdPoJia:
                        var enemy = State.Enemies[targetEnemyIndex!.Value];
                        _context!.BreakPosture(enemy.EnemyId, 3);
                        break;
                    case PotionCatalog.IdQingXin:
                        _context!.ModifyInsight(-12);
                        _context!.DrawCards(2);
                        break;
                    case PotionCatalog.IdTieBu:
                        _context!.GainBlock(PlayerId, 12);
                        break;
                }
            });
            ResolveActions();
            CheckOutcome();
        });
    }

    public CommandResult EndPlayerTurn()
    {
        var rejection = ValidatePlayerCommand();
        if (rejection is not null) return Reject(rejection);
        return RunCommand(() =>
        {
            // Fixed end-of-turn order: 呓语 damage (truncates on defeat) -> 活卵 counters/hatching -> Sprint 3 end-of-turn hooks -> discard -> enemy turn.
            if (!ResolveHandPollutionAtEndOfTurn()) return;
            ApplyPlayerTurnEndKungFuAndPowers();
            if (State.Outcome != CombatOutcome.Ongoing) return;
            if (State.Player.TurnEndPenaltyDrawMinus1IfNoCombo && !_combo.AnyComboTriggeredThisTurn)
            {
                State.Player.NextTurnDrawDelta -= 1;
            }
            State.Player.TurnEndPenaltyDrawMinus1IfNoCombo = false;
            if (State.Player.WhispersCannotBeDiscardedThisTurn)
            {
                foreach (var card in State.Deck.Hand.ToArray())
                {
                    if (card.Definition.RetainInHand || card.Definition.Id == WhisperCardId) continue;
                    State.Deck.Move(card, CardZone.Hand, CardZone.DiscardPile, "EndTurn", Emit, NextSeq, State.TurnNumber);
                }
            }
            else
            {
                State.Deck.DiscardHand(Emit, NextSeq, State.TurnNumber);
            }
            Emit(new TurnEndedEvent(NextSeq(), State.TurnNumber, CombatSide.Player));
            ResolveActions();
            if (State.Outcome != CombatOutcome.Ongoing) return;
            RunEnemyTurn();
        });
    }

    /// <summary>Read-only pre-resolved card face for the UI: dual-state text/cost, combo highlight, targeting hint, and StS2 dynamic preview numbers.</summary>
    public EffectiveCardView GetEffectiveCardView(CardInstanceSnapshot card, int? previewTargetEnemyIndex = null)
    {
        ArgumentNullException.ThrowIfNull(card);
        _ = State; // Combat must have started.
        var definition = card.Definition;
        var effective = _insight.GetEffectiveCardState(definition);
        int effectiveCost = ComputeEffectiveCardCost(definition, card.TurnCostOverride ?? effective.Cost, out _);
        var comboRole = ComboTracker.ParseComboRole(definition.ComboRole);
        var stage = _combo.Stage;
        bool highlightOpener = comboRole == ComboRole.Opener && (stage == ComboStage.Idle || stage == ComboStage.Finished);
        bool highlightChainer = comboRole == ComboRole.Chainer && (stage == ComboStage.Opened || stage == ComboStage.Chained);
        bool highlightFinisher = comboRole == ComboRole.Finisher && stage == ComboStage.Chained;
        bool unplayable = definition.Unplayable && !(definition.Id == WhisperCardId && State.Player.WhisperPlayableCost0ThisTurn);

        var (baseDmg, previewDmg, hits, baseBlk, previewBlk, postureBreak, previewSummary, rulesDescription, keywordIds) =
            ComputeCardPreview(definition, effective, card.Upgraded, highlightFinisher, previewTargetEnemyIndex);

        string displayName = card.Upgraded ? $"{effective.Name}+" : effective.Name;

        return new EffectiveCardView(
            card.InstanceId,
            definition.Id,
            displayName,
            effective.FlavorText,
            effectiveCost,
            definition.CardType,
            comboRole,
            PostureParryResolver.ParseParryStyle(definition.ParryStyle),
            definition.IsPollution,
            unplayable,
            _insight.IsCardCorrupted(definition),
            _insight.IsCardPurifyAwakened(definition),
            highlightChainer,
            highlightFinisher,
            highlightOpener,
            RequiresEnemyTarget(effective.Effects),
            card.RuntimeCounter,
            card.Upgraded,
            previewDmg,
            baseDmg,
            hits,
            previewBlk,
            baseBlk,
            postureBreak,
            previewSummary,
            rulesDescription,
            keywordIds);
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

    private void OnKungFuBreakthroughReady(KungFuRuntimeState slot)
    {
        EnqueueDerivedCore(new MidCombatBreakthroughAction(slot), atFront: true);
    }

    private IDisposable BindPowerEventBusListeners()
    {
        // 《以疯养剑》: whenever a pollution card is drawn or injected, gain SwordIntent +1.
        var subInject = EventBus.Subscribe<CardInjectedEvent>(evt =>
        {
            if (_state is null || State.Outcome != CombatOutcome.Ongoing) return;
            if (!BuiltinDefinitions.TryGetCard(evt.CardId, _cardCatalog, out var def) || !def.IsPollution) return;
            foreach (var power in State.Player.ActivePowers.Where(p => p.PowerId == "power_yifengyangjian"))
            {
                if (power.ThenEffects is not null)
                {
                    foreach (var eff in power.ThenEffects)
                        EnqueueDerivedCore(new EffectAction(eff, PlayerId, null, power.Upgraded, power.PowerId), atFront: false);
                }
            }
        });
        var subDraw = EventBus.Subscribe<CardDrawnEvent>(evt =>
        {
            if (_state is null || State.Outcome != CombatOutcome.Ongoing) return;
            if (!BuiltinDefinitions.TryGetCard(evt.CardId, _cardCatalog, out var def) || !def.IsPollution) return;
            foreach (var power in State.Player.ActivePowers.Where(p => p.PowerId == "power_yifengyangjian"))
            {
                if (power.ThenEffects is not null)
                {
                    foreach (var eff in power.ThenEffects)
                        EnqueueDerivedCore(new EffectAction(eff, PlayerId, null, power.Upgraded, power.PowerId), atFront: false);
                }
            }
        });
        return new CompositeDisposable(subInject, subDraw);
    }

    private int ComputeEffectiveCardCost(CardDefinition definition, int baseCost, out bool discountApplies)
    {
        discountApplies = false;
        if (definition.Id == WhisperCardId && State.Player.WhisperPlayableCost0ThisTurn)
        {
            return 0;
        }
        int cost = baseCost;
        if (State.Player.NextCardCostDelta != 0)
        {
            string? tag = State.Player.NextCardCostFilterTag;
            bool matches = string.IsNullOrEmpty(tag)
                || string.Equals(definition.ComboRole, tag, StringComparison.OrdinalIgnoreCase)
                || string.Equals(definition.CardType, tag, StringComparison.OrdinalIgnoreCase)
                || string.Equals(definition.Archetype, tag, StringComparison.OrdinalIgnoreCase);
            if (matches)
            {
                discountApplies = true;
                cost = Math.Max(0, cost + State.Player.NextCardCostDelta);
            }
        }
        return cost;
    }

    private void ApplyCombatStartKungFuAndTraits()
    {
        if (_kungFu is null) return;
        ExecuteInline(() =>
        {
            // 《庄稼把式吐纳》2 重: +4 架势 (sub +2)
            if (_context!.HasActiveKungFuNormalLevel("kf_tuna", 2))
            {
                _context.GainBlock(PlayerId, _context.GetKungFuScaledValue("kf_tuna", 4));
            }
            // 《松涛剑诀》1/2 重: +1 剑意
            if (_context.HasActiveKungFuNormal("kf_songtao"))
            {
                _context.GainResource("SWORD_INTENT", _context.GetKungFuScaledValue("kf_songtao", 1));
            }
            // Permanent traits ON_COMBAT_START
            if (_kungFu.HasTrait("trait_sword_tinnitus"))
            {
                _context.InjectCard(WhisperCardId, "DRAW_PILE", 1);
            }
            if (_kungFu.HasTrait("trait_sharp_abacus"))
            {
                foreach (var targetId in _context.ResolveTargets("RANDOM_ENEMY", PlayerId, null))
                {
                    _context.ApplyDebt(targetId, 4, "TraitSharpAbacus");
                }
            }
        });
    }

    private void ApplyTurnStartKungFuAndPowers(bool isFirstTurn)
    {
        ExecuteInline(() =>
        {
            var p = State.Player;
            // Delayed next-turn status bonuses
            if (p.NextTurnGainQi > 0)
            {
                int q = p.NextTurnGainQi;
                p.NextTurnGainQi = 0;
                _context!.GainQi(q);
            }
            if (p.NextTurnStartSwordIntent > 0)
            {
                int si = p.NextTurnStartSwordIntent;
                p.NextTurnStartSwordIntent = 0;
                _context!.GainResource("SWORD_INTENT", si);
            }
            if (p.NextTurnExtraDraw > 0)
            {
                int d = p.NextTurnExtraDraw;
                p.NextTurnExtraDraw = 0;
                _context!.DrawCards(d);
            }

            if (_kungFu is not null)
            {
                if (isFirstTurn)
                {
                    // 《松涛剑诀》首回合额外抽 1 张【起手】牌
                    if (_context!.HasActiveKungFuNormal("kf_songtao"))
                    {
                        _context.PullCard("DRAW_PILE", "OPENER", 1);
                    }
                    // 《脚夫行气诀》首回合 +6 架势 & 随机敌人 +3 欠账 (sub scaled)
                    if (_context.HasActiveKungFuNormal("kf_jiaofu"))
                    {
                        _context.GainBlock(PlayerId, _context.GetKungFuScaledValue("kf_jiaofu", 6));
                        int debt = _context.GetKungFuScaledValue("kf_jiaofu", 3);
                        foreach (var targetId in _context.ResolveTargets("RANDOM_ENEMY", PlayerId, null))
                        {
                            _context.ApplyDebt(targetId, debt, "KungFuJiaofuStart");
                        }
                    }
                    if (_kungFu.HasTrait("trait_brittle_sword"))
                    {
                        _context.GainQi(1);
                    }
                    if (_kungFu.HasTrait("trait_iron_feet"))
                    {
                        _context.DrawCards(1);
                    }
                }

                // 《青城紫霞功》2 重: 每回合首张【起手】费用 -1
                if (_context!.HasActiveKungFuNormalLevel("kf_zixia", 2))
                {
                    _context.ModifyNextCardCost(-1, "OPENER");
                }
                // 《星彩食髓法》(kf_zixia alt): 每回合真气 +1，抽牌堆塞 1 张呓语
                if (_context.HasActiveKungFuAlt("kf_zixia"))
                {
                    _context.GainQi(_context.GetKungFuScaledValue("kf_zixia", 1));
                    _context.InjectCard(WhisperCardId, "DRAW_PILE", 1);
                }
                // 《松涛剑诀》2 重: 若上回合打过收势，本回合初获得 1 层剑意
                if (_context.HasActiveKungFuNormalLevel("kf_songtao", 2) && p.FinisherPlayedLastTurn)
                {
                    _context.GainResource("SWORD_INTENT", _context.GetKungFuScaledValue("kf_songtao", 1));
                }
                // 《松髓蚀骨诀》(kf_songtao alt): 回合初手中无污染则窥真 +2
                if (_context.HasActiveKungFuAlt("kf_songtao") && State.Deck.Hand.All(c => !c.Definition.IsPollution))
                {
                    _context.ModifyInsight(_context.GetKungFuScaledValue("kf_songtao", 2));
                }
            }

            // Active turn-start powers (《油盐不进》 / 《死猪不怕开水烫》)
            foreach (var power in p.ActivePowers)
            {
                power.TriggeredThisTurn = false;
                if (power.PowerId is "power_youyanbujin" or "power_youyanbujin_awaken")
                {
                    _context!.GainBlock(PlayerId, power.Value);
                }
            }
        });
    }

    private void TriggerPostCardPlayHooks(CardDefinition card, ComboContext comboContext, ComboStage newStage, int? targetEnemyIndex, bool reduceUltimateCooldown = true)
    {
        var p = State.Player;
        bool isOpener = comboContext.CardRole == ComboRole.Opener;
        bool isChainer = comboContext.CardRole == ComboRole.Chainer;
        bool isFinisher = comboContext.CardRole == ComboRole.Finisher;

        // Track 3-stage combo completion for ultimate cooldown reduction
        if (reduceUltimateCooldown && newStage == ComboStage.Finished)
        {
            _ultimate?.ReduceCooldown(1);
        }

        if (isFinisher) p.FinisherPlayedThisTurn = true;

        // Track common / commoner cards played for 《工友同心》
        if (string.Equals(card.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
        {
            p.CommonCardsPlayedThisTurn++;
        }
        if (string.Equals(card.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase))
        {
            p.CommonOrCommonerCardsPlayedThisTurn++;
        }

        // Sprint 4: Act 1 enemy card-play reactive passives
        if (_combo.CardsPlayedThisTurn >= 5)
        {
            foreach (var enemy in State.Enemies)
            {
                if (enemy.Hp > 0 && enemy.Definition.SpecialPassiveId == BossAiController.PassiveDisciplineElder)
                {
                    enemy.Strength += 2;
                    Emit(new StatusAppliedEvent(NextSeq(), State.TurnNumber, enemy.EnemyId, "STRENGTH", 2, enemy.Strength));
                }
            }
        }
        if (_insight.IsCorruptedTier && string.Equals(card.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase))
        {
            if (State.Enemies.Any(e => e.Hp > 0 && e.Definition.SpecialPassiveId == BossAiController.PassiveGatekeeper))
            {
                _actions.EnqueueTail(new QueuedAction(
                    new EffectAction(new CardEffectDefinition("INJECT_CARD", "SELF", 0, 0, cardId: WhisperCardId, zone: "DISCARD_PILE", count: 1), PlayerId),
                    1, "PASSIVE_GATEKEEPER"));
            }
        }

        // KungFu hooks on card play
        if (_kungFu is not null)
        {
            if (isOpener)
            {
                if (!p.FirstOpenerPlayedThisTurn)
                {
                    p.FirstOpenerPlayedThisTurn = true;
                    // 《青城紫霞功》1/2 重: 每回合首张起手抽 1 张牌 (辅修每2回合生效)
                    if (_context!.HasActiveKungFuNormal("kf_zixia"))
                    {
                        var slot = _kungFu.MainSlot?.Definition.Id == "kf_zixia" ? _kungFu.MainSlot : _kungFu.SubSlot;
                        if (slot is not null && (!slot.IsSubSlot || State.TurnNumber % 2 == 1))
                        {
                            _actions.EnqueueTail(new QueuedAction(new EffectAction(new CardEffectDefinition("DRAW_CARDS", "SELF", 1, 1), PlayerId), 1, "kf_zixia"));
                        }
                    }
                    // 《松髓蚀骨诀》(kf_songtao alt): 首张起手多削 1 定力
                    if (_context.HasActiveKungFuAlt("kf_songtao") && targetEnemyIndex.HasValue)
                    {
                        _actions.EnqueueTail(new QueuedAction(new EffectAction(new CardEffectDefinition("BREAK_POSTURE", "SINGLE_ENEMY", 1, 1), PlayerId, targetEnemyIndex), 1, "kf_songtao"));
                    }
                }
                // 《星彩食髓法》(kf_zixia alt): 所有起手牌额外 +1 剑意
                if (_context!.HasActiveKungFuAlt("kf_zixia"))
                {
                    _actions.EnqueueTail(new QueuedAction(new EffectAction(new CardEffectDefinition("GAIN_RESOURCE", "SELF", 1, 1, resource: "SWORD_INTENT"), PlayerId), 1, "kf_zixia"));
                }
            }

            if (isFinisher && !p.FirstFinisherPlayedThisTurn)
            {
                p.FirstFinisherPlayedThisTurn = true;
                if (_context!.HasActiveKungFuAlt("kf_songtao") && targetEnemyIndex.HasValue)
                {
                    _actions.EnqueueTail(new QueuedAction(new EffectAction(new CardEffectDefinition("BREAK_POSTURE", "SINGLE_ENEMY", 1, 1), PlayerId, targetEnemyIndex), 1, "kf_songtao"));
                }
            }

            // 《无名剑冢录》(kf_wangqing alt): 每打 1 张攻击牌窥真 +1
            if (string.Equals(card.CardType, "ATTACK", StringComparison.OrdinalIgnoreCase) && _context!.HasActiveKungFuAlt("kf_wangqing"))
            {
                _actions.EnqueueTail(new QueuedAction(new EffectAction(new CardEffectDefinition("MODIFY_INSIGHT", "SELF", 1, 1), PlayerId), 1, "kf_wangqing"));
            }
        }

        // Registered POWER hooks
        foreach (var power in p.ActivePowers.ToArray())
        {
            if (power.ThenEffects is null) continue;
            bool shouldFire = power.PowerId switch
            {
                "power_yiqiyujian" => comboContext.ChainerTriggered,
                "power_songfengjianyi" or "power_xingfengguiming" => comboContext.ChainerTriggered,
                "power_tielv" or "power_tielv_awaken" => comboContext.ChainerTriggered,
                "power_jianxintongming" or "power_suijingzhishi" => isFinisher && !power.TriggeredThisTurn,
                "power_gongyoutongxin" => !power.TriggeredThisTurn && p.CommonCardsPlayedThisTurn >= 3,
                "power_gongyoutongxin_awaken" => p.CommonOrCommonerCardsPlayedThisTurn > 0 && p.CommonOrCommonerCardsPlayedThisTurn % 3 == 0,
                _ => false,
            };

            if (!shouldFire) continue;
            power.TriggeredThisTurn = true;
            int? powerTarget = targetEnemyIndex ?? FindFirstLivingEnemyIndex();
            foreach (var eff in power.ThenEffects)
            {
                if (eff.Target is "SINGLE_ENEMY" or "ATTACKER" && powerTarget is null) continue;
                _actions.EnqueueTail(new QueuedAction(new EffectAction(eff, PlayerId, powerTarget, power.Upgraded, power.PowerId), 1, power.PowerId));
            }
        }
    }

    private void ApplyPlayerTurnEndKungFuAndPowers()
    {
        ExecuteInline(() =>
        {
            // 《人间烟火经》觉醒态: 回合末手中无污染牌时，全体敌人承受等同于其欠账层数的真伤
            if (_context!.HasActiveKungFuAlt(KungFuManager.YanhuoKungFuId)
                && State.Deck.Hand.All(c => !c.Definition.IsPollution))
            {
                foreach (var enemy in State.Enemies)
                {
                    if (State.Outcome != CombatOutcome.Ongoing) return;
                    if (enemy.Hp > 0 && enemy.Debt > 0)
                    {
                        _context.DealDamage(PlayerId, enemy.EnemyId, enemy.Debt, ignoreBlock: true, ignoreBoneArmor: true);
                    }
                }
                CheckOutcome();
                if (State.Outcome != CombatOutcome.Ongoing) return;
            }

            // 《童叟无欺·回合末加息》: 若本回合未受到伤害，全体敌人 +3 欠账
            if (!State.Player.TookDamageThisTurn && State.Player.ActivePowers.Any(p => p.PowerId == "power_tielv_awaken_end"))
            {
                foreach (var enemy in State.Enemies)
                {
                    if (enemy.Hp > 0) _context.ApplyDebt(enemy.EnemyId, 3, "PowerTielvEndTurn");
                }
            }

            // Permanent trait: trait_untainted_mortal (每回合结束窥真 -2)
            if (_kungFu is not null && _kungFu.HasTrait("trait_untainted_mortal"))
            {
                _context.ModifyInsight(-2);
            }
        });
    }

    private int? FindFirstLivingEnemyIndex()
    {
        for (int i = 0; i < State.Enemies.Count; i++)
        {
            if (State.Enemies[i].Hp > 0) return i;
        }
        return null;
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
        State.Player.FinisherPlayedLastTurn = State.Player.FinisherPlayedThisTurn;
        State.Player.FinisherPlayedThisTurn = false;
        State.Player.FirstAttackUsedThisTurn = false;
        State.Player.FirstOpenerPlayedThisTurn = false;
        State.Player.FirstFinisherPlayedThisTurn = false;
        State.Player.TookDamageThisTurn = false;
        State.Player.EnemyPollutionNegatedThisTurn = false;
        State.Player.CommonerDamageBonusThisTurn = 0;
        State.Player.ImmuneAllDamageThisTurn = false;
        State.Player.ImmunePollutionThisTurn = false;
        State.Player.NegatePollutionThisTurn = false;
        State.Player.ImmuneCostFreezeThisTurn = false;
        State.Player.NoBlockThisTurn = State.Player.NoBlockNextTurn;
        State.Player.NoBlockNextTurn = false;
        State.Player.WhisperPlayableCost0ThisTurn = false;
        State.Player.FastIntentDamageReductionThisTurn = 0;
        State.Player.WhispersCannotBeDiscardedThisTurn = false;
        State.Player.RefundSwordIntentHalfOnKillThisTurn = false;
        State.Player.FinisherKeepSwordIntentPercentThisTurn = 0;
        State.Player.IgnoreDamageCapThisTurn = false;
        State.Player.PostureBreakDebtBonusThisTurn = 0;
        State.Player.TurnEndPenaltyDrawMinus1IfNoCombo = false;
        State.Player.CommonCardsPlayedThisTurn = 0;
        State.Player.CommonOrCommonerCardsPlayedThisTurn = 0;
        State.Player.NextCardCostDelta = 0;
        State.Player.NextCardCostFilterTag = null;
        foreach (var enemy in State.Enemies) enemy.IntentInterruptedThisTurn = false;
        if (State.Player.WeakTurns > 0) State.Player.WeakTurns--;
        if (State.Player.VulnerableTurns > 0) State.Player.VulnerableTurns--;

        foreach (var c in State.Deck.DrawPile) c.TurnCostOverride = null;
        foreach (var c in State.Deck.Hand) c.TurnCostOverride = null;
        foreach (var c in State.Deck.DiscardPile) c.TurnCostOverride = null;

        if (State.TurnNumber > 1)
        {
            _ultimate?.OnTurnStart();
        }

        var previousStage = _combo.Stage;
        _combo.ResetTurn();
        _parry.ResetTurn();
        if (previousStage != ComboStage.Idle)
        {
            Emit(new ComboStateChangedEvent(NextSeq(), State.TurnNumber, previousStage, _combo.Stage, _combo.ChainCount, ComboRole.None));
        }
        _context!.CurrentComboContext = null;
        Emit(new TurnStartedEvent(NextSeq(), State.TurnNumber, CombatSide.Player, State.Player.CurrentQi));
        int extraFirstTurn = State.TurnNumber == 1 ? Math.Max(0, _startOptions.FirstTurnExtraDraw) : 0;
        int handLimitPenalty = State.Player.NextTurnHandLimitPenalty;
        State.Player.NextTurnHandLimitPenalty = 0;
        int drawCount = Math.Max(0, State.Player.CardsPerTurn + State.Player.NextTurnDrawDelta + extraFirstTurn - handLimitPenalty);
        State.Player.NextTurnDrawDelta = 0;
        State.Deck.Draw(drawCount, _rng!.DeckRng, Emit, NextSeq, State.TurnNumber);
        ApplyTurnStartKungFuAndPowers(isFirstTurn: State.TurnNumber == 1);
        BossAiController.ApplyTurnStartAuras(State, _insight, _rng!, Emit, NextSeq);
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
            if (enemy.Hp > 0)
            {
                // Sprint 4: Check Boss phase HP threshold (never interrupts player's turn; arms PendingPhaseShift).
                BossAiController.CheckPhaseThreshold(enemy);
                continue;
            }
            if (enemy.DeathRecorded) continue;
            enemy.DeathRecorded = true;
            int grudgeGain = 1;
            if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveWoodenPuppet && _insight.IsCorruptedTier && enemy.MortalBodyTurns <= 0)
            {
                grudgeGain += 2;
            }
            int applied = _ledger.AddGrudge(grudgeGain);
            Emit(new LedgerGrudgeChangedEvent(NextSeq(), State.TurnNumber, applied, _ledger.Grudge, _ledger.MaxGrudge, "EnemyKilled"));

            // Sprint 4: Corrupted Scribe Cyst bursts 2 Whispers on non-Finisher death.
            if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveScribeCyst && _insight.IsCorruptedTier && enemy.MortalBodyTurns <= 0)
            {
                bool killedByFinisher = _context?.ActiveSourceCard is { ComboRole: var role }
                    && string.Equals(role, "FINISHER", StringComparison.OrdinalIgnoreCase);
                if (!killedByFinisher)
                {
                    ExecuteInline(() => _context!.InjectCard(WhisperCardId, "DISCARD_PILE", 2));
                }
            }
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
        _kungFu?.CheckAndApplyYanhuoPermanentPurify(_insight);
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
        bool immuneWhisper = _context!.HasActiveKungFuAlt("kf_wangqing")
            || State.Player.ActivePowers.Any(p => p.PowerId == "power_youyanbujin_awaken");
        bool preventSoleWhisper = _context.HasActiveKungFuAlt("kf_tuna")
            && State.Deck.Hand.Count(c => c.Definition.Id == WhisperCardId) == 1;

        // 呓语: each copy deals 3 piercing damage; lethal damage truncates egg hatching and discard.
        if (!immuneWhisper && !preventSoleWhisper)
        {
            foreach (var card in State.Deck.Hand.ToArray())
            {
                if (State.Outcome != CombatOutcome.Ongoing) return false;
                if (card.Definition.Id != WhisperCardId) continue;
                ExecuteInline(() =>
                {
                    _context!.DealDamage(WhisperCardId, PlayerId, WhisperEndTurnDamage, ignoreBlock: true);
                    if (_startOptions.EnableWhisperInsightPressure)
                    {
                        _context!.ModifyInsight(3);
                    }
                });
                CheckOutcome();
                if (State.Outcome != CombatOutcome.Ongoing) return false;
            }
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
            enemy.HadAttackActionThisTurn = false;
            enemy.TempThorns = 0;
            enemy.ImmuneComboBonusThisTurn = false;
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

            // Sprint 4: Pending Boss phase transition triggers at start of Boss's turn (never mid-player-turn).
            if (enemy.PendingPhaseShift)
            {
                var (transitioned, newPhaseId, transitionIntent) = BossAiController.ConsumePendingPhaseTransition(enemy, _insight);
                if (transitioned)
                {
                    Emit(new BossPhaseTransitionEvent(NextSeq(), State.TurnNumber, enemy.EnemyId, newPhaseId, transitionIntent?.Name ?? newPhaseId));
                    if (transitionIntent is not null)
                    {
                        if (transitionIntent.Block > 0)
                        {
                            _actions.EnqueueTail(new QueuedAction(new EnemyBlockAction(enemy.EnemyId, transitionIntent.Block), 0, enemy.EnemyId));
                            ResolveActions();
                        }
                        if (!string.IsNullOrWhiteSpace(transitionIntent.InjectCardId) && transitionIntent.InjectCount > 0)
                        {
                            ExecuteInline(() => _context!.InjectCard(transitionIntent.InjectCardId!, transitionIntent.InjectZone, transitionIntent.InjectCount));
                        }
                        ExecuteInline(() => _context!.ExecuteEnemyUtilityIntent(enemy.EnemyId, transitionIntent));
                        ResolveActions();
                    }

                    if (State.Outcome != CombatOutcome.Ongoing || enemy.Hp <= 0) continue;
                    var phaseLoops = BossAiController.GetCurrentLoopActions(enemy);
                    enemy.IntentLoopIndex = 0;
                    enemy.CurrentIntent = _insight.GetEffectiveEnemyIntent(phaseLoops[0]);
                    DeclareIntent(enemy);
                    ResolveActions();
                    continue;
                }
            }

            var intent = enemy.CurrentIntent;
            int hits = Math.Max(1, intent.Hits);
            bool hitActionNeeded = intent.Damage > 0
                || intent.InternalInjury > 0
                || intent.PlayerWeakTurns > 0
                || intent.PlayerInsightDelta != 0
                || (!string.IsNullOrWhiteSpace(intent.InjectCardId) && intent.InjectCount > 0);
            if (hitActionNeeded)
            {
                if (intent.Damage > 0) enemy.HadAttackActionThisTurn = true;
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

            ExecuteInline(() => _context!.ExecuteEnemyUtilityIntent(enemy.EnemyId, intent));
            ResolveActions();
            if (State.Outcome != CombatOutcome.Ongoing || enemy.Hp <= 0) continue;

            AdvanceIntent(enemy);
            ResolveActions();
        }

        // Sprint 3 & 4: Enemy turn-end 「拖欠加息」 + 《算盘心法》 strong interest + Act 1 enemy end-turn passives
        if (State.Outcome == CombatOutcome.Ongoing)
        {
            ExecuteInline(() =>
            {
                foreach (var enemy in State.Enemies)
                {
                    if (enemy.Hp <= 0) continue;
                    if (enemy.Debt > 0 && !enemy.HadAttackActionThisTurn)
                    {
                        _context!.ApplyDebt(enemy.EnemyId, 2, "DebtInterest");
                    }
                    if (enemy.Block > 0 && _context!.HasActiveKungFuNormal("kf_suanpan"))
                    {
                        _context.ApplyDebt(enemy.EnemyId, _context.GetKungFuScaledValue("kf_suanpan", 2), "KungFuSuanpanInterest");
                    }
                    if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveDisciplineElder
                        && _insight.IsCorruptedTier
                        && !enemy.IsStunned
                        && enemy.Posture < enemy.MaxPosture)
                    {
                        int before = enemy.Posture;
                        enemy.Posture = Math.Min(enemy.MaxPosture, enemy.Posture + 2);
                        Emit(new PostureChangedEvent(NextSeq(), State.TurnNumber, enemy.EnemyId, enemy.Posture - before, enemy.Posture, enemy.MaxPosture));
                    }
                    enemy.AttackDownThisTurn = 0;
                    if (enemy.MortalBodyTurns > 0) enemy.MortalBodyTurns--;
                    if (enemy.WeakTurns > 0) enemy.WeakTurns--;
                }
            });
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
        var loops = BossAiController.GetCurrentLoopActions(enemy);
        int count = loops.Count;
        if (count == 0) return;
        if (!enemy.IntentLocked)
        {
            enemy.IntentLoopIndex = (enemy.IntentLoopIndex + 1) % count;
        }
        else
        {
            enemy.IntentLocked = false;
        }
        enemy.CurrentIntent = _insight.GetEffectiveEnemyIntent(loops[enemy.IntentLoopIndex]);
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
        var loops = BossAiController.GetCurrentLoopActions(enemy);
        enemy.CurrentIntent = _insight.GetEffectiveEnemyIntent(loops[0]);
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
        var loops = BossAiController.GetCurrentLoopActions(enemy);
        if (enemy.IsStunned || loops.Count == 0) return;
        var effectiveIntent = _insight.GetEffectiveEnemyIntent(loops[enemy.IntentLoopIndex % loops.Count]);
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
                case "ALL_ENEMIES":
                case "RANDOM_ENEMY":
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
            // MODIFY_INSIGHT and MODIFY_NEXT_CARD_COST may carry negative magnitudes.
            if (effect.Op is not ("MODIFY_INSIGHT" or "MODIFY_NEXT_CARD_COST") && (effect.Base < 0 || effect.Upgraded < 0)) return false;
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

    /// <summary>
    /// JSON <c>playCondition</c> is not part of the loaded card model, so the three cards that declare one
    /// are guarded structurally here to keep PlayCard in lockstep with the displayed rule text.
    /// </summary>
    private string? GetPlayConditionRejection(CardDefinition definition, CardStateDefinition effectiveState)
    {
        if (definition.Id == "qc_qingfeng" && ReferenceEquals(effectiveState, definition.NormalState))
        {
            if (!_combo.EvaluateForPlay(definition).IsFirstCardOfTurn)
                return "清风拂袖只能在本回合首张打出。";
        }
        else if (definition.Id == "qc_taixu" && ReferenceEquals(effectiveState, definition.NormalState))
        {
            if (_combo.Stage is not (ComboStage.Opened or ComboStage.Chained) && _combo.ChainCount <= 0)
                return "太虚引气只能在连招状态下打出。";
        }
        else if (definition.Id == "sj_cuikou")
        {
            if (!_combo.EvaluateForPlay(definition).ChainerTriggered)
                return "啐口吐沫只能在触发承接连招时打出。";
        }
        return null;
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

    private void ApplyCombatStartOptionsHooks()
    {
        ExecuteInline(() =>
        {
            if (_startOptions.StartingGrudge > 0)
            {
                _context!.GrantLedgerGrudge(_startOptions.StartingGrudge, "MeridianStartingGrudge");
            }

            if (string.Equals(_startOptions.OriginTokenId, "tok_qc_tassel", StringComparison.Ordinal))
            {
                _context!.GainResource("SWORD_INTENT", 1);
            }
            else if (string.Equals(_startOptions.OriginTokenId, "tok_red_contract", StringComparison.Ordinal))
            {
                _context!.GrantLedgerGrudge(1, "OriginTokenRedContract");
                var firstEnemy = State.Enemies.FirstOrDefault(e => e.Hp > 0);
                if (firstEnemy is not null)
                {
                    _context!.ApplyDebt(firstEnemy.EnemyId, 2, "OriginTokenRedContract");
                }
            }
        });
    }

    private (int BaseDamage, int PreviewDamage, int Hits, int BaseBlock, int PreviewBlock, int PostureBreak, string Summary, string RulesDescription, IReadOnlyList<string> KeywordIds)
        ComputeCardPreview(
            CardDefinition definition,
            CardStateDefinition effective,
            bool upgraded,
            bool highlightFinisher,
            int? previewTargetEnemyIndex)
    {
        _ = highlightFinisher; // combo state is resolved below from the live tracker (including opener/chainer statuses)
        var previewCtx = _combo.EvaluateForPlay(definition);
        EnemyState? target = null;
        if (previewTargetEnemyIndex is int idx && idx >= 0 && idx < State.Enemies.Count && State.Enemies[idx].Hp > 0)
        {
            target = State.Enemies[idx];
        }

        int baseDmg = 0;
        int hits = 1;
        int baseBlk = 0;
        int postureBreak = 0;
        int drawCards = 0;
        int debtApply = 0;
        int insightDelta = 0;
        int simulatedPosture = target?.Posture ?? 0;

        var damageScaler = new Func<int, int>(raw => ScalePreviewDamage(raw, definition, target));
        var blockScaler = new Func<int, int>(raw => State.Player.NoBlockThisTurn ? 0 : raw);

        CollectPreviewEffects(effective.Effects, definition, upgraded, previewCtx, target,
            ref baseDmg, ref hits, ref baseBlk, ref postureBreak, ref drawCards, ref debtApply, ref insightDelta,
            ref simulatedPosture, blockScaler);

        int previewDmg = baseDmg > 0 ? damageScaler(baseDmg) : 0;
        int previewBlk = State.Player.NoBlockThisTurn ? 0 : baseBlk;

        var parts = new List<string>(4);
        if (previewDmg > 0) parts.Add(hits > 1 ? $"伤 {previewDmg}×{hits}" : $"伤 {previewDmg}");
        if (previewBlk > 0) parts.Add($"架势 {previewBlk}");
        if (postureBreak > 0) parts.Add($"破定 {postureBreak}");
        if (debtApply > 0) parts.Add($"欠账+{debtApply}");
        if (drawCards > 0) parts.Add($"抽 {drawCards}");
        if (insightDelta != 0) parts.Add(insightDelta > 0 ? $"窥真+{insightDelta}" : $"窥真{insightDelta}");
        if (definition.ParryStyle is "SOFT" or "HARD") parts.Add(definition.ParryStyle == "SOFT" ? "柔破刚" : "刚破快");
        string summary = parts.Count > 0 ? string.Join(" · ", parts) : effective.FlavorText;

        var keywords = new HashSet<string>(StringComparer.Ordinal) { "QI" };
        if (definition.ComboRole is "OPENER" or "CHAINER" or "FINISHER") keywords.Add(definition.ComboRole);
        if (definition.ParryStyle == "SOFT") keywords.Add("SOFT_PARRY");
        else if (definition.ParryStyle == "HARD") keywords.Add("HARD_PARRY");
        if (definition.IsPollution) keywords.Add("POLLUTION");
        if (definition.ExhaustOnPlay) keywords.Add("EXHAUST");
        CollectPreviewKeywords(effective.Effects, keywords);

        bool effectiveIsAlt = definition.AltState is not null && ReferenceEquals(effective, definition.AltState);
        string rulesDesc = CardTextFormatter.FormatCardRules(
            definition,
            isCorruptedTier: effectiveIsAlt,
            upgraded: upgraded,
            damageScaler: damageScaler,
            blockScaler: blockScaler,
            currentSwordIntent: State.Player.SwordIntent,
            isChainerActive: previewCtx.ChainerTriggered,
            isFinisherActive: previewCtx.FinisherTriggered);
        return (baseDmg, previewDmg, hits, baseBlk, previewBlk, postureBreak, summary, rulesDesc, keywords.ToArray());
    }

    private void CollectPreviewEffects(
        IReadOnlyList<CardEffectDefinition>? effects,
        CardDefinition definition,
        bool upgraded,
        ComboContext previewCtx,
        EnemyState? target,
        ref int baseDmg,
        ref int hits,
        ref int baseBlk,
        ref int postureBreak,
        ref int drawCards,
        ref int debtApply,
        ref int insightDelta,
        ref int simulatedPosture,
        Func<int, int> blockScaler)
    {
        if (effects is null) return;
        foreach (var eff in effects)
        {
            if (eff is null) continue;
            int val = upgraded ? eff.Upgraded : eff.Base;
            switch ((eff.Op ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "CONDITIONAL":
                case "BRANCH_DAMAGE":
                    {
                        bool cond = EvaluatePreviewCondition(eff.Condition, previewCtx, target, simulatedPosture);
                        IReadOnlyList<CardEffectDefinition>? branch;
                        if (eff.IfTrue is { Count: > 0 } || eff.IfFalse is { Count: > 0 })
                        {
                            branch = cond ? eff.IfTrue ?? eff.Then : eff.IfFalse ?? eff.Then;
                        }
                        else
                        {
                            branch = cond ? eff.Then : null;
                        }
                        if (branch is not null)
                        {
                            CollectPreviewEffects(branch, definition, upgraded, previewCtx, target,
                                ref baseDmg, ref hits, ref baseBlk, ref postureBreak, ref drawCards, ref debtApply,
                                ref insightDelta, ref simulatedPosture, blockScaler);
                        }
                        break;
                    }
                case "DEAL_DAMAGE":
                    {
                        if (baseDmg == 0)
                        {
                            int factor = upgraded ? eff.ScaleUpgradedFactor : eff.ScaleFactor;
                            int raw = val + ComputePreviewDynamicScale(eff.ScaleBy, target, factor);
                            baseDmg = Math.Max(0, raw);
                            hits = Math.Max(1, eff.Hits);
                        }
                        break;
                    }
                case "CONSUME_RESOURCE_DAMAGE":
                    {
                        if (baseDmg == 0)
                        {
                            int perStack = upgraded ? eff.PerStackUpgradedBonus : eff.PerStackBonus;
                            bool sword = string.Equals(eff.Resource, "SWORD_INTENT", StringComparison.OrdinalIgnoreCase);
                            bool qi = string.Equals(eff.Resource, "QI", StringComparison.OrdinalIgnoreCase);
                            int currentStacks = sword ? State.Player.SwordIntent : qi ? State.Player.CurrentQi : 0;
                            baseDmg = Math.Max(0, val + currentStacks * perStack);
                            hits = Math.Max(1, eff.Hits);
                        }
                        break;
                    }
                case "CONSUME_DEBT_DAMAGE":
                    {
                        if (baseDmg == 0)
                        {
                            int perStack = upgraded ? eff.PerStackUpgradedBonus : eff.PerStackBonus;
                            int debt = target?.Debt ?? 0;
                            int consumed = debt <= 0
                                ? 0
                                : eff.RatioPercent >= 100 ? debt : (int)Math.Ceiling(debt * eff.RatioPercent / 100.0);
                            baseDmg = Math.Max(0, val + consumed * perStack);
                            hits = Math.Max(1, eff.Hits);
                        }
                        break;
                    }
                case "GAIN_BLOCK":
                case "APPLY_PARRY":
                    baseBlk += blockScaler(val);
                    break;
                case "BREAK_POSTURE":
                    {
                        int factor = upgraded ? eff.ScaleUpgradedFactor : eff.ScaleFactor;
                        int pb = Math.Max(0, val + ComputePreviewDynamicScale(eff.ScaleBy, target, factor));
                        postureBreak += pb;
                        if (target is not null) simulatedPosture = Math.Max(0, simulatedPosture - pb);
                        break;
                    }
                case "DRAW_CARDS":
                    drawCards += val;
                    break;
                case "APPLY_DEBT":
                    debtApply += val + ComputePreviewDynamicScale(eff.ScaleBy, target, upgraded ? eff.ScaleUpgradedFactor : eff.ScaleFactor);
                    break;
                case "MODIFY_INSIGHT":
                    insightDelta += val;
                    break;
            }
        }
    }

    private bool EvaluatePreviewCondition(string? condition, ComboContext previewCtx, EnemyState? target, int simulatedPosture)
        => (condition ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "IS_FIRST_CARD_OF_TURN" => previewCtx.IsFirstCardOfTurn,
            "COMBO_CHAINER_TRIGGERED" or "IS_COMBO_CHAINER" => previewCtx.ChainerTriggered,
            "COMBO_FINISHER_TRIGGERED" or "IS_COMBO_FINISHER" => previewCtx.FinisherTriggered,
            "HIT_TWO_OR_MORE_ENEMIES" => State.Enemies.Count(e => e.Hp > 0) >= 2,
            "TARGET_KILLED" => false,
            "STAGGER_BREAK_TRIGGERED" => target is { Hp: > 0 } && (target.IsStunned || simulatedPosture <= 0),
            "TARGET_HAS_BLOCK_OR_DEFEND_INTENT" => target is { Hp: > 0 }
                && (target.Block > 0
                    || target.CurrentIntent.Block > 0
                    || PostureParryResolver.ParseIntentStyle(target.CurrentIntent.Style) == IntentStyle.Buff),
            "TARGET_HAS_BLOCK" => target is { Hp: > 0, Block: > 0 },
            "TARGET_HAS_BONE_ARMOR_OR_DIVINE_STATUS" => target is { Hp: > 0 } && (target.BoneArmor > 0 || target.IsCorruptedTier),
            "TARGET_INTENT_HEAL" => target is { Hp: > 0 } && target.CurrentIntent.Name.Contains("回", StringComparison.Ordinal),
            "TARGET_INTENT_TOXIC" or "ENEMY_INTENT_HAS_POISON" => target is { Hp: > 0 }
                && (target.CurrentIntent.InternalInjury > 0 || !string.IsNullOrWhiteSpace(target.CurrentIntent.InjectCardId)),
            "NO_POLLUTION_IN_HAND" => State.Deck.Hand.All(c => !c.Definition.IsPollution),
            "SOLE_WHISPER_IN_HAND" => State.Deck.Hand.Count(c => c.Definition.Id == WhisperCardId) == 1,
            "FINISHER_PLAYED_LAST_TURN" => State.Player.FinisherPlayedLastTurn,
            _ => false,
        };

    private int ComputePreviewDynamicScale(string? scaleBy, EnemyState? target, int scaleFactor)
    {
        if (string.IsNullOrWhiteSpace(scaleBy) || scaleFactor == 0) return 0;
        int count = (scaleBy ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "HAND_COUNT" => State.Deck.Hand.Count,
            "POLLUTION_IN_HAND" => State.Deck.Hand.Count(c => c.Definition.IsPollution),
            "TARGET_DEBT" => target?.Debt ?? 0,
            "CARDS_PLAYED_THIS_TURN" => _combo.CardsPlayedThisTurn,
            "DAMAGE_TAKEN_COUNT" => State.Player.DamageTakenCountThisCombat,
            "BURNED_POLLUTION_COUNT" => State.Player.BurnedPollutionCountThisCombat,
            "COMBO_COUNT_THIS_TURN" => _combo.ChainCount,
            _ => 0,
        };
        return checked(count * scaleFactor);
    }

    /// <summary>Applies only real settlement bonuses (debt/commoner/chainer/finisher/weak/vulnerable/audit). No unconditional finisher multiplier.</summary>
    private int ScalePreviewDamage(int rawDmg, CardDefinition definition, EnemyState? target)
    {
        if (rawDmg <= 0) return 0;
        int dmg = rawDmg;
        var role = ComboTracker.ParseComboRole(definition.ComboRole);

        if (string.Equals(definition.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase))
        {
            dmg += (target?.Debt ?? 0) + State.Player.CommonerDamageBonusThisTurn;
        }
        if (role == ComboRole.Chainer && State.Player.NextChainerDamageBonus > 0)
        {
            dmg += State.Player.NextChainerDamageBonus;
        }
        if (role == ComboRole.Finisher)
        {
            if (_kungFu is not null && _kungFu.HasTrait("trait_sword_tinnitus")) dmg += 6;
            if (State.Player.ActivePowers.Any(p => p.PowerId == "power_gongyoutongxin_awaken"))
            {
                dmg += CountCommonCardsInDeck() * 2;
            }
            if (State.Player.NextFinisherDamagePercentBonus > 0)
            {
                dmg = (int)((long)dmg * (100 + State.Player.NextFinisherDamagePercentBonus) / 100);
            }
        }
        if (State.Player.WeakTurns > 0) dmg = Math.Max(1, (int)Math.Floor(dmg * 0.75));
        if (target is { Hp: > 0 } && (target.IsStunned || target.VulnerableTurns > 0))
            dmg = (int)Math.Floor(dmg * 1.5);
        if (_ledger.AuditEmpowerActive)
            dmg += _ledger.AuditBonusTrueDamage;
        return dmg;
    }

    private int CountCommonCardsInDeck()
        => State.Deck.DrawPile.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
            + State.Deck.Hand.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
            + State.Deck.DiscardPile.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
            + State.Deck.Limbo.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase));

    private static void CollectPreviewKeywords(IReadOnlyList<CardEffectDefinition>? effects, HashSet<string> keywords)
    {
        if (effects is null) return;
        foreach (var eff in effects)
        {
            if (eff is null) continue;
            switch ((eff.Op ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "GAIN_RESOURCE":
                case "CONSUME_RESOURCE_DAMAGE":
                    keywords.Add("SWORD_INTENT");
                    break;
                case "APPLY_DEBT":
                case "DOUBLE_DEBT":
                case "CONSUME_DEBT_DAMAGE":
                    keywords.Add("DEBT");
                    break;
                case "MODIFY_INSIGHT":
                    keywords.Add("INSIGHT");
                    break;
                case "BURN_POLLUTION":
                case "INJECT_CARD":
                    keywords.Add("POLLUTION");
                    break;
                case "APPLY_PARRY":
                    keywords.Add(string.Equals(eff.ParryStyle, "SOFT", StringComparison.OrdinalIgnoreCase) ? "SOFT_PARRY" : "HARD_PARRY");
                    break;
            }
            CollectPreviewKeywords(eff.Then, keywords);
            CollectPreviewKeywords(eff.IfTrue, keywords);
            CollectPreviewKeywords(eff.IfFalse, keywords);
            CollectPreviewKeywords(eff.ParryCounterEffects, keywords);
        }
    }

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
    private sealed record MidCombatBreakthroughAction(KungFuRuntimeState Slot) : ICombatAction
    {
        public void Execute(CombatActionContext context) => context.ExecuteKungFuBreakthrough(Slot);
    }

    private sealed class CompositeDisposable(params IDisposable[] disposables) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var d in disposables) d.Dispose();
        }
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
