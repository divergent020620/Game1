using WenJianLu.Core.Data;

namespace WenJianLu.Core.Actions;

public interface IEffectHandler
{
    void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded);
}

/// <summary>Extensible opcode dispatch. Each card effect becomes one queued atomic action.</summary>
public sealed class EffectResolver
{
    private readonly Dictionary<string, IEffectHandler> _handlers = new(StringComparer.Ordinal);

    public EffectResolver()
    {
        // Sprint 1 + 2 core operations
        Register("DEAL_DAMAGE", new DamageHandler());
        Register("GAIN_BLOCK", new BlockHandler());
        Register("DRAW_CARDS", new DrawHandler());
        Register("BREAK_POSTURE", new BreakPostureHandler());
        Register("GAIN_RESOURCE", new GainResourceHandler());
        Register("CONSUME_RESOURCE_DAMAGE", new ConsumeResourceDamageHandler());
        Register("APPLY_PARRY", new ApplyParryHandler());
        Register("MODIFY_INSIGHT", new ModifyInsightHandler());
        Register("INJECT_CARD", new InjectCardHandler());
        Register("BURN_POLLUTION", new BurnPollutionHandler());
        Register("LOSE_HP", new LoseHpHandler());
        Register("APPLY_STATUS", new ApplyStatusHandler());
        Register("CONDITIONAL", new ConditionalHandler());
        Register("BRANCH_DAMAGE", new BranchDamageHandler());

        // Sprint 3 operations
        Register("APPLY_DEBT", new ApplyDebtHandler());
        Register("DOUBLE_DEBT", new DoubleDebtHandler());
        Register("CONSUME_DEBT_DAMAGE", new ConsumeDebtDamageHandler());
        Register("HEAL", new HealHandler());
        Register("GAIN_QI", new GainQiHandler());
        Register("MODIFY_NEXT_CARD_COST", new ModifyNextCardCostHandler());
        Register("PULL_CARD", new PullCardHandler());
        Register("DISCARD_CARDS", new DiscardCardsHandler());
        Register("CLEANSE_SELF_DEBUFF", new CleanseSelfDebuffHandler());
        Register("REGISTER_POWER", new RegisterPowerHandler());
        Register("GRANT_LEDGER_GRUDGE", new GrantLedgerGrudgeHandler());
        Register("BREAK_ALL_BLOCK", new BreakAllBlockHandler());
    }

    public void Register(string opcode, IEffectHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(opcode);
        ArgumentNullException.ThrowIfNull(handler);
        _handlers[opcode] = handler;
    }

    public bool Supports(string opcode) => _handlers.ContainsKey(opcode);

