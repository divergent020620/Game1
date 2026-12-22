using System.Collections.ObjectModel;

namespace WenJianLu.Core.Data;

/// <summary>Loaded kungfu catalog preserving the declaration order of <c>godot/Data/kungfu.json</c>.</summary>
public sealed class KungFuCatalog
{
    public KungFuCatalog(
        IReadOnlyDictionary<string, KungFuDefinition> kungfusById,
        IReadOnlyList<KungFuDefinition>? orderedKungfus = null)
    {
        ArgumentNullException.ThrowIfNull(kungfusById);

        KungfusById = new ReadOnlyDictionary<string, KungFuDefinition>(
            new Dictionary<string, KungFuDefinition>(kungfusById, StringComparer.Ordinal));
        Kungfus = orderedKungfus is null
            ? Array.AsReadOnly(KungfusById.Values.ToArray())
            : Array.AsReadOnly(orderedKungfus.ToArray());
    }

    public IReadOnlyDictionary<string, KungFuDefinition> KungfusById { get; }

    /// <summary>All kungfus in the order they were declared in the JSON catalog.</summary>
    public IReadOnlyList<KungFuDefinition> Kungfus { get; }

    public int Count => KungfusById.Count;
}

/// <summary>
/// One dual-state kungfu (内功): normal "画皮" state for low insight and an alternate
/// "异化 / 凡心定锚觉醒" state above the insight threshold, plus the respec inheritance trait.
/// </summary>
public sealed class KungFuDefinition
{
    public KungFuDefinition(
        string id,
        string archetype,
        string rarity,
        string element,
        string corruptionBehavior,
        KungFuStateDefinition normal,
        KungFuStateDefinition? altState,
        KungFuSubSlotModifier? subSlotModifier,
        RespecTraitDefinition respecInheritance)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Archetype = archetype ?? throw new ArgumentNullException(nameof(archetype));
        Rarity = rarity ?? throw new ArgumentNullException(nameof(rarity));
        Element = element ?? throw new ArgumentNullException(nameof(element));
        CorruptionBehavior = corruptionBehavior ?? throw new ArgumentNullException(nameof(corruptionBehavior));
        Normal = normal ?? throw new ArgumentNullException(nameof(normal));
        AltState = altState;
        SubSlotModifier = subSlotModifier;
        RespecInheritance = respecInheritance ?? throw new ArgumentNullException(nameof(respecInheritance));
    }

    public string Id { get; }

    public string Archetype { get; }

    public string Rarity { get; }

    public string Element { get; }

    public string CorruptionBehavior { get; }

    public KungFuStateDefinition Normal { get; }

    public KungFuStateDefinition? AltState { get; }

    /// <summary>Attenuation applied when this kungfu is equipped in the sub slot; null when absent.</summary>
    public KungFuSubSlotModifier? SubSlotModifier { get; }

    public RespecTraitDefinition RespecInheritance { get; }
}

/// <summary>One side of a kungfu's dual state (normal or alt/awakened).</summary>
public sealed class KungFuStateDefinition
{
    public KungFuStateDefinition(
        string name,
        string desc,
        IReadOnlyList<KungFuTierDefinition>? tiers,
        IReadOnlyList<KungFuTriggerDefinition>? triggers)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Desc = desc ?? throw new ArgumentNullException(nameof(desc));
        Tiers = tiers is null ? Array.Empty<KungFuTierDefinition>() : Array.AsReadOnly(tiers.ToArray());
        Triggers = triggers is null
            ? Array.Empty<KungFuTriggerDefinition>()
            : Array.AsReadOnly(triggers.ToArray());
    }

    public string Name { get; }

    public string Desc { get; }

    /// <summary>Level 1..N tiers of the normal state; empty for single-form alt states.</summary>
    public IReadOnlyList<KungFuTierDefinition> Tiers { get; }

    /// <summary>Triggers active directly at state level (used by the alt/awakened state).</summary>
    public IReadOnlyList<KungFuTriggerDefinition> Triggers { get; }
}

/// <summary>One breakthrough level (1 重 / 2 重) of a kungfu's normal state.</summary>
public sealed class KungFuTierDefinition
{
    public KungFuTierDefinition(
        int level,
        string desc,
        KungFuBreakthroughCondition? breakthrough,
        IReadOnlyList<KungFuTriggerDefinition> triggers)
    {
        Level = level;
        Desc = desc ?? throw new ArgumentNullException(nameof(desc));
        Breakthrough = breakthrough;
        ArgumentNullException.ThrowIfNull(triggers);
        Triggers = Array.AsReadOnly(triggers.ToArray());
    }

    public int Level { get; }

    public string Desc { get; }

    /// <summary>Condition that upgrades the kungfu into this tier mid-combat; null for the base tier.</summary>
    public KungFuBreakthroughCondition? Breakthrough { get; }

    public IReadOnlyList<KungFuTriggerDefinition> Triggers { get; }
}

