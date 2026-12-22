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

    private static void EnqueueEffectsAtFront(CombatActionContext context, IReadOnlyList<CardEffectDefinition> effects,
        string sourceId, int? targetEnemyIndex, bool upgraded)
    {
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            var action = new EffectAction(effects[i], sourceId, targetEnemyIndex, upgraded, context.ActiveSourceCardId);
            context.EnqueueDerivedAction(action, atFront: true);
        }
    }

    private sealed class DamageHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
        {
            var targetId = context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex);
            context.DealDamage(sourceId, targetId, Value(effect, upgraded), effect.IgnoreBlock, effect.IgnoreBoneArmor, effect.Hits);
        }
    }

    private sealed class BlockHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.GainBlock(context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex), Value(effect, upgraded));
    }

    private sealed class DrawHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.DrawCards(Value(effect, upgraded));
    }

    private sealed class BreakPostureHandler : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded)
            => context.BreakPosture(context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex), Value(effect, upgraded));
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
            var targetId = context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex);
            var perStack = upgraded ? effect.PerStackUpgradedBonus : effect.PerStackBonus;
            context.ConsumeResourceDamage(
                targetId,
                effect.Resource ?? throw new InvalidOperationException("CONSUME_RESOURCE_DAMAGE requires resource."),
                Value(effect, upgraded),
                perStack,
                effect.IgnoreBlock,
                effect.IgnoreBoneArmor);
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
            var burned = context.BurnPollutionInHand(maxCount, effect.CardFilter, "BurnPollution");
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
            var targetId = context.ResolveTarget(effect.Target, sourceId, targetEnemyIndex);
            var status = effect.Status ?? throw new InvalidOperationException("APPLY_STATUS requires status.");
            context.ApplyStatus(targetId, status, Value(effect, upgraded));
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
}

public sealed record EffectAction(
    CardEffectDefinition Effect,
    string SourceId,
    int? TargetEnemyIndex = null,
    bool Upgraded = false,
    string? SourceCardId = null) : ICombatAction
{
    public void Execute(CombatActionContext context)
    {
        var previous = context.ActiveSourceCardId;
        context.ActiveSourceCardId = SourceCardId ?? SourceId;
        try
        {
            context.Resolver.Resolve(Effect, context, SourceId, TargetEnemyIndex, Upgraded);
        }
        finally
        {
            context.ActiveSourceCardId = previous;
        }
    }
}
