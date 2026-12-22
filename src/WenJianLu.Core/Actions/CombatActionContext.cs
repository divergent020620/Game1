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
    private readonly CardCatalog? _cardCatalog;
    private readonly EnemyCatalog? _enemyCatalog;

    internal CombatActionContext(CombatState state, RngContext rng, Action<CombatEvent> emit, Func<long> nextSeq,
        Action checkOutcome, Func<bool> canMutate, Func<ICombatAction, bool, bool> enqueueDerived,
        ComboTracker combo, InsightService insight, WageLedgerModule ledger, PostureParryResolver parry,
        CardCatalog? cardCatalog, EnemyCatalog? enemyCatalog)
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
    }

    internal EffectResolver Resolver { get; init; } = null!;

    internal ComboContext? CurrentComboContext { get; set; }

    public string? ActiveSourceCardId { get; internal set; }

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
        for (int hit = 0; hit < hits; hit++)
        {
            if (_state.Outcome != CombatOutcome.Ongoing || enemy.Hp <= 0) return;

            if (!auditTriggered && sourceId == "player" && _ledger.TryConsumeAuditEmpower(out var bonus))
            {
                auditTriggered = true;
                auditBonus = bonus;
            }

            int raw = amount;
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

            if (auditBonus > 0)
            {
                int trueLoss = Math.Min(enemy.Hp, auditBonus);
                enemy.Hp -= trueLoss;
                _emit(new DamageDealtEvent(_nextSeq(), _state.TurnNumber, sourceId, enemy.EnemyId, auditBonus, 0, trueLoss, enemy.Hp, enemy.Block));
                auditBonus = 0;
            }
        }
    }

    public void GainBlock(string targetId, int amount)
    {
        EnsureExecuting();
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        int total;
        if (targetId == "player") total = _state.Player.Block = checked(_state.Player.Block + amount);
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
        if (_state.Outcome == CombatOutcome.Ongoing)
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
        var (newPosture, appliedDelta, _) = PostureParryResolver.ApplyPostureDamage(enemy.Posture, amount, enemy.IsStunned, enemy.IsAlive);
        enemy.Posture = newPosture;
        _emit(new PostureChangedEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, appliedDelta, enemy.Posture, enemy.MaxPosture));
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
        }
    }

    public void ConsumeResourceDamage(string targetId, string resource, int baseAmount, int perStackBonus, bool ignoreBlock, bool ignoreBoneArmor)
    {
        EnsureExecuting();
        ArgumentOutOfRangeException.ThrowIfNegative(baseAmount);
        ArgumentOutOfRangeException.ThrowIfNegative(perStackBonus);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var name = NormalizeResource(resource);
        int stacks;
        switch (name)
        {
            case "SWORD_INTENT":
                stacks = _state.Player.SwordIntent;
                _state.Player.SwordIntent = 0;
                break;
            case "QI":
                stacks = _state.Player.CurrentQi;
                _state.Player.CurrentQi = 0;
                break;
            default:
                stacks = 0;
                break;
        }

        if (stacks > 0)
        {
            _emit(new ResourceChangedEvent(_nextSeq(), _state.TurnNumber, name, -stacks, 0));
        }

        int total = checked(baseAmount + stacks * perStackBonus);
        DealDamage("player", targetId, total, ignoreBlock, ignoreBoneArmor);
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
        var result = _insight.ModifyInsight(delta);
        _state.Player.Insight = _insight.CurrentInsight;
        _emit(new InsightChangedEvent(_nextSeq(), _state.TurnNumber, result.AppliedDelta, result.OldInsight, result.NewInsight, _insight.Threshold));
    }

    public void InjectCard(string cardId, string? zoneName, int count)
    {
        EnsureExecuting();
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        ArgumentException.ThrowIfNullOrWhiteSpace(cardId);
        if (count <= 0) return;
        var definition = BuiltinDefinitions.GetCard(cardId, _cardCatalog);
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
        return _state.Deck.BurnPollutionInHand(_emit, _nextSeq, _state.TurnNumber, sourceReason, maxCount, cardIdFilter);
    }

    public void ApplyStatus(string targetId, string status, int delta)
    {
        EnsureExecuting();
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        if (_state.Outcome != CombatOutcome.Ongoing) return;
        var normalized = status.Trim().ToUpperInvariant();
        if (targetId == "player")
        {
            if (normalized == "INTERNAL_INJURY") _state.Player.InternalInjury += delta;
            _emit(new StatusAppliedEvent(_nextSeq(), _state.TurnNumber, "player", normalized, delta,
                normalized == "INTERNAL_INJURY" ? _state.Player.InternalInjury : delta));
            return;
        }

        var enemy = FindEnemy(targetId);
        if (enemy.Hp <= 0) return;
        int total = delta;
        if (normalized == "INTERNAL_INJURY")
        {
            enemy.InternalInjury += delta;
            total = enemy.InternalInjury;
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
            case "TARGET_HAS_BLOCK_OR_DEFEND_INTENT":
                if (targetEnemyIndex is not int index || index < 0 || index >= _state.Enemies.Count) return false;
                var enemy = _state.Enemies[index];
                if (enemy.Hp <= 0) return false;
                return enemy.Block > 0
                    || enemy.CurrentIntent.Block > 0
                    || PostureParryResolver.ParseIntentStyle(enemy.CurrentIntent.Style) == IntentStyle.Buff;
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
        enemy.VulnerableTurns = 1;
        enemy.CurrentIntent = new EnemyIntentDefinition("门户大开 · 眩晕", "BUFF", 0, 0);
        _emit(new StaggerBreakTriggeredEvent(_nextSeq(), _state.TurnNumber, enemy.EnemyId, cancelledIntentName, enemy.VulnerableTurns));

        var applied = _ledger.AddGrudge(1);
        _emit(new LedgerGrudgeChangedEvent(_nextSeq(), _state.TurnNumber, applied, _ledger.Grudge, _ledger.MaxGrudge, "StaggerBreak"));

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

        if (intent.Damage > 0)
        {
            ApplyDamageToPlayer(enemy.EnemyId, intent.Damage, intent.Pierce);
            _checkOutcome();
            if (_state.Outcome != CombatOutcome.Ongoing) return;
        }

        if (intent.InternalInjury > 0)
        {
            ApplyStatus("player", "INTERNAL_INJURY", intent.InternalInjury);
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
        int blocked = ignoreBlock ? 0 : Math.Min(player.Block, amount);
        if (!ignoreBlock) player.Block -= blocked;
        int hpLoss = Math.Min(player.Hp, amount - blocked);
        player.Hp -= hpLoss;
        _emit(new DamageDealtEvent(_nextSeq(), _state.TurnNumber, sourceId, "player", amount, blocked, hpLoss, player.Hp, player.Block));
    }

    private static string NormalizeResource(string resource)
        => (resource ?? string.Empty).Trim().ToUpperInvariant();

    private int FindEnemyIndex(string enemyId)
    {
        for (int i = 0; i < _state.Enemies.Count; i++)
        {
            if (_state.Enemies[i].EnemyId == enemyId) return i;
        }

        throw new ArgumentException("Unknown enemy instance ID.", nameof(enemyId));
    }

    private EnemyState FindEnemy(string targetId) => _state.Enemies.FirstOrDefault(e => e.EnemyId == targetId)
        ?? throw new ArgumentException("Unknown enemy instance ID.", nameof(targetId));

    private void EnsureExecuting()
    {
        if (!_canMutate()) throw new InvalidOperationException("Action context is only writable while its action is executing.");
    }
}
