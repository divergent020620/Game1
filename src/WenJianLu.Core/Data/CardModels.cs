using System.Collections.ObjectModel;

namespace WenJianLu.Core.Data;

public sealed class CardCatalog
{
    public CardCatalog(
        IReadOnlyDictionary<string, CardDefinition> cardsById,
        IReadOnlyList<string> starterDeckCardIds)
    {
        ArgumentNullException.ThrowIfNull(cardsById);
        ArgumentNullException.ThrowIfNull(starterDeckCardIds);

        CardsById = new ReadOnlyDictionary<string, CardDefinition>(
            new Dictionary<string, CardDefinition>(cardsById, StringComparer.Ordinal));
        StarterDeckCardIds = Array.AsReadOnly(starterDeckCardIds.ToArray());
    }

    public IReadOnlyDictionary<string, CardDefinition> CardsById { get; }

    public IReadOnlyList<string> StarterDeckCardIds { get; }
}

public sealed class CardDefinition
{
    public CardDefinition(
        string id,
        string archetype,
        string rarity,
        string cardType,
        string comboRole,
        string parryStyle,
        bool canSlotAsUltimate,
        string corruptionBehavior,
        CardStateDefinition normalState,
        CardStateDefinition? altState,
        bool isPollution = false,
        bool unplayable = false,
        bool exhaustOnPlay = false,
        bool retainInHand = false)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Archetype = archetype ?? throw new ArgumentNullException(nameof(archetype));
        Rarity = rarity ?? throw new ArgumentNullException(nameof(rarity));
        CardType = cardType ?? throw new ArgumentNullException(nameof(cardType));
        ComboRole = comboRole ?? throw new ArgumentNullException(nameof(comboRole));
        ParryStyle = parryStyle ?? throw new ArgumentNullException(nameof(parryStyle));
        CanSlotAsUltimate = canSlotAsUltimate;
        CorruptionBehavior = corruptionBehavior ?? throw new ArgumentNullException(nameof(corruptionBehavior));
        NormalState = normalState ?? throw new ArgumentNullException(nameof(normalState));
        AltState = altState;
        IsPollution = isPollution;
        Unplayable = unplayable;
        ExhaustOnPlay = exhaustOnPlay;
        RetainInHand = retainInHand;
    }

    public string Id { get; }

    public string Archetype { get; }

    public string Rarity { get; }

    public string CardType { get; }

    public string ComboRole { get; }

    public string ParryStyle { get; }

    public bool CanSlotAsUltimate { get; }

    public string CorruptionBehavior { get; }

    public CardStateDefinition NormalState { get; }

    public CardStateDefinition? AltState { get; }

    /// <summary>True for the three Cthulhu pollution cards (呓语/活卵/癫狂).</summary>
    public bool IsPollution { get; }

    /// <summary>Unplayable pollution cards are rejected by PlayCard and may declare an empty effect list.</summary>
    public bool Unplayable { get; }

    /// <summary>Moves the card to the exhaust pile after it resolves instead of the discard pile.</summary>
    public bool ExhaustOnPlay { get; }

    /// <summary>Card stays in hand at end of turn instead of being discarded (癫狂/活卵).</summary>
    public bool RetainInHand { get; }
}

public sealed class CardStateDefinition
{
    public CardStateDefinition(
        string name,
        string flavorText,
        string artOverlayId,
        int cost,
        IReadOnlyList<CardEffectDefinition> effects)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        FlavorText = flavorText ?? throw new ArgumentNullException(nameof(flavorText));
        ArtOverlayId = artOverlayId ?? throw new ArgumentNullException(nameof(artOverlayId));
        Cost = cost;
        ArgumentNullException.ThrowIfNull(effects);
        Effects = Array.AsReadOnly(effects.ToArray());
    }

    public string Name { get; }

    public string FlavorText { get; }

    public string ArtOverlayId { get; }

    public int Cost { get; }

    public IReadOnlyList<CardEffectDefinition> Effects { get; }
}

