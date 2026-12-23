using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;

namespace WenJianLu.Core.Actions;

/// <summary>Mutation capability scoped to an executing core action. Never exposes mutable state.</summary>
public sealed class CombatActionContext
{
    private readonly CombatState _state;
    private readonly RngContext _rng;
    private readonly Action<CombatEvent> _emit;
    private readonly Func<long> _nextSeq;
    private readonly Action _checkOutcome;
    private readonly Func<bool> _canMutate;
    private readonly Func<ICombatAction, bool, bool> _enqueueDerived;
    private readonly ComboTracker _combo;
    private readonly InsightService _insight;
    private readonly WageLedgerModule _ledger;
    private readonly PostureParryResolver _parry;
    private readonly KungFuManager? _kungFu;
    private readonly UltimateSlotModule? _ultimate;
    private readonly CardCatalog? _cardCatalog;
    private readonly EnemyCatalog? _enemyCatalog;

    internal CombatActionContext(CombatState state, RngContext rng, Action<CombatEvent> emit, Func<long> nextSeq,
        Action checkOutcome, Func<bool> canMutate, Func<ICombatAction, bool, bool> enqueueDerived,
        ComboTracker combo, InsightService insight, WageLedgerModule ledger, PostureParryResolver parry,
        CardCatalog? cardCatalog, EnemyCatalog? enemyCatalog,
        KungFuManager? kungFu = null, UltimateSlotModule? ultimate = null)
    {
        _state = state;
        _rng = rng;
        _emit = emit;
        _nextSeq = nextSeq;
        _checkOutcome = checkOutcome;
        _canMutate = canMutate;
        _enqueueDerived = enqueueDerived;
        _combo = combo;
        _insight = insight;
        _ledger = ledger;
        _parry = parry;
        _cardCatalog = cardCatalog;
        _enemyCatalog = enemyCatalog;
        _kungFu = kungFu;
        _ultimate = ultimate;
    }

    internal EffectResolver Resolver { get; init; } = null!;

    internal ComboContext? CurrentComboContext { get; set; }

    public string? ActiveSourceCardId { get; internal set; }

    public CardDefinition? ActiveSourceCard { get; internal set; }

    internal int LastEffectTargetsHitCount { get; set; }

    internal bool LastEffectKilledTarget { get; set; }

    internal bool LastEffectTriggeredStaggerBreak { get; set; }

    public CombatSnapshot GetSnapshot() => _state.Snapshot();

    public bool EnqueueDerivedAction(ICombatAction action, bool atFront = false)
    {
        EnsureExecuting();
        return _enqueueDerived(action, atFront);
    }

    public string ResolveTarget(string target, string sourceId, int? targetEnemyIndex) => target switch
    {
        "SELF" => sourceId,
        "SINGLE_ENEMY" when targetEnemyIndex is >= 0 && targetEnemyIndex < _state.Enemies.Count => _state.Enemies[targetEnemyIndex.Value].EnemyId,
        "ATTACKER" when targetEnemyIndex is >= 0 && targetEnemyIndex < _state.Enemies.Count => _state.Enemies[targetEnemyIndex.Value].EnemyId,
        _ => throw new InvalidOperationException($"Unsupported or unresolved effect target '{target}'."),
    };

    public IReadOnlyList<string> ResolveTargets(string target, string sourceId, int? targetEnemyIndex)
    {
        switch (target)
        {
            case "SELF":
                return [sourceId];
            case "SINGLE_ENEMY":
            case "ATTACKER":
                if (targetEnemyIndex is >= 0 && targetEnemyIndex < _state.Enemies.Count)
                {
                    return [_state.Enemies[targetEnemyIndex.Value].EnemyId];
                }
                throw new InvalidOperationException($"Unsupported or unresolved effect target '{target}'.");
            case "ALL_ENEMIES":
                return _state.Enemies.Where(e => e.Hp > 0).Select(e => e.EnemyId).ToArray();
            case "RANDOM_ENEMY":
                {
                    var living = _state.Enemies.Where(e => e.Hp > 0).ToArray();
                    if (living.Length == 0) return Array.Empty<string>();
                    int picked = _rng.AiRng.NextInt(living.Length);
                    return [living[picked].EnemyId];
                }
            default:
                throw new InvalidOperationException($"Unsupported or unresolved effect target '{target}'.");
        }
    }

    public int ComputeDynamicScale(string? scaleBy, string? targetId, int scaleFactor)
    {
        if (string.IsNullOrWhiteSpace(scaleBy) || scaleFactor == 0) return 0;
        int count = scaleBy.Trim().ToUpperInvariant() switch
        {
            "HAND_COUNT" => _state.Deck.Hand.Count,
            "POLLUTION_IN_HAND" => _state.Deck.Hand.Count(c => c.Definition.IsPollution),
            "TARGET_DEBT" => targetId is not null && targetId != "player" && TryFindEnemy(targetId, out var e) ? e!.Debt : 0,
            "CARDS_PLAYED_THIS_TURN" => _combo.CardsPlayedThisTurn,
            "DAMAGE_TAKEN_COUNT" => _state.Player.DamageTakenCountThisCombat,
            "BURNED_POLLUTION_COUNT" => _state.Player.BurnedPollutionCountThisCombat,
            "COMBO_COUNT_THIS_TURN" => _combo.ChainCount,
            _ => 0,
        };
        return checked(count * scaleFactor);
    }

    public void DealDamageToTargets(string sourceId, IReadOnlyList<string> targetIds, int baseAmount,
        string? scaleBy, int scaleFactor, bool ignoreBlock = false, bool ignoreBoneArmor = false, int hits = 1)
    {
        EnsureExecuting();
        LastEffectTargetsHitCount = 0;
        LastEffectKilledTarget = false;
        foreach (var targetId in targetIds)
        {
            if (_state.Outcome != CombatOutcome.Ongoing) return;
            int scaled = Math.Max(0, checked(baseAmount + ComputeDynamicScale(scaleBy, targetId, scaleFactor)));
            bool wasAlive = targetId != "player" && TryFindEnemy(targetId, out var pre) && pre!.Hp > 0;
            DealDamage(sourceId, targetId, scaled, ignoreBlock, ignoreBoneArmor, hits);
            if (wasAlive)
            {
                LastEffectTargetsHitCount++;
                if (TryFindEnemy(targetId, out var post) && post!.Hp <= 0)
                {
                    LastEffectKilledTarget = true;
                }
            }
        }
    }

    /// <summary>
    /// Applies one damage effect. Enemy targets follow the fixed mitigation order portal-vulnerability
    /// (×150/100) → ordinary block → bone armor → HP; <paramref name="ignoreBlock"/> / <paramref name="ignoreBoneArmor"/>
    /// skip those layers, and an armed 债契清算 empower is consumed once on the first hit of a player attack
    /// and makes that whole effect ignore block and bone armor plus adds one true-damage pulse.
    /// </summary>
    public void DealDamage(string sourceId, string targetId, int amount, bool ignoreBlock = false, bool ignoreBoneArmor = false, int hits = 1)
    {
        EnsureExecuting();
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hits);
        if (_state.Outcome != CombatOutcome.Ongoing) return;

        if (targetId == "player")
        {
            for (int hit = 0; hit < hits; hit++)
            {
                if (_state.Outcome != CombatOutcome.Ongoing) return;
                ApplyDamageToPlayer(sourceId, amount, ignoreBlock);
            }

            return;
        }

        var enemy = FindEnemy(targetId);
        bool auditTriggered = false;
        int auditBonus = 0;