    public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex = null, bool upgraded = false)
    {
        if (!_handlers.TryGetValue(effect.Op, out var handler))
            throw new InvalidOperationException($"Unregistered effect opcode '{effect.Op}'.");
        handler.Resolve(effect, context, sourceId, targetEnemyIndex, upgraded);
    }

    private static int Value(CardEffectDefinition effect, bool upgraded) => upgraded ? effect.Upgraded : effect.Base;

    private static int ScaleFactor(CardEffectDefinition effect, bool upgraded) => upgraded ? effect.ScaleUpgradedFactor : effect.ScaleFactor;

    private static void EnqueueEffectsAtFront(CombatActionContext context, IReadOnlyList<CardEffectDefinition> effects,
        string sourceId, int? targetEnemyIndex, bool upgraded)
    {
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            var action = new EffectAction(effects[i], sourceId, targetEnemyIndex, upgraded, context.ActiveSourceCardId, context.ActiveSourceCard);
            context.EnqueueDerivedAction(action, atFront: true);
        }
    }

    private sealed class DamageHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            bool ignoreBone = effect.IgnoreBoneArmor || effect.IncludeBoneArmor;
            context.DealDamageToTargets(sourceId, targets, Value(effect, upgraded), effect.ScaleBy, ScaleFactor(effect, upgraded),
                effect.IgnoreBlock, ignoreBone, effect.Hits);
        }
    }

    private sealed class BlockHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            foreach (var targetId in targets)
            {
                int val = Math.Max(0, Value(effect, upgraded) + context.ComputeDynamicScale(effect.ScaleBy, targetId, ScaleFactor(effect, upgraded)));
                context.GainBlock(targetId, val);
            }
        }
    }

    private sealed class DrawHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.DrawCards(Value(effect, upgraded));
    }

    private sealed class BreakPostureHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            foreach (var targetId in targets)
            {
                int val = Math.Max(0, Value(effect, upgraded) + context.ComputeDynamicScale(effect.ScaleBy, targetId, ScaleFactor(effect, upgraded)));
                context.BreakPosture(targetId, val);
            }
        }
    }

    private sealed class GainResourceHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.GainResource(effect.Resource ?? throw new InvalidOperationException("GAIN_RESOURCE requires resource."), Value(effect, upgraded));
    }

    private sealed class ConsumeResourceDamageHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            var perStack = upgraded ? effect.PerStackUpgradedBonus : effect.PerStackBonus;
            context.ConsumeResourceDamage(
                targets,
                effect.Resource ?? throw new InvalidOperationException("CONSUME_RESOURCE_DAMAGE requires resource."),
                Value(effect, upgraded),
                perStack,
                effect.IgnoreBlock,
                effect.IgnoreBoneArmor || effect.IncludeBoneArmor);
        }
    }

    private sealed class ApplyParryHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targetId = context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex);
            context.ApplyParry(targetId, effect.ParryStyle, Value(effect, upgraded), effect.CounterReflectPercent, effect.ParryCounterEffects, sourceId);
        }
    }

    private sealed class ModifyInsightHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.ModifyInsight(Value(effect, upgraded));
    }

    private sealed class InjectCardHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var cardId = effect.CardId ?? throw new InvalidOperationException("INJECT_CARD requires cardId.");
            var count = effect.Count > 0 ? effect.Count : 1;
            context.InjectCard(cardId, effect.Zone, count);
        }
    }

    private sealed class BurnPollutionHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            int? maxCount = effect.Count > 0 ? effect.Count : null;
            var filter = effect.CardFilter;
            if ((filter is null || filter.Count == 0) && !string.IsNullOrWhiteSpace(effect.CardId))
            {
                filter = [effect.CardId];
            }
            var burned = context.BurnPollutionInHand(maxCount, filter, "BurnPollution");
            if (burned.Count > 0 && effect.Then is not null)
            {
                EnqueueEffectsAtFront(context, effect.Then, sourceId, targetEnemyIndex, upgraded);
            }
        }
    }

    private sealed class LoseHpHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targetId = context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex);
            context.DealDamage("self", targetId, Value(effect, upgraded), ignoreBlock: true);
        }
    }

    private sealed class ApplyStatusHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            var status = effect.Status ?? throw new InvalidOperationException("APPLY_STATUS requires status.");
            foreach (var targetId in targets)
            {
                context.ApplyStatus(targetId, status, Value(effect, upgraded));
            }
        }
    }

    private sealed class ConditionalHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            if (effect.Then is not null && context.EvaluateCondition(effect.Condition, targetEnemyIndex))
            {
                EnqueueEffectsAtFront(context, effect.Then, sourceId, targetEnemyIndex, upgraded);
            }
        }
    }

    private sealed class BranchDamageHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var branch = context.EvaluateCondition(effect.Condition, targetEnemyIndex) ? effect.IfTrue : effect.IfFalse;
            if (branch is not null)
            {
                EnqueueEffectsAtFront(context, branch, sourceId, targetEnemyIndex, upgraded);
            }
        }
    }

    private sealed class ApplyDebtHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            foreach (var targetId in targets)
            {
                int val = Math.Max(0, Value(effect, upgraded) + context.ComputeDynamicScale(effect.ScaleBy, targetId, ScaleFactor(effect, upgraded)));
                context.ApplyDebt(targetId, val);
            }
        }
    }

    private sealed class DoubleDebtHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            foreach (var targetId in targets)
            {
                context.DoubleDebt(targetId);
            }
        }
    }

    private sealed class ConsumeDebtDamageHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            int perStack = upgraded ? effect.PerStackUpgradedBonus : effect.PerStackBonus;
            context.ConsumeDebtDamage(
                targets,
                Value(effect, upgraded),
                perStack,
                effect.RatioPercent,
                effect.IgnoreBlock,
                effect.IgnoreBoneArmor || effect.IncludeBoneArmor,
                effect.HealPerStack,
                effect.PostureBreakPerStacks,
                effect.QiPerStacks);
        }
    }

    private sealed class HealHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targetId = context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex);
            context.Heal(targetId, Value(effect, upgraded), effect.MaxTriggersPerCombat);
        }
    }

    private sealed class GainQiHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.GainQi(Value(effect, upgraded));
    }

    private sealed class ModifyNextCardCostHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            int delta = effect.CostDelta != 0 ? effect.CostDelta : Value(effect, upgraded);
            context.ModifyNextCardCost(delta, effect.FilterTag);
        }
    }

    private sealed class PullCardHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            int count = effect.Count > 0 ? effect.Count : Math.Max(1, Value(effect, upgraded));
            context.PullCard(effect.Zone, effect.FilterTag, count, effect.CostDelta);
        }
    }

    private sealed class DiscardCardsHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            int count = effect.Count > 0 ? effect.Count : Math.Max(1, Value(effect, upgraded));
            context.DiscardCards(count, effect.Then, sourceId, targetEnemyIndex, upgraded);
        }
    }

    private sealed class CleanseSelfDebuffHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.CleanseSelfDebuff(Math.Max(1, Value(effect, upgraded)));
    }

    private sealed class RegisterPowerHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var powerId = effect.PowerId ?? throw new InvalidOperationException("REGISTER_POWER requires powerId.");
            string powerName = context.ActiveSourceCard?.NormalState.Name ?? powerId;
            context.RegisterPower(powerId, powerName, Value(effect, upgraded), effect.Then, upgraded);
        }
    }

    private sealed class GrantLedgerGrudgeHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.GrantLedgerGrudge(Value(effect, upgraded));
    }

    private sealed class BreakAllBlockHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targets = context.ResolveTargets(effect.Target, sourceId, targetEnemyIndex);
            int cap = Value(effect, upgraded);
            foreach (var targetId in targets)
            {
                context.BreakAllBlock(targetId, cap, effect.IncludeBoneArmor || effect.IgnoreBoneArmor);
            }
        }
    }
}

public sealed record EffectAction(
    CardEffectDefinition Effect,
    string SourceId,
    int? TargetEnemyIndex = null,
    bool Upgraded = false,
    string? SourceCardId = null,
    CardDefinition? SourceCard = null) : ICombatAction
{
    public void Execute(CombatActionContext context)
    {
        var previousId = context.ActiveSourceCardId;
        var previousCard = context.ActiveSourceCard;
        context.ActiveSourceCardId = SourceCardId ?? SourceId;
        if (SourceCard is not null) context.ActiveSourceCard = SourceCard;
        try
        {
            context.Resolver.Resolve(Effect, context, SourceId, TargetEnemyIndex, Upgraded);
        }
        finally
        {
            context.ActiveSourceCardId = previousId;
            context.ActiveSourceCard = previousCard;
        }
    }
}