/// <summary>
/// One atomic effect entry from the card JSON schema. Sprint 1 callers only use
/// <see cref="Op"/>, <see cref="Target"/>, <see cref="Base"/> and <see cref="Upgraded"/>; every Sprint 2
/// field is optional and defaults to the Sprint 1 behaviour.
/// </summary>
/// <remarks>
/// Field semantics used by the effect interpreter:
/// <list type="bullet">
/// <item><see cref="Hits"/>: number of repeated strikes for a damage effect (damage × hits).</item>
/// <item><see cref="IgnoreBlock"/> / <see cref="IgnoreBoneArmor"/>: piercing damage skips block / bone armor.</item>
/// <item><see cref="Condition"/>: predicate name evaluated by <c>CONDITIONAL</c> and <c>BRANCH_DAMAGE</c>
/// (e.g. <c>IS_FIRST_CARD_OF_TURN</c>, <c>COMBO_CHAINER_TRIGGERED</c>, <c>COMBO_FINISHER_TRIGGERED</c>,
/// <c>TARGET_HAS_BLOCK_OR_DEFEND_INTENT</c>).</item>
/// <item><see cref="Then"/>: sub-effects executed by <c>CONDITIONAL</c> when its condition holds, and the
/// follow-up sub-effects executed by <c>BURN_POLLUTION</c> only when at least one pollution card was burned.</item>
/// <item><see cref="IfTrue"/> / <see cref="IfFalse"/>: branch effect lists for <c>BRANCH_DAMAGE</c>.</item>
/// <item><see cref="Resource"/>: resource name for <c>GAIN_RESOURCE</c> / <c>CONSUME_RESOURCE_DAMAGE</c>
/// (e.g. <c>SWORD_INTENT</c>); <see cref="PerStackBonus"/> / <see cref="PerStackUpgradedBonus"/> add per-stack
/// damage when consuming that resource.</item>
/// <item><see cref="Status"/>: status ID applied by <c>APPLY_STATUS</c> (e.g. <c>INTERNAL_INJURY</c>).</item>
/// <item><see cref="CardId"/> / <see cref="Zone"/> / <see cref="Count"/> / <see cref="CardFilter"/>: card injection
/// and pollution burning parameters (<c>HAND</c>, <c>DISCARD_PILE</c>, <c>DRAW_PILE</c>).</item>
/// <item><see cref="ParryStyle"/>: <c>SOFT</c> or <c>HARD</c> listener attached by <c>APPLY_PARRY</c>.
/// <see cref="ParryCounterEffects"/> are queued when the listener matches an enemy attack (target
/// <c>ATTACKER</c> refers to the attacking enemy); <see cref="CounterReflectPercent"/> reflects that percentage
/// of the incoming damage back to the attacker.</item>
/// <item><see cref="ScaleBy"/> / <see cref="ScaleFactor"/> / <see cref="ScaleUpgradedFactor"/>: dynamic scaling
/// for Sprint 3 effects (e.g. <c>HAND_COUNT</c>, <c>POLLUTION_IN_HAND</c>, <c>TARGET_DEBT</c>,
/// <c>CARDS_PLAYED_THIS_TURN</c>, <c>DAMAGE_TAKEN_COUNT</c>, <c>BURNED_POLLUTION_COUNT</c>,
/// <c>COMBO_COUNT_THIS_TURN</c>).</item>
/// <item><see cref="RatioPercent"/>: percentage of a resource or debt consumed by an effect (defaults to 100;
/// e.g. <c>CONSUME_DEBT_DAMAGE</c> uses 50 for a half-settle).</item>
/// <item><see cref="HealPerStack"/> / <see cref="PostureBreakPerStacks"/> / <see cref="QiPerStacks"/>: per-stack
/// conversions used by debt-settling effects (heal per stack, posture break per N stacks, qi refund per N stacks).</item>
/// <item><see cref="PowerId"/>: persistent power registered by <c>REGISTER_POWER</c>; <see cref="CostDelta"/>:
/// temporary cost change for <c>MODIFY_NEXT_CARD_COST</c>; <see cref="FilterTag"/>: card/tag filter used by
/// <c>PULL_CARD</c> and tagged modifiers.</item>
/// <item><see cref="IncludeBoneArmor"/>: whether piercing damage also ignores bone armor; <see cref="MaxTriggersPerCombat"/>:
/// per-combat trigger cap (0 means unlimited).</item>
/// </list>
/// </remarks>
public sealed class CardEffectDefinition
{
    public CardEffectDefinition(
        string op,
        string target,
        int @base,
        int upgraded,
        int hits = 1,
        bool ignoreBlock = false,
        bool ignoreBoneArmor = false,
        string? condition = null,
        IReadOnlyList<CardEffectDefinition>? then = null,
        IReadOnlyList<CardEffectDefinition>? ifTrue = null,
        IReadOnlyList<CardEffectDefinition>? ifFalse = null,
        string? resource = null,
        int perStackBonus = 0,
        int perStackUpgradedBonus = 0,
        string? status = null,
        string? cardId = null,
        string? zone = null,
        int count = 0,
        IReadOnlyList<string>? cardFilter = null,
        string? parryStyle = null,
        int counterReflectPercent = 0,
        IReadOnlyList<CardEffectDefinition>? parryCounterEffects = null,
        string? scaleBy = null,
        int scaleFactor = 0,
        int scaleUpgradedFactor = 0,
        int ratioPercent = 100,
        int healPerStack = 0,
        int postureBreakPerStacks = 0,
        int qiPerStacks = 0,
        string? powerId = null,
        int costDelta = 0,
        string? filterTag = null,
        bool includeBoneArmor = false,
        int maxTriggersPerCombat = 0)
    {
        Op = op ?? throw new ArgumentNullException(nameof(op));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        Base = @base;
        Upgraded = upgraded;
        Hits = hits;
        IgnoreBlock = ignoreBlock;
        IgnoreBoneArmor = ignoreBoneArmor;
        Condition = condition;
        Then = CopyEffects(then);
        IfTrue = CopyEffects(ifTrue);
        IfFalse = CopyEffects(ifFalse);
        Resource = resource;
        PerStackBonus = perStackBonus;
        PerStackUpgradedBonus = perStackUpgradedBonus;
        Status = status;
        CardId = cardId;
        Zone = zone;
        Count = count;
        CardFilter = cardFilter is null ? null : Array.AsReadOnly(cardFilter.ToArray());
        ParryStyle = parryStyle;
        CounterReflectPercent = counterReflectPercent;
        ParryCounterEffects = CopyEffects(parryCounterEffects);
        ScaleBy = scaleBy;
        ScaleFactor = scaleFactor;
        ScaleUpgradedFactor = scaleUpgradedFactor;
        RatioPercent = ratioPercent;
        HealPerStack = healPerStack;
        PostureBreakPerStacks = postureBreakPerStacks;
        QiPerStacks = qiPerStacks;
        PowerId = powerId;
        CostDelta = costDelta;
        FilterTag = filterTag;
        IncludeBoneArmor = includeBoneArmor;
        MaxTriggersPerCombat = maxTriggersPerCombat;
    }