        // Player-sourced attack bonuses (computed once per DealDamage effect)
        int flatAttackBonus = 0;
        int percentBonus = 0;
        if (sourceId == "player" && ActiveSourceCard is { } srcCard)
        {
            // Commoner cards gain +1 damage per Debt stack + temporary Commoner turn bonus.
            if (string.Equals(srcCard.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase))
            {
                flatAttackBonus += enemy.Debt + _state.Player.CommonerDamageBonusThisTurn;
            }

            // 《人间烟火经》: Common or Commoner cards gain +3 (main) / +1 (sub) base damage.
            flatAttackBonus += GetYanhuoBaseStatBonus(srcCard);

            // Permanent trait: trait_star_arm (+3 on first attack each turn).
            if (string.Equals(srcCard.CardType, "ATTACK", StringComparison.OrdinalIgnoreCase) && !_state.Player.FirstAttackUsedThisTurn)
            {
                _state.Player.FirstAttackUsedThisTurn = true;
                if (_kungFu is not null && _kungFu.HasTrait("trait_star_arm"))
                {
                    flatAttackBonus += 3;
                }
            }

            // Chainer damage bonus status.
            if (string.Equals(srcCard.ComboRole, "CHAINER", StringComparison.OrdinalIgnoreCase) && _state.Player.NextChainerDamageBonus > 0)
            {
                flatAttackBonus += _state.Player.NextChainerDamageBonus;
                _state.Player.NextChainerDamageBonus = 0;
            }

            // Finisher bonuses: trait_sword_tinnitus (+6), power_gongyoutongxin_awaken (+2 per common card in deck), percent bonus.
            if (string.Equals(srcCard.ComboRole, "FINISHER", StringComparison.OrdinalIgnoreCase))
            {
                if (_kungFu is not null && _kungFu.HasTrait("trait_sword_tinnitus"))
                {
                    flatAttackBonus += 6;
                }
                if (_state.Player.ActivePowers.Any(p => p.PowerId == "power_gongyoutongxin_awaken"))
                {
                    int commonCount = CountCommonCardsInDeck();
                    flatAttackBonus += commonCount * 2;
                }
                if (_state.Player.NextFinisherDamagePercentBonus > 0)
                {
                    percentBonus = _state.Player.NextFinisherDamagePercentBonus;
                    _state.Player.NextFinisherDamagePercentBonus = 0;
                }
            }
        }

        for (int hit = 0; hit < hits; hit++)
        {
            if (_state.Outcome != CombatOutcome.Ongoing || enemy.Hp <= 0) return;

            if (!auditTriggered && sourceId == "player" && _ledger.TryConsumeAuditEmpower(out var bonus))
            {
                auditTriggered = true;
                auditBonus = bonus;
            }

            int raw = Math.Max(0, checked(amount + flatAttackBonus));
            if (enemy.ImmuneComboBonusThisTurn
                && sourceId == "player"
                && ActiveSourceCard is not null
                && ActiveSourceCard.ComboRole is "CHAINER" or "FINISHER")
            {
                percentBonus = 0;
            }
            if (percentBonus > 0)
            {
                raw = (int)((long)raw * (100 + percentBonus) / 100);
            }
            if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveWoodenPuppet && _insight.IsCorruptedTier && enemy.MortalBodyTurns <= 0 && sourceId == "player")
            {
                raw = (int)((long)raw * 125 / 100);
            }
            if (enemy.VulnerableTurns > 0)
            {
                raw = (int)((long)raw * 150 / 100);
            }

            bool effectiveIgnoreBlock = ignoreBlock || auditTriggered;
            bool effectiveIgnoreBoneArmor = ignoreBoneArmor || auditTriggered;

            int blockAbsorbed = 0;
            if (!effectiveIgnoreBlock)
            {
                blockAbsorbed = Math.Min(enemy.Block, raw);
                enemy.Block -= blockAbsorbed;
            }

            int afterBlock = raw - blockAbsorbed;
            int boneAbsorbed = 0;
            if (!effectiveIgnoreBoneArmor)
            {
                boneAbsorbed = Math.Min(enemy.BoneArmor, afterBlock);
                enemy.BoneArmor -= boneAbsorbed;
            }

            int hpLoss = Math.Min(enemy.Hp, afterBlock - boneAbsorbed);
            enemy.Hp -= hpLoss;
            _emit(new DamageDealtEvent(_nextSeq(), _state.TurnNumber, sourceId, enemy.EnemyId, raw, blockAbsorbed + boneAbsorbed, hpLoss, enemy.Hp, enemy.Block));

            if (auditBonus > 0 && enemy.Hp > 0)
            {
                int trueLoss = Math.Min(enemy.Hp, auditBonus);
                enemy.Hp -= trueLoss;
                _emit(new DamageDealtEvent(_nextSeq(), _state.TurnNumber, sourceId, enemy.EnemyId, auditBonus, 0, trueLoss, enemy.Hp, enemy.Block));
                auditBonus = 0;
            }

            // Sprint 4: Act 1 enemy reactive passives on player hit
            if (sourceId == "player")
            {
                if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveAlchemyNun
                    && ActiveSourceCard is not null
                    && string.Equals(ActiveSourceCard.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase)
                    && enemy.DanFireActive
                    && enemy.MortalBodyTurns <= 0)
                {
                    enemy.DanFireActive = false;
                    enemy.TempThorns = 0;
                }