/// <summary>Mid-combat breakthrough condition: event name plus number of occurrences required.</summary>
public sealed class KungFuBreakthroughCondition
{
    public KungFuBreakthroughCondition(string @event, int targetCount)
    {
        Event = @event ?? throw new ArgumentNullException(nameof(@event));
        TargetCount = targetCount;
    }

    public string Event { get; }

    public int TargetCount { get; }
}

/// <summary>Event listener registered by a kungfu or tier; fires its effects when the event occurs.</summary>
public sealed class KungFuTriggerDefinition
{
    public KungFuTriggerDefinition(string @event, IReadOnlyList<KungFuEffectDefinition> effects)
    {
        Event = @event ?? throw new ArgumentNullException(nameof(@event));
        ArgumentNullException.ThrowIfNull(effects);
        Effects = Array.AsReadOnly(effects.ToArray());
    }

    public string Event { get; }

    public IReadOnlyList<KungFuEffectDefinition> Effects { get; }
}

/// <summary>
/// One effect entry used by kungfu triggers and respec traits. The atomic payload reuses
/// <see cref="CardEffectDefinition"/> so the same Sprint 3 effect interpreter handles both cards and kungfus;
/// <see cref="Event"/> is only populated for respec inheritance effects, which carry their own event name.
/// </summary>
public sealed class KungFuEffectDefinition
{
    public KungFuEffectDefinition(string? @event, CardEffectDefinition effect)
    {
        Event = @event;
        Effect = effect ?? throw new ArgumentNullException(nameof(effect));
    }

    public string? Event { get; }

    public CardEffectDefinition Effect { get; }

    public string Op => Effect.Op;

    public string Target => Effect.Target;

    public int Base => Effect.Base;

    public int Upgraded => Effect.Upgraded;

    public int Hits => Effect.Hits;

    public bool IgnoreBlock => Effect.IgnoreBlock;

    public bool IgnoreBoneArmor => Effect.IgnoreBoneArmor;

    public string? Condition => Effect.Condition;

    public IReadOnlyList<CardEffectDefinition>? Then => Effect.Then;

    public IReadOnlyList<CardEffectDefinition>? IfTrue => Effect.IfTrue;

    public IReadOnlyList<CardEffectDefinition>? IfFalse => Effect.IfFalse;

    public string? Resource => Effect.Resource;

    public int PerStackBonus => Effect.PerStackBonus;

    public int PerStackUpgradedBonus => Effect.PerStackUpgradedBonus;

    public string? Status => Effect.Status;

    public string? CardId => Effect.CardId;

    public string? Zone => Effect.Zone;

    public int Count => Effect.Count;

    public IReadOnlyList<string>? CardFilter => Effect.CardFilter;

    public string? ParryStyle => Effect.ParryStyle;

    public int CounterReflectPercent => Effect.CounterReflectPercent;

    public IReadOnlyList<CardEffectDefinition>? ParryCounterEffects => Effect.ParryCounterEffects;

    public string? ScaleBy => Effect.ScaleBy;

    public int ScaleFactor => Effect.ScaleFactor;

    public int ScaleUpgradedFactor => Effect.ScaleUpgradedFactor;

    public int RatioPercent => Effect.RatioPercent;

    public int HealPerStack => Effect.HealPerStack;

    public int PostureBreakPerStacks => Effect.PostureBreakPerStacks;

    public int QiPerStacks => Effect.QiPerStacks;

    public string? PowerId => Effect.PowerId;

    public int CostDelta => Effect.CostDelta;

    public string? FilterTag => Effect.FilterTag;

    public bool IncludeBoneArmor => Effect.IncludeBoneArmor;

    public int MaxTriggersPerCombat => Effect.MaxTriggersPerCombat;
}

/// <summary>Attenuation for equipping a kungfu in the sub slot (辅修).</summary>
public sealed class KungFuSubSlotModifier
{
    public KungFuSubSlotModifier(int scalePercent, string desc)
    {
        ScalePercent = scalePercent;
        Desc = desc ?? throw new ArgumentNullException(nameof(desc));
    }

    public int ScalePercent { get; }

    public string Desc { get; }
}

/// <summary>
/// Permanent trait granted when a kungfu that reached <see cref="MinLevelRequired"/> is respecced (散功底蕴).
/// </summary>
public sealed class RespecTraitDefinition
{
    public RespecTraitDefinition(
        int minLevelRequired,
        string traitId,
        string name,
        string desc,
        IReadOnlyList<KungFuEffectDefinition> effects)
    {
        MinLevelRequired = minLevelRequired;
        TraitId = traitId ?? throw new ArgumentNullException(nameof(traitId));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Desc = desc ?? throw new ArgumentNullException(nameof(desc));
        ArgumentNullException.ThrowIfNull(effects);
        Effects = Array.AsReadOnly(effects.ToArray());
    }

    public int MinLevelRequired { get; }

    public string TraitId { get; }

    public string Name { get; }

    public string Desc { get; }

    public IReadOnlyList<KungFuEffectDefinition> Effects { get; }
}