    public string Op { get; }

    public string Target { get; }

    public int Base { get; }

    public int Upgraded { get; }

    public int Hits { get; }

    public bool IgnoreBlock { get; }

    public bool IgnoreBoneArmor { get; }

    public string? Condition { get; }

    public IReadOnlyList<CardEffectDefinition>? Then { get; }

    public IReadOnlyList<CardEffectDefinition>? IfTrue { get; }

    public IReadOnlyList<CardEffectDefinition>? IfFalse { get; }

    public string? Resource { get; }

    public int PerStackBonus { get; }

    public int PerStackUpgradedBonus { get; }

    public string? Status { get; }

    public string? CardId { get; }

    public string? Zone { get; }

    public int Count { get; }

    public IReadOnlyList<string>? CardFilter { get; }

    public string? ParryStyle { get; }

    public int CounterReflectPercent { get; }

    public IReadOnlyList<CardEffectDefinition>? ParryCounterEffects { get; }

    /// <summary>Dynamic scaling source name (e.g. <c>HAND_COUNT</c>, <c>TARGET_DEBT</c>).</summary>
    public string? ScaleBy { get; }

    public int ScaleFactor { get; }

    public int ScaleUpgradedFactor { get; }

    /// <summary>Percentage of the resource / debt consumed by the effect; defaults to 100.</summary>
    public int RatioPercent { get; }

    public int HealPerStack { get; }

    public int PostureBreakPerStacks { get; }

    public int QiPerStacks { get; }

    /// <summary>Identifier of the persistent power registered by <c>REGISTER_POWER</c>.</summary>
    public string? PowerId { get; }

    public int CostDelta { get; }

    public string? FilterTag { get; }

    public bool IncludeBoneArmor { get; }

    /// <summary>Maximum number of times this effect may trigger per combat; 0 means unlimited.</summary>
    public int MaxTriggersPerCombat { get; }

    private static IReadOnlyList<CardEffectDefinition>? CopyEffects(IReadOnlyList<CardEffectDefinition>? effects)
        => effects is null ? null : Array.AsReadOnly(effects.ToArray());
}