                if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveWoodenPuppet && _insight.IsCorruptedTier && enemy.MortalBodyTurns <= 0)
                {
                    ModifyInsight(2);
                }

                if (enemy.Hp > 0 && _state.Outcome == CombatOutcome.Ongoing)
                {
                    if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveAlchemyNun && enemy.DanFireActive && enemy.MortalBodyTurns <= 0)
                    {
                        ApplyStatus("player", "INTERNAL_INJURY", 2);
                    }
                    else
                    {
                        int totalThorns = enemy.Thorns + enemy.TempThorns;
                        if (totalThorns > 0)
                        {
                            ApplyDamageToPlayer(enemy.EnemyId, totalThorns, ignoreBlock: false);
                        }
                    }
                }
            }
        }
    }

    public void GainBlock(string targetId, int amount)
    {
        EnsureExecuting();
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        int total;
        if (targetId == "player")
        {
            if (_state.Player.NoBlockThisTurn) return;
            int bonus = ActiveSourceCard is not null ? GetYanhuoBaseStatBonus(ActiveSourceCard) : 0;
            int effective = checked(amount + bonus);
            total = _state.Player.Block = checked(_state.Player.Block + effective);
            _emit(new BlockGainedEvent(_nextSeq(), _state.TurnNumber, targetId, effective, total));
            return;
        }
        else
        {
            var enemy = FindEnemy(targetId);
            if (enemy.Hp == 0) return;
            total = enemy.Block = checked(enemy.Block + amount);
        }
        _emit(new BlockGainedEvent(_nextSeq(), _state.TurnNumber, targetId, amount, total));
    }

    public void DrawCards(int count)
    {
        EnsureExecuting();
        if (_state.Outcome == CombatOutcome.Ongoing && count > 0)
            _state.Deck.Draw(count, _rng.DeckRng, _emit, _nextSeq, _state.TurnNumber);
    }

    public void BreakPosture(string targetId, int amount)
    {
        EnsureExecuting();
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        if (targetId == "player") return;
        var enemy = FindEnemy(targetId);
        if (enemy.Hp <= 0) return;
        int effective = amount;
        if (ActiveSourceCard is { ComboRole: var role } && string.Equals(role, "CHAINER", StringComparison.OrdinalIgnoreCase)
            && _state.Player.NextChainerPostureBreakBonus > 0)
        {
            effective = checked(effective + _state.Player.NextChainerPostureBreakBonus);
            _state.Player.NextChainerPostureBreakBonus = 0;
        }
        var (newPosture, appliedDelta, shouldStagger) = PostureParryResolver.ApplyPostureDamage(enemy.Posture, effective, enemy.IsStunned, enemy.IsAlive);
        enemy.Posture = newPosture;
        if (shouldStagger) LastEffectTriggeredStaggerBreak = true;
        _emit(new PostureChangedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, appliedDelta, enemy.Posture, enemy.MaxPosture));
        if (appliedDelta < 0 && enemy.Hp > 0 && _state.Player.PostureBreakDebtBonusThisTurn > 0)
        {
            ApplyDebt(enemy.EnemyId, _state.Player.PostureBreakDebtBonusThisTurn, "PostureBreakDebtBonus");
        }
    }

    public void GainResource(string resource, int amount)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var name = NormalizeResource(resource);
        switch (name)
        {
            case "SWORD_INTENT":
                _state.Player.SwordIntent = checked(_state.Player.SwordIntent + amount);
                _emit(new ResourceChangedEvent(_nextSeq(), _state.TurnNumber, name, amount, _state.Player.SwordIntent));
                break;
            case "QI":
                _state.Player.CurrentQi = checked(_state.Player.CurrentQi + amount);
                _emit(new ResourceChangedEvent(_nextSeq(), _state.TurnNumber, name, amount, _state.Player.CurrentQi));
                break;
            case "SILVER":
                _state.Player.Silver = checked(_state.Player.Silver + amount);
                _emit(new ResourceChangedEvent(_nextSeq(), _state.TurnNumber, name, amount, _state.Player.Silver));
                break;
        }
    }

    public void ConsumeResourceDamage(string targetId, string resource, int baseAmount, int perStackBonus, bool ignoreBlock, bool ignoreBoneArmor)
        => ConsumeResourceDamage([targetId], resource, baseAmount, perStackBonus, ignoreBlock, ignoreBoneArmor);

    public void ConsumeResourceDamage(IReadOnlyList<string> targetIds, string resource, int baseAmount, int perStackBonus, bool ignoreBlock, bool ignoreBoneArmor)
    {
        EnsureExecuting();
        ArgumentOutOfRangeException.ThrowIfNegative(baseAmount);
        ArgumentOutOfRangeException.ThrowIfNegative(perStackBonus);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var name = NormalizeResource(resource);
        int stacks;
        int virtualBonusStacks = 0;
        int retainedStacks = 0;
        switch (name)
        {
            case "SWORD_INTENT":
                stacks = _state.Player.SwordIntent;
                if (ActiveSourceCard is not null
                    && string.Equals(ActiveSourceCard.ComboRole, "FINISHER", StringComparison.OrdinalIgnoreCase)
                    && _state.Player.FinisherKeepSwordIntentPercentThisTurn > 0)
                {
                    retainedStacks = (int)((long)stacks * _state.Player.FinisherKeepSwordIntentPercentThisTurn / 100);
                }
                _state.Player.SwordIntent = retainedStacks;
                _state.Player.LastConsumedSwordIntentStacks = stacks;
                // 《无名剑冢录》高窥真：手中每张污染牌视作额外 2 层剑意
                if (HasActiveKungFuAlt("kf_wangqing"))
                {
                    virtualBonusStacks = _state.Deck.Hand.Count(c => c.Definition.IsPollution) * 2;
                }
                break;
            case "QI":
                stacks = _state.Player.CurrentQi;
                _state.Player.CurrentQi = 0;
                break;
            default:
                stacks = 0;
                break;
        }

        if (stacks > retainedStacks)
        {
            _emit(new ResourceChangedEvent(_nextSeq(), _state.TurnNumber, name, -(stacks - retainedStacks), retainedStacks));
        }

        int effectivePerStack = perStackBonus;
        if (name == "SWORD_INTENT"
            && ActiveSourceCard is not null
            && string.Equals(ActiveSourceCard.ComboRole, "FINISHER", StringComparison.OrdinalIgnoreCase))
        {
            int wangqingBonus = GetWangqingFinisherIntentBonus();
            if (wangqingBonus > effectivePerStack)
            {
                effectivePerStack = wangqingBonus;
            }
        }

        int total = checked(baseAmount + (stacks + virtualBonusStacks) * effectivePerStack);
        LastEffectTargetsHitCount = 0;
        LastEffectKilledTarget = false;
        foreach (var targetId in targetIds)
        {
            if (_state.Outcome != CombatOutcome.Ongoing) return;
            bool wasAlive = targetId != "player" && TryFindEnemy(targetId, out var pre) && pre!.Hp > 0;
            DealDamage("player", targetId, total, ignoreBlock, ignoreBoneArmor);
            if (wasAlive)
            {
                LastEffectTargetsHitCount++;
                if (TryFindEnemy(targetId, out var post) && post!.Hp <= 0)
                {
                    LastEffectKilledTarget = true;
                }
            }
        }
    }

    public void ApplyParry(string targetId, string? parryStyle, int blockAmount, int counterReflectPercent,
        IReadOnlyList<CardEffectDefinition>? counterEffects, string sourceId)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var style = PostureParryResolver.ParseParryStyle(parryStyle);
        if (blockAmount > 0) GainBlock(targetId, blockAmount);
        if (style is ParryStyle.Soft or ParryStyle.Hard)
        {
            var sourceCardId = !string.IsNullOrWhiteSpace(ActiveSourceCardId) ? ActiveSourceCardId! : sourceId;
            _parry.RegisterParry(style, sourceCardId, counterReflectPercent, counterEffects);
            _emit(new ParryStanceAppliedEvent(_nextSeq(), _state.TurnNumber, style, sourceCardId));
        }
    }

    public void ModifyInsight(int delta)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        if (delta < 0 && _state.Player.PreventInsightReductionCombat) return;
        int effectiveDelta = delta;
        if (effectiveDelta > 0 && HasActiveKungFuAlt("kf_tuna"))
        {
            effectiveDelta /= 2;
        }
        var result = _insight.ModifyInsight(effectiveDelta);
        _state.Player.Insight = _insight.CurrentInsight;
        _emit(new InsightChangedEvent(_nextSeq(), _state.TurnNumber, result.AppliedDelta, result.OldInsight, result.NewInsight, _insight.Threshold));
        _kungFu?.CheckAndApplyYanhuoPermanentPurify(_insight);
    }

    public void InjectCard(string cardId, string? zoneName, int count)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        if (count <= 0) return;
        var definition = BuiltinDefinitions.GetCard(cardId, _cardCatalog);
        if (definition.IsPollution)
        {
            if (_state.Player.ImmunePollutionThisTurn || _state.Player.NegatePollutionThisTurn)
            {
                return;
            }

            if (_state.Phase == CombatPhase.EnemyTurn && !_state.Player.EnemyPollutionNegatedThisTurn && HasActiveKungFuAlt("kf_jiaofu"))
            {
                _state.Player.EnemyPollutionNegatedThisTurn = true;
                foreach (var enemy in _state.Enemies)
                {
                    if (enemy.Hp > 0) ApplyDebt(enemy.EnemyId, 3, "KungFuJiaofuNegate");
                }
                return;
            }
        }

        var zone = BuiltinDefinitions.ParseCardZone(zoneName);
        for (int i = 0; i < count; i++)
        {
            _state.Deck.InjectCard(definition, zone, _emit, _nextSeq, _state.TurnNumber);
        }
    }

    public IReadOnlyList<CardInstance> BurnPollutionInHand(int? maxCount, IReadOnlyList<string>? cardIdFilter, string sourceReason)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return Array.Empty<CardInstance>();
        var burned = _state.Deck.BurnPollutionInHand(_emit, _nextSeq, _state.TurnNumber, sourceReason, maxCount, cardIdFilter);
        if (burned.Count > 0)
        {
            OnPollutionBurnedHooks(burned.Count);
        }
        return burned;
    }

    internal void OnPollutionBurnedHooks(int burnedCount)
    {
        _state.Player.BurnedPollutionCountThisCombat += burnedCount;
        if (HasActiveKungFuAlt("kf_suanpan"))
        {
            int debtPerBurn = GetKungFuScaledValue("kf_suanpan", 4);
            foreach (var enemy in _state.Enemies)
            {
                if (enemy.Hp > 0) ApplyDebt(enemy.EnemyId, debtPerBurn * burnedCount, "KungFuSuanpanBurn");
            }
        }
        var burnPower = _state.Player.ActivePowers.FirstOrDefault(p => p.PowerId == "power_youyanbujin_awaken_burn");
        if (burnPower is not null)
        {
            GainBlock("player", burnPower.Value * burnedCount);
            foreach (var enemy in _state.Enemies)
            {
                if (enemy.Hp > 0) ApplyDebt(enemy.EnemyId, 2 * burnedCount, "PowerYouyanbujinBurn");
            }
        }
    }

    // ---- Sprint 3 Action Operations ----

    public void ApplyDebt(string targetId, int amount, string reason = "CardEffect")
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || amount <= 0 || targetId == "player") return;
        var enemy = FindEnemy(targetId);
        if (enemy.Hp <= 0) return;

        int bonus = 0;
        if (reason == "CardEffect" && HasActiveKungFuNormal("kf_suanpan"))
        {
            bonus = GetKungFuScaledValue("kf_suanpan", 1);
        }
        int delta = checked(amount + bonus);
        enemy.Debt = checked(enemy.Debt + delta);
        _emit(new DebtAccruedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, delta, enemy.Debt, reason));
    }

    public void DoubleDebt(string targetId, string reason = "DoubleDebt")
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || targetId == "player") return;
        var enemy = FindEnemy(targetId);
        if (enemy.Hp <= 0 || enemy.Debt <= 0) return;

        int delta = enemy.Debt;
        enemy.Debt = checked(enemy.Debt + delta);
        _emit(new DebtAccruedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, delta, enemy.Debt, reason));
    }

    public void ConsumeDebtDamage(IReadOnlyList<string> targetIds, int baseAmount, int perStackBonus,
        int ratioPercent, bool ignoreBlock, bool ignoreBoneArmor, int healPerStack, int postureBreakPerStacks, int qiPerStacks)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        LastEffectTargetsHitCount = 0;
        LastEffectKilledTarget = false;

        int totalConsumedAllTargets = 0;
        foreach (var targetId in targetIds)
        {
            if (_state.Outcome != CombatOutcome.Ongoing || targetId == "player") continue;
            var enemy = FindEnemy(targetId);
            if (enemy.Hp <= 0) continue;

            int debt = enemy.Debt;
            int consumed = 0;
            if (debt > 0)
            {
                if (ratioPercent >= 100)
                {
                    int retain = 0;
                    if (ActiveSourceCard is not null
                        && string.Equals(ActiveSourceCard.ComboRole, "FINISHER", StringComparison.OrdinalIgnoreCase)
                        && HasActiveKungFuNormalLevel("kf_suanpan", 2))
                    {
                        retain = (int)Math.Ceiling(debt * 0.30);
                    }
                    consumed = Math.Max(0, debt - retain);
                }
                else if (ratioPercent > 0)
                {
                    consumed = (int)Math.Ceiling(debt * ratioPercent / 100.0);
                }

                if (consumed > 0)
                {
                    enemy.Debt -= consumed;
                    totalConsumedAllTargets += consumed;
                    _emit(new DebtAccruedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, -consumed, enemy.Debt, "ConsumeDebt"));
                }
            }

            int totalDamage = Math.Max(0, checked(baseAmount + consumed * perStackBonus));
            bool wasAlive = enemy.Hp > 0;
            if (totalDamage > 0)
            {
                DealDamage("player", enemy.EnemyId, totalDamage, ignoreBlock, ignoreBoneArmor);
            }
            if (wasAlive)
            {
                LastEffectTargetsHitCount++;
                if (enemy.Hp <= 0) LastEffectKilledTarget = true;
            }

            if (postureBreakPerStacks > 0 && consumed >= postureBreakPerStacks && enemy.Hp > 0)
            {
                BreakPosture(enemy.EnemyId, consumed / postureBreakPerStacks);
            }
        }

        if (healPerStack > 0 && totalConsumedAllTargets > 0)
        {
            Heal("player", totalConsumedAllTargets * healPerStack);
        }
        if (qiPerStacks > 0 && totalConsumedAllTargets >= qiPerStacks)
        {
            GainQi(totalConsumedAllTargets / qiPerStacks);
        }
    }

    public void Heal(string targetId, int amount, int maxTriggersPerCombat = 0)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || amount <= 0) return;
        if (targetId == "player")
        {
            if (HasActiveKungFuAlt("kf_wangqing")) return;
            if (maxTriggersPerCombat > 0 && !string.IsNullOrEmpty(ActiveSourceCardId))
            {
                _state.Player.HealTriggersByCardId.TryGetValue(ActiveSourceCardId!, out int used);
                if (used >= maxTriggersPerCombat) return;
                _state.Player.HealTriggersByCardId[ActiveSourceCardId!] = used + 1;
            }

            int oldHp = _state.Player.Hp;
            _state.Player.Hp = Math.Min(_state.Player.MaxHp, _state.Player.Hp + amount);
            int healed = _state.Player.Hp - oldHp;
            if (healed > 0)
            {
                _emit(new ResourceChangedEvent(_nextSeq(), _state.TurnNumber, "HP", healed, _state.Player.Hp));
            }
        }
    }

    public void GainQi(int amount)
    {
        if (amount <= 0) return;
        GainResource("QI", amount);
    }

    public void ModifyNextCardCost(int costDelta, string? filterTag)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        _state.Player.NextCardCostDelta += costDelta;
        if (!string.IsNullOrWhiteSpace(filterTag))
        {
            _state.Player.NextCardCostFilterTag = filterTag.Trim().ToUpperInvariant();
        }
    }

    public void PullCard(string? zoneName, string? filterTag, int count, int costDelta = 0)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || count <= 0) return;
        var sourceZone = BuiltinDefinitions.ParseCardZone(zoneName);
        if (sourceZone is not (CardZone.DrawPile or CardZone.DiscardPile))
        {
            sourceZone = CardZone.DrawPile;
        }

        string? tag = string.IsNullOrWhiteSpace(filterTag) ? null : filterTag.Trim().ToUpperInvariant();
        int pulled = 0;
        for (int i = 0; i < count; i++)
        {
            if (_state.Deck.Hand.Count >= _state.Deck.HandCap) break;
            var sourceList = sourceZone == CardZone.DrawPile ? _state.Deck.DrawPile : _state.Deck.DiscardPile;
            CardInstance? match = sourceList.FirstOrDefault(c => MatchesPullTag(c.Definition, tag));
            if (match is null) break;
            _state.Deck.Move(match, sourceZone, CardZone.Hand, "PullCard", _emit, _nextSeq, _state.TurnNumber);
            pulled++;
        }

        if (pulled > 0 && costDelta != 0)
        {
            ModifyNextCardCost(costDelta, tag);
        }
    }

    public void DiscardCards(int count, IReadOnlyList<CardEffectDefinition>? thenEffects, string sourceId, int? targetEnemyIndex, bool upgraded)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || count <= 0) return;
        var handCandidates = _state.Deck.Hand.AsEnumerable();
        if (_state.Player.WhispersCannotBeDiscardedThisTurn)
        {
            handCandidates = handCandidates.Where(c => c.Definition.Id != "pol_whisper");
        }
        var candidates = handCandidates
            .OrderByDescending(c => c.Definition.IsPollution)
            .Take(count)
            .ToArray();
        foreach (var card in candidates)
        {
            _state.Deck.Move(card, CardZone.Hand, CardZone.DiscardPile, "Discard", _emit, _nextSeq, _state.TurnNumber);
        }

        if (candidates.Length > 0 && thenEffects is not null)
        {
            for (int i = thenEffects.Count - 1; i >= 0; i--)
            {
                EnqueueDerivedAction(new EffectAction(thenEffects[i], sourceId, targetEnemyIndex, upgraded, ActiveSourceCardId), atFront: true);
            }
        }
    }

    public void CleanseSelfDebuff(int count)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || count <= 0) return;
        int remaining = count;
        if (_state.Player.InternalInjury > 0 && remaining > 0)
        {
            int remove = Math.Min(_state.Player.InternalInjury, remaining);
            _state.Player.InternalInjury -= remove;
            remaining -= remove;
        }
        if (_state.Player.WeakTurns > 0 && remaining > 0)
        {
            int remove = Math.Min(_state.Player.WeakTurns, remaining);
            _state.Player.WeakTurns -= remove;
            remaining -= remove;
        }
        if (_state.Player.VulnerableTurns > 0 && remaining > 0)
        {
            int remove = Math.Min(_state.Player.VulnerableTurns, remaining);
            _state.Player.VulnerableTurns -= remove;
        }
    }

    public void RegisterPower(string powerId, string powerName, int value, IReadOnlyList<CardEffectDefinition>? thenEffects, bool upgraded)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        ArgumentException.ThrowIfNullOrWhiteSpace(powerId);
        var state = new RegisteredPowerState(powerId, string.IsNullOrWhiteSpace(powerName) ? powerId : powerName, value, thenEffects, upgraded);
        _state.Player.ActivePowers.Add(state);
        _emit(new PowerRegisteredEvent(_nextSeq(), _state.TurnNumber, state.PowerId, state.PowerName));
    }

    public void GrantLedgerGrudge(int amount, string reason = "CardEffect")
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || amount <= 0) return;
        int applied = _ledger.AddGrudge(amount);
        _emit(new LedgerGrudgeChangedEvent(_nextSeq(), _state.TurnNumber, applied, _ledger.Grudge, _ledger.MaxGrudge, reason));
    }

    public void BreakAllBlock(string targetId, int capAmount, bool includeBoneArmor)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing || targetId == "player") return;
        var enemy = FindEnemy(targetId);
        if (enemy.Hp <= 0) return;
        if (enemy.Block > 0)
        {
            enemy.Block = capAmount > 0 ? Math.Max(0, enemy.Block - capAmount) : 0;
        }
        if (includeBoneArmor && enemy.BoneArmor > 0)
        {
            enemy.BoneArmor = 0;
        }
    }

    public void ExecuteKungFuBreakthrough(KungFuRuntimeState slot)
    {
        EnsureExecuting();
        if (_kungFu is null || _state.Outcome != CombatOutcome.Ongoing) return;
        if (_kungFu.CommitBreakthrough(slot))
        {
            string name = _kungFu.GetEffectiveName(slot, _insight);
            _emit(new KungFuBreakthroughEvent(_nextSeq(), _state.TurnNumber, slot.Definition.Id, name, slot.Level, slot.IsSubSlot));
        }
    }

    public void ExecuteFreeAuditLedger(string reason)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var burned = _state.Deck.BurnPollutionInHand(_emit, _nextSeq, _state.TurnNumber, reason);
        if (burned.Count > 0) OnPollutionBurnedHooks(burned.Count);
        _emit(new LedgerAuditedEvent(_nextSeq(), _state.TurnNumber, 0, burned.Count, _ledger.AuditBonusTrueDamage, WageLedgerModule.DefaultAuditBark));
    }

    public void ApplyStatus(string targetId, string status, int delta)
    {
        EnsureExecuting();
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var normalized = status.Trim().ToUpperInvariant();
        if (targetId == "player")
        {
            int playerTotal = delta;
            switch (normalized)
            {
                case "INTERNAL_INJURY":
                    _state.Player.InternalInjury += delta;
                    playerTotal = _state.Player.InternalInjury;
                    break;
                case "WEAK":
                    _state.Player.WeakTurns += delta;
                    playerTotal = _state.Player.WeakTurns;
                    break;
                case "VULNERABLE":
                    _state.Player.VulnerableTurns += delta;
                    playerTotal = _state.Player.VulnerableTurns;
                    break;
                case "KEEP_CHAIN_ON_DEFEND_THIS_TURN":
                    _combo.EnableKeepChainOnDefend();
                    break;
                case "FINISHER_KEEPS_CHAIN_THIS_TURN":
                    _combo.EnablePreserveFirstFinisher();
                    break;
                case "COMMONER_DAMAGE_BONUS_THIS_TURN":
                    _state.Player.CommonerDamageBonusThisTurn += delta;
                    playerTotal = _state.Player.CommonerDamageBonusThisTurn;
                    break;
                case "NEXT_CHAINER_DAMAGE_BONUS":
                    _state.Player.NextChainerDamageBonus += delta;
                    playerTotal = _state.Player.NextChainerDamageBonus;
                    break;
                case "NEXT_CHAINER_POSTURE_BREAK_BONUS":
                    _state.Player.NextChainerPostureBreakBonus += delta;
                    playerTotal = _state.Player.NextChainerPostureBreakBonus;
                    break;
                case "NEXT_FINISHER_DAMAGE_PERCENT_BONUS":
                    _state.Player.NextFinisherDamagePercentBonus += delta;
                    playerTotal = _state.Player.NextFinisherDamagePercentBonus;
                    break;
                case "IMMUNE_ALL_DAMAGE_THIS_TURN":
                    _state.Player.ImmuneAllDamageThisTurn = true;
                    break;
                case "IMMUNE_POLLUTION_1T":
                    _state.Player.ImmunePollutionThisTurn = true;
                    break;
                case "NEGATE_POLLUTION_TURN":
                    _state.Player.NegatePollutionThisTurn = true;
                    break;
                case "IMMUNE_COST_FREEZE_TURN":
                    _state.Player.ImmuneCostFreezeThisTurn = true;
                    break;
                case "NO_BLOCK_NEXT_TURN":
                    _state.Player.NoBlockNextTurn = true;
                    break;
                case "NEXT_TURN_EXTRA_DRAW":
                    _state.Player.NextTurnExtraDraw += delta;
                    playerTotal = _state.Player.NextTurnExtraDraw;
                    break;
                case "NEXT_TURN_GAIN_QI":
                    _state.Player.NextTurnGainQi += delta;
                    playerTotal = _state.Player.NextTurnGainQi;
                    break;
                case "NEXT_TURN_START_SWORD_INTENT":
                    _state.Player.NextTurnStartSwordIntent += delta;
                    playerTotal = _state.Player.NextTurnStartSwordIntent;
                    break;
                case "PREVENT_INSIGHT_REDUCTION_COMBAT":
                    _state.Player.PreventInsightReductionCombat = true;
                    break;
                case "WHISPER_PLAYABLE_COST_0_THIS_TURN":
                    _state.Player.WhisperPlayableCost0ThisTurn = true;
                    break;
                case "RESET_EGG_HATCH_TIMER":
                    foreach (var card in _state.Deck.Hand)
                    {
                        if (card.Definition.Id == "pol_egg") card.ResetRuntimeCounter();
                    }
                    break;
                case "FAST_INTENT_DAMAGE_REDUCTION_1T":
                    _state.Player.FastIntentDamageReductionThisTurn += delta;
                    playerTotal = _state.Player.FastIntentDamageReductionThisTurn;
                    break;
                case "NEXT_CARDS_COUNT_AS_OPENER":
                    if (delta > 0) _combo.AddNextCardsAsOpener(delta);
                    playerTotal = _combo.NextCardsAsOpenerCount;
                    break;
                case "NEXT_CARDS_COUNT_AS_CHAINER":
                    if (delta > 0) _combo.AddNextCardsAsChainer(delta);
                    playerTotal = _combo.NextCardsAsChainerCount;
                    break;
                case "WHISPERS_CANNOT_BE_DISCARDED_THIS_TURN":
                    _state.Player.WhispersCannotBeDiscardedThisTurn = true;
                    break;
                case "TURN_END_PENALTY_DRAW_MINUS_1_IF_NO_COMBO":
                    _state.Player.TurnEndPenaltyDrawMinus1IfNoCombo = true;
                    break;
                case "NEXT_TURN_HAND_LIMIT_MINUS_2":
                    _state.Player.NextTurnHandLimitPenalty += Math.Max(1, delta);
                    playerTotal = _state.Player.NextTurnHandLimitPenalty;
                    break;
                case "REFUND_SWORD_INTENT_HALF_ON_KILL":
                    _state.Player.RefundSwordIntentHalfOnKillThisTurn = true;
                    if (LastEffectKilledTarget && _state.Player.LastConsumedSwordIntentStacks > 0)
                    {
                        int refund = (_state.Player.LastConsumedSwordIntentStacks + 1) / 2;
                        GainResource("SWORD_INTENT", refund);
                    }
                    playerTotal = _state.Player.SwordIntent;
                    break;
                case "FINISHER_KEEP_SWORD_INTENT_PERCENT":
                    _state.Player.FinisherKeepSwordIntentPercentThisTurn =
                        Math.Max(_state.Player.FinisherKeepSwordIntentPercentThisTurn, delta);
                    playerTotal = _state.Player.FinisherKeepSwordIntentPercentThisTurn;
                    break;
                case "IGNORE_DAMAGE_CAP_THIS_TURN":
                    _state.Player.IgnoreDamageCapThisTurn = true;
                    break;
                case "POSTURE_BREAK_DEBT_BONUS_THIS_TURN":
                    _state.Player.PostureBreakDebtBonusThisTurn += Math.Max(1, delta);
                    playerTotal = _state.Player.PostureBreakDebtBonusThisTurn;
                    break;
            }
            _emit(new StatusAppliedEvent(_nextSeq(), _state.TurnNumber, "player", normalized, delta, playerTotal));
            return;
        }

        var enemy = FindEnemy(targetId);
        if (enemy.Hp <= 0) return;
        int total = delta;
        switch (normalized)
        {
            case "INTERNAL_INJURY":
                enemy.InternalInjury += delta;
                total = enemy.InternalInjury;
                break;
            case "VULNERABLE":
                enemy.VulnerableTurns += delta;
                total = enemy.VulnerableTurns;
                break;
            case "WEAK":
                enemy.WeakTurns += delta;
                total = enemy.WeakTurns;
                break;
            case "ATTACK_DOWN_THIS_TURN":
                enemy.AttackDownThisTurn += delta;
                total = enemy.AttackDownThisTurn;
                break;
            case "INTENT_LOCKED":
                enemy.IntentLocked = true;
                total = 1;
                break;
            case "DIVINE_COUNT":
                {
                    int dispel = Math.Max(1, delta);
                    if (enemy.DivineCount > 0)
                    {
                        enemy.DivineCount = Math.Max(0, enemy.DivineCount - dispel);
                        total = enemy.DivineCount;
                    }
                    else if (!string.IsNullOrWhiteSpace(enemy.ActiveAuraId) && enemy.AuraSuspendedTurns == 0)
                    {
                        enemy.AuraSuspendedTurns = 1;
                        total = 0;
                        _emit(new BossAuraChangedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, enemy.ActiveAuraId!, false, 1));
                    }
                    else if (enemy.DanFireActive)
                    {
                        enemy.DanFireActive = false;
                        enemy.TempThorns = 0;
                        total = 0;
                    }
                    else
                    {
                        total = 0;
                    }
                    break;
                }
            case "CONVERT_HEAL_INTENT_TO_DEBT":
                {
                    if (enemy.CurrentIntent.Name.Contains("回", StringComparison.Ordinal))
                    {
                        enemy.HealIntentConvertedToDebt = true;
                        int converted = Math.Max(1, delta);
                        enemy.CurrentIntent = new EnemyIntentDefinition(enemy.CurrentIntent.Name, enemy.CurrentIntent.Style, 0, 0);
                        ApplyDebt(enemy.EnemyId, converted, "ConvertHealIntentToDebt");
                        total = converted;
                    }
                    else
                    {
                        total = 0;
                    }
                    break;
                }
            case "INTERRUPT_CHANT_OR_CHARGE":
                {
                    if (IsChantOrChargeIntent(enemy.CurrentIntent))
                    {
                        enemy.IntentInterruptedThisTurn = true;
                        enemy.CurrentIntent = new EnemyIntentDefinition("读条被打断", "BUFF", 0, 0);
                        total = 1;
                        _emit(new EnemyIntentDeclaredEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId,
                            enemy.CurrentIntent.Name, enemy.CurrentIntent.Style, 0, 0));
                    }
                    else
                    {
                        total = 0;
                    }
                    break;
                }
            case "MORTAL_BODY":
                enemy.MortalBodyTurns = Math.Max(enemy.MortalBodyTurns, Math.Max(1, delta));
                total = enemy.MortalBodyTurns;
                break;
        }

        _emit(new StatusAppliedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, normalized, delta, total));
    }

    public bool EvaluateCondition(string? condition, int? targetEnemyIndex)
    {
        EnsureExecuting();
        switch ((condition ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "IS_FIRST_CARD_OF_TURN":
                return CurrentComboContext?.IsFirstCardOfTurn ?? _combo.CardsPlayedThisTurn == 0;
            case "COMBO_CHAINER_TRIGGERED":
                return CurrentComboContext?.ChainerTriggered ?? false;
            case "COMBO_FINISHER_TRIGGERED":
                return CurrentComboContext?.FinisherTriggered ?? false;
            case "HIT_TWO_OR_MORE_ENEMIES":
                return LastEffectTargetsHitCount >= 2;
            case "TARGET_KILLED":
                return LastEffectKilledTarget;
            case "STAGGER_BREAK_TRIGGERED":
                return LastEffectTriggeredStaggerBreak
                    || (TryGetIndexedEnemy(targetEnemyIndex, out var stagTarget) && (stagTarget!.IsStunned || stagTarget.Posture == 0));
            case "TARGET_HAS_BLOCK_OR_DEFEND_INTENT":
                if (!TryGetIndexedEnemy(targetEnemyIndex, out var enemy)) return false;
                return enemy!.Block > 0
                    || enemy.CurrentIntent.Block > 0
                    || PostureParryResolver.ParseIntentStyle(enemy.CurrentIntent.Style) == IntentStyle.Buff;
            case "TARGET_HAS_BLOCK":
                return TryGetIndexedEnemy(targetEnemyIndex, out var blkEnemy) && blkEnemy!.Block > 0;
            case "TARGET_HAS_BONE_ARMOR_OR_DIVINE_STATUS":
                return TryGetIndexedEnemy(targetEnemyIndex, out var boneEnemy) && (boneEnemy!.BoneArmor > 0 || boneEnemy.IsCorruptedTier);
            case "TARGET_INTENT_HEAL":
                return TryGetIndexedEnemy(targetEnemyIndex, out var healEnemy) && healEnemy!.CurrentIntent.Name.Contains("回", StringComparison.Ordinal);
            case "TARGET_INTENT_TOXIC":
            case "ENEMY_INTENT_HAS_POISON":
                return TryGetIndexedEnemy(targetEnemyIndex, out var toxEnemy)
                    && (toxEnemy!.CurrentIntent.InternalInjury > 0 || !string.IsNullOrWhiteSpace(toxEnemy.CurrentIntent.InjectCardId));
            case "NO_POLLUTION_IN_HAND":
                return _state.Deck.Hand.All(c => !c.Definition.IsPollution);
            case "SOLE_WHISPER_IN_HAND":
                return _state.Deck.Hand.Count(c => c.Definition.Id == "pol_whisper") == 1;
            case "FINISHER_PLAYED_LAST_TURN":
                return _state.Player.FinisherPlayedLastTurn;
            default:
                return false;
        }
    }

    /// <summary>Stagger break interrupt: cancels the intent, stuns, marks vulnerable, feeds grudge and rolls high-insight self-damage.</summary>
    public void ExecuteStaggerBreak(string enemyId)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var enemy = FindEnemy(enemyId);
        if (enemy.Hp <= 0 || enemy.IsStunned)
        {
            enemy.StaggerBreakQueued = false;
            return;
        }

        enemy.StaggerBreakQueued = false;
        var cancelledIntentName = enemy.CurrentIntent.Name;
        enemy.IsStunned = true;
        enemy.VulnerableTurns = Math.Max(enemy.VulnerableTurns, 1);
        enemy.CurrentIntent = new EnemyIntentDefinition("门户大开 · 眩晕", "BUFF", 0, 0);
        _emit(new StaggerBreakTriggeredEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, cancelledIntentName, enemy.VulnerableTurns));

        var applied = _ledger.AddGrudge(1);
        _emit(new LedgerGrudgeChangedEvent(_nextSeq(), _state.TurnNumber, applied, _ledger.Grudge, _ledger.MaxGrudge, "StaggerBreak"));

        // Sprint 3: Stagger break reduces Ultimate cooldown by 1.
        _ultimate?.ReduceCooldown(1);

        // Sprint 3: 《太上忘情剑典》2 重: +3 SwordIntent on stagger break.
        if (HasActiveKungFuNormalLevel("kf_wangqing", 2))
        {
            GainResource("SWORD_INTENT", GetKungFuScaledValue("kf_wangqing", 3));
        }

        // Sprint 3: 《人间烟火经》2 重: free AuditLedger without spending grudge.
        if (HasActiveKungFuNormalLevel("kf_yanhuo", 2))
        {
            ExecuteFreeAuditLedger("KungFuYanhuoStaggerAudit");
        }

        // Sprint 4: Boss XuanJiZi stagger break blinds eye for 2 turns, clears thorns & StarGaze, and grants +2 Qi!
        if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveXuanJiZi && enemy.MortalBodyTurns <= 0)
        {
            enemy.BlindedTurns = 2;
            enemy.TempThorns = 0;
            if (enemy.ActiveAuraId == BossAiController.AuraStarGaze)
            {
                enemy.AuraSuspendedTurns = Math.Max(enemy.AuraSuspendedTurns, 2);
                _emit(new BossAuraChangedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, enemy.ActiveAuraId, false, enemy.AuraSuspendedTurns));
            }
            GainQi(2);
            _emit(new BossSpecialHookTriggeredEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, "XUANJIZI_BLIND_EYE",
                "戳瞎裂穹独眼：清除反震与星光凝视 2 回合，回复 2 点真气！"));
        }

        if (_insight.IsCorruptedTier && enemy.Definition.OnStaggerBreakSelfDamage > 0)
        {
            DealDamage(enemy.EnemyId, "player", enemy.Definition.OnStaggerBreakSelfDamage, ignoreBlock: true);
        }
    }

    /// <summary>Resolves one enemy intent hit: damage → status/injection → parry evaluation → high-insight FAST whisper injection.</summary>
    public void ExecuteEnemyHit(string enemyId, EnemyIntentDefinition intent)
    {
        EnsureExecuting();
        ArgumentNullException.ThrowIfNull(intent);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var enemy = FindEnemy(enemyId);
        if (enemy.Hp <= 0) return;
        var style = PostureParryResolver.ParseIntentStyle(intent.Style);

        int effectiveDamage = intent.Damage;
        if (effectiveDamage > 0)
        {
            effectiveDamage = checked(effectiveDamage + enemy.Strength);
            if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveAlchemyNun && _insight.IsCorruptedTier && enemy.MortalBodyTurns <= 0)
            {
                int deckPollution = _state.Deck.DrawPile.Count(c => c.Definition.IsPollution)
                    + _state.Deck.Hand.Count(c => c.Definition.IsPollution)
                    + _state.Deck.DiscardPile.Count(c => c.Definition.IsPollution);
                effectiveDamage = checked(effectiveDamage + deckPollution * 2);
            }
            if (enemy.AttackDownThisTurn > 0) effectiveDamage = Math.Max(0, effectiveDamage - enemy.AttackDownThisTurn);
            if (enemy.WeakTurns > 0) effectiveDamage = (int)((long)effectiveDamage * 75 / 100);
            // 寒梅点雪：本回合敌方快攻每段伤害 -N
            if (style == IntentStyle.Fast && _state.Player.FastIntentDamageReductionThisTurn > 0)
            {
                effectiveDamage = Math.Max(0, effectiveDamage - _state.Player.FastIntentDamageReductionThisTurn);
            }
            // 《算盘心法》觉醒态：敌人每有 5 层欠账伤害 -10%（上限 40%）
            if (enemy.Debt >= 5 && HasActiveKungFuAlt("kf_suanpan"))
            {
                int reductionPercent = Math.Min(40, (enemy.Debt / 5) * 10);
                effectiveDamage = (int)((long)effectiveDamage * (100 - reductionPercent) / 100);
            }
            if (effectiveDamage > 0)
            {
                ApplyDamageToPlayer(enemy.EnemyId, effectiveDamage, intent.Pierce);
                _checkOutcome();
                if (_state.Outcome != CombatOutcome.Ongoing) return;
                if (intent.DiscardRandomHandOnHit)
                {
                    var discardable = _state.Player.WhispersCannotBeDiscardedThisTurn
                        ? _state.Deck.Hand.Where(c => c.Definition.Id != "pol_whisper").ToArray()
                        : _state.Deck.Hand.ToArray();
                    if (discardable.Length > 0)
                    {
                        var victim = discardable[_rng.AiRng.NextInt(discardable.Length)];
                        _state.Deck.Move(victim, CardZone.Hand, CardZone.DiscardPile, "EnemyHitDiscard", _emit, _nextSeq, _state.TurnNumber);
                    }
                }
            }
        }

        if (intent.InternalInjury > 0)
        {
            ApplyStatus("player", "INTERNAL_INJURY", intent.InternalInjury);
        }

        if (intent.PlayerWeakTurns > 0)
        {
            ApplyStatus("player", "WEAK", intent.PlayerWeakTurns);
        }

        if (intent.PlayerInsightDelta != 0)
        {
            ModifyInsight(intent.PlayerInsightDelta);
        }

        if (!string.IsNullOrWhiteSpace(intent.InjectCardId) && intent.InjectCount > 0)
        {
            InjectCard(intent.InjectCardId!, intent.InjectZone, intent.InjectCount);
        }

        if (intent.Damage > 0)
        {
            var plans = _parry.EvaluateOnEnemyAttackHit(style, intent.Damage);
            if (plans.Count > 0)
            {
                var enemyIndex = FindEnemyIndex(enemy.EnemyId);
                foreach (var plan in plans)
                {
                    if (plan.ReflectedDamage > 0 && enemy.Hp > 0)
                    {
                        DealDamage(plan.Stance.SourceCardId, enemy.EnemyId, plan.ReflectedDamage);
                    }

                    _emit(new ParryTriggeredEvent(
                        _nextSeq(),
                        _state.TurnNumber,
                        plan.Stance.Style,
                        enemy.EnemyId,
                        ComputeCounterDamage(plan),
                        PredictPostureBroken(enemy, plan.Stance.CounterEffects) ? 1 : 0));

                    // Sprint 4: Act 1 Soft Parry special counters
                    if (plan.Stance.Style == ParryStyle.Soft && _insight.IsCorruptedTier)
                    {
                        if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveSweeper)
                            enemy.CleanseDisabled = true;
                        if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveDisciplineElder)
                            enemy.Strength = 0;
                    }

                    // 《脚夫行气诀》2 重：触发招架追加 3 层欠账
                    if (HasActiveKungFuNormalLevel("kf_jiaofu", 2) && enemy.Hp > 0)
                    {
                        ApplyDebt(enemy.EnemyId, GetKungFuScaledValue("kf_jiaofu", 3), "KungFuJiaofuParry");
                    }

                    foreach (var counterEffect in plan.Stance.CounterEffects)
                    {
                        EnqueueDerivedAction(new EffectAction(counterEffect, "player", enemyIndex, Upgraded: false, SourceCardId: plan.Stance.SourceCardId));
                    }
                }
            }
        }

        if (_insight.IsCorruptedTier && style == IntentStyle.Fast && !string.IsNullOrWhiteSpace(enemy.Definition.OnFastHitInjectCardId))
        {
            InjectCard(enemy.Definition.OnFastHitInjectCardId!, "DISCARD_PILE", 1);
        }
    }

    /// <summary>Executes Sprint 4 non-damage utility fields on an enemy intent (strength, cleanse, thorns, auras, ally buffs, etc.).</summary>
    public void ExecuteEnemyUtilityIntent(string enemyId, EnemyIntentDefinition intent)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var enemy = FindEnemy(enemyId);
        if (enemy.Hp <= 0) return;

        if (intent.SelfStrength != 0)
        {
            enemy.Strength = Math.Max(0, enemy.Strength + intent.SelfStrength);
            _emit(new StatusAppliedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, "STRENGTH", intent.SelfStrength, enemy.Strength));
        }

        if (intent.CleanseDebuffs && !enemy.CleanseDisabled)
        {
            enemy.InternalInjury = 0;
            enemy.WeakTurns = 0;
            enemy.VulnerableTurns = 0;
        }

        if (intent.HalveSelfInternalInjury && enemy.InternalInjury > 0)
        {
            enemy.InternalInjury /= 2;
        }

        if (intent.ResetPosture)
        {
            enemy.Posture = Math.Max(1, enemy.MaxPosture);
            _emit(new PostureChangedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, 0, enemy.Posture, enemy.MaxPosture));
        }

        if (intent.Thorns > 0)
        {
            enemy.TempThorns = intent.Thorns;
            if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveAlchemyNun)
            {
                enemy.DanFireActive = true;
            }
        }

        if (intent.ImmuneComboBonus)
        {
            enemy.ImmuneComboBonusThisTurn = true;
        }

        if (!string.IsNullOrWhiteSpace(intent.EnableAura))
        {
            enemy.ActiveAuraId = intent.EnableAura;
            enemy.AuraSuspendedTurns = 0;
            _emit(new BossAuraChangedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, intent.EnableAura!, true, 0));
        }

        if (intent.PlayerDrawDelta != 0)
        {
            _state.Player.NextTurnDrawDelta += intent.PlayerDrawDelta;
        }

        if (intent.RandomHandCostMod != 0 && _state.Deck.Hand.Count > 0 && !_state.Player.ImmuneCostFreezeThisTurn)
        {
            var playable = _state.Deck.Hand.Where(c => !c.Definition.Unplayable).ToArray();
            if (playable.Length > 0)
            {
                var targetCard = playable[_rng.AiRng.NextInt(playable.Length)];
                int cur = targetCard.TurnCostOverride ?? _insight.GetEffectiveCardState(targetCard.Definition).Cost;
                targetCard.TurnCostOverride = Math.Max(0, cur + intent.RandomHandCostMod);
            }
        }

        if (intent.AllyStrengthBuff > 0 || intent.AllyBlockBuff > 0)
        {
            foreach (var ally in _state.Enemies)
            {
                if (ally.Hp <= 0 || ReferenceEquals(ally, enemy)) continue;
                if (intent.AllyStrengthBuff > 0) ally.Strength += intent.AllyStrengthBuff;
                if (intent.AllyBlockBuff > 0) GainBlock(ally.EnemyId, intent.AllyBlockBuff);
            }
        }

        if (intent.OnNotStaggeredInjectWhisper && !enemy.IsStunned)
        {
            InjectCard("pol_whisper", "DISCARD_PILE", 1);
        }
    }

    /// <summary>Executes Sprint 4 Wage Ledger【核对账目】special counter hooks against Act 1 enemies &amp; Bosses.</summary>
    public void ExecuteLedgerAuditBossHooks()
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        foreach (var enemy in _state.Enemies)
        {
            if (enemy.Hp <= 0) continue;

            if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveQingFeng && _insight.IsCorruptedTier && enemy.MortalBodyTurns <= 0)
            {
                BreakPosture(enemy.EnemyId, 4);
                if (enemy.ActiveAuraId == BossAiController.AuraBalanceBooks)
                {
                    enemy.AuraSuspendedTurns = 2;
                    _emit(new BossAuraChangedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, enemy.ActiveAuraId, false, 2));
                }
                _emit(new BossSpecialHookTriggeredEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, "QINGFENG_SMASH_ABACUS",
                    "少拨你那烂算盘，三月十五一共八百文！（震碎算盘 -4 定力，暂停【平账】2 回合）"));
            }
            else if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveGatekeeper && _insight.IsCorruptedTier)
            {
                if (_state.Player.NextTurnDrawDelta < 0) _state.Player.NextTurnDrawDelta = 0;
                _emit(new BossSpecialHookTriggeredEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, "GATEKEEPER_CLEAR_DELAY",
                    "核对账目打断了笑面剥皮客的抽牌减益！"));
            }
            else if (enemy.Definition.SpecialPassiveId == BossAiController.PassiveAlchemyNun && enemy.DanFireActive && enemy.MortalBodyTurns <= 0)
            {
                enemy.DanFireActive = false;
                enemy.TempThorns = 0;
                _emit(new BossSpecialHookTriggeredEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, "ALCHEMY_EXTINGUISH_DANFIRE",
                    "核对账目熄灭了丹房护体丹火！"));
            }
        }
    }

    // ---- KungFu & trait query helpers ----

    internal bool HasActiveKungFuNormal(string kungFuId) => FindActiveKungFuSlot(kungFuId, requireAlt: false) is not null;

    internal bool HasActiveKungFuNormalLevel(string kungFuId, int minLevel)
    {
        var slot = FindActiveKungFuSlot(kungFuId, requireAlt: false);
        return slot is not null && slot.Level >= minLevel;
    }

    internal bool HasActiveKungFuAlt(string kungFuId) => FindActiveKungFuSlot(kungFuId, requireAlt: true) is not null;

    internal int GetKungFuScaledValue(string kungFuId, int rawValue)
    {
        if (_kungFu is null) return rawValue;
        var slot = GetSlotById(kungFuId);
        return slot is null ? rawValue : _kungFu.ScaleValue(rawValue, _kungFu.GetScalePercent(slot));
    }

    private KungFuRuntimeState? GetSlotById(string kungFuId)
    {
        if (_kungFu is null) return null;
        if (_kungFu.MainSlot is not null && string.Equals(_kungFu.MainSlot.Definition.Id, kungFuId, StringComparison.Ordinal))
            return _kungFu.MainSlot;
        if (_kungFu.SubSlot is not null && string.Equals(_kungFu.SubSlot.Definition.Id, kungFuId, StringComparison.Ordinal))
            return _kungFu.SubSlot;
        return null;
    }

    private KungFuRuntimeState? FindActiveKungFuSlot(string kungFuId, bool requireAlt)
    {
        if (_kungFu is null) return null;
        var slot = GetSlotById(kungFuId);
        if (slot is null) return null;
        bool isAlt = _kungFu.IsAltStateActive(slot, _insight);
        return isAlt == requireAlt ? slot : null;
    }

    private int GetYanhuoBaseStatBonus(CardDefinition card)
    {
        var slot = FindActiveKungFuSlot(KungFuManager.YanhuoKungFuId, requireAlt: false);
        if (slot is null) return 0;
        bool eligible = string.Equals(card.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase);
        if (!eligible) return 0;
        return slot.IsSubSlot ? 1 : 3;
    }

    private int GetWangqingFinisherIntentBonus()
    {
        var slot = FindActiveKungFuSlot("kf_wangqing", requireAlt: false);
        if (slot is null) return 0;
        return slot.IsSubSlot ? 4 : 5;
    }

    private int CountCommonCardsInDeck()
    {
        return _state.Deck.DrawPile.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
            + _state.Deck.Hand.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
            + _state.Deck.DiscardPile.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
            + _state.Deck.Limbo.Count(c => string.Equals(c.Definition.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase));
    }

    private static bool MatchesPullTag(CardDefinition card, string? tag)
    {
        if (string.IsNullOrEmpty(tag)) return true;
        return string.Equals(card.ComboRole, tag, StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.CardType, tag, StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Rarity, tag, StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Archetype, tag, StringComparison.OrdinalIgnoreCase);
    }

    private static int ComputeCounterDamage(ParryTriggerPlan plan)
    {
        long total = plan.ReflectedDamage;
        foreach (var effect in plan.Stance.CounterEffects)
        {
            if (effect.Op == "DEAL_DAMAGE" && effect.Target == "ATTACKER") total += effect.Base;
        }

        return total > int.MaxValue ? int.MaxValue : (int)total;
    }

    private static bool PredictPostureBroken(EnemyState enemy, IReadOnlyList<CardEffectDefinition> counterEffects)
    {
        if (enemy.Hp <= 0 || enemy.IsStunned) return false;
        int posture = enemy.Posture;
        bool stunned = false;
        foreach (var effect in counterEffects)
        {
            if (effect.Op != "BREAK_POSTURE" || effect.Base <= 0) continue;
            var result = PostureParryResolver.ApplyPostureDamage(posture, effect.Base, stunned, isAlive: true);
            posture = result.NewPosture;
            if (result.ShouldTriggerStaggerBreak) stunned = true;
        }

        return stunned;
    }

    private void ApplyDamageToPlayer(string sourceId, int amount, bool ignoreBlock)
    {
        var player = _state.Player;
        if (player.ImmuneAllDamageThisTurn && sourceId != "self")
        {
            return;
        }
        if (sourceId == "pol_whisper" && _kungFu is not null && _kungFu.HasTrait("trait_commoner_sinew") && !player.PollutionDamageImmunityUsedThisCombat)
        {
            player.PollutionDamageImmunityUsedThisCombat = true;
            return;
        }

        int blocked = ignoreBlock ? 0 : Math.Min(player.Block, amount);
        if (!ignoreBlock) player.Block -= blocked;
        int hpLoss = Math.Min(player.Hp, amount - blocked);
        player.Hp -= hpLoss;
        if (hpLoss > 0)
        {
            player.DamageTakenCountThisCombat++;
            player.TookDamageThisTurn = true;
        }
        _emit(new DamageDealtEvent(_nextSeq(), _state.TurnNumber, sourceId, "player", amount, blocked, hpLoss, player.Hp, player.Block));
    }

    private static string NormalizeResource(string resource)
        => (resource ?? string.Empty).Trim().ToUpperInvariant();

    private static bool IsChantOrChargeIntent(EnemyIntentDefinition intent)
    {
        if (PostureParryResolver.ParseIntentStyle(intent.Style) == IntentStyle.Buff) return true;
        string name = intent.Name ?? string.Empty;
        return name.Contains("念经", StringComparison.Ordinal)
            || name.Contains("诵经", StringComparison.Ordinal)
            || name.Contains("蓄力", StringComparison.Ordinal)
            || name.Contains("礼法", StringComparison.Ordinal)
            || name.Contains("读条", StringComparison.Ordinal);
    }

    private bool TryGetIndexedEnemy(int? targetEnemyIndex, out EnemyState? enemy)
    {
        if (targetEnemyIndex is int index && index >= 0 && index < _state.Enemies.Count && _state.Enemies[index].Hp > 0)
        {
            enemy = _state.Enemies[index];
            return true;
        }
        enemy = null;
        return false;
    }

    private int FindEnemyIndex(string enemyId)
    {
        for (int i = 0; i < _state.Enemies.Count; i++)
        {
            if (_state.Enemies[i].EnemyId == enemyId) return i;
        }

        throw new ArgumentException("Unknown enemy instance ID.", nameof(enemyId));
    }

    private bool TryFindEnemy(string targetId, out EnemyState? enemy)
    {
        enemy = _state.Enemies.FirstOrDefault(e => e.EnemyId == targetId);
        return enemy is not null;
    }

    private EnemyState FindEnemy(string targetId) => _state.Enemies.FirstOrDefault(e => e.EnemyId == targetId)
        ?? throw new ArgumentException("Unknown enemy instance ID.", nameof(targetId));

    private void EnsureExecuting()
    {
        if (!_canMutate()) throw new InvalidOperationException("Action context is only writable while its action is executing.");
    }
}
