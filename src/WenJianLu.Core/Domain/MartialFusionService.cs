using WenJianLu.Core.Data;

namespace WenJianLu.Core.Domain;

/// <summary>
/// Outcome of one 客栈武学融通: the purified self-created ultimate plus provenance and the
/// number of corruption-cost effects stripped during purification.
/// </summary>
public sealed record FusionResult(
    CardDefinition FusedUltimate,
    string SourceCommonerCardId,
    string SourceEldritchUltimateId,
    int StrippedCostEffectCount);

/// <summary>
/// 客栈武学融通：将 1 张凡人市井外功牌与 1 张克系正派绝学牌拆解去魅，生成 1 张无污染代价的
/// 自创绝学牌（<c>corruptionBehavior: "AWAKEN_PURIFY"</c>，可装入 1 号独立绝学槽）。
/// <para>
/// Purification recursively removes every <c>INJECT_CARD</c> (污染注入)、<c>LOSE_HP</c> (自损气血)
/// 与正向 <c>MODIFY_INSIGHT</c> (<c>Base &gt; 0 || Upgraded &gt; 0</c>) effect from both states, counts
/// each stripped occurrence, and marks every surviving <c>DEAL_DAMAGE</c> in the variant state with
/// <c>IgnoreBoneArmor = true</c> so the fused ultimate inherits the commoner 去魅破骨甲 trait.
/// </para>
/// </summary>
public static class MartialFusionService
{
    private const string CommonerArchetype = "COMMONER";
    private const string CorruptBehavior = "CORRUPT";
    private const string AwakenPurifyBehavior = "AWAKEN_PURIFY";
    private const string UltimateRarity = "ULTIMATE";
    private const string SpecialChaidaoId = "sj_chaidao";
    private const string SpecialWanjianId = "qc_wanjian";
    private const string SpecialFusedName = "劈柴·断星式";

    public static FusionResult Fuse(
        CardDefinition commonerCard,
        CardDefinition eldritchUltimate,
        string? customName = null)
    {
        ArgumentNullException.ThrowIfNull(commonerCard);
        ArgumentNullException.ThrowIfNull(eldritchUltimate);

        if (!string.Equals(commonerCard.Archetype, CommonerArchetype, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Martial fusion requires a COMMONER (凡人市井) card, but '{commonerCard.Id}' has archetype '{commonerCard.Archetype}'.",
                nameof(commonerCard));
        }

        if (!eldritchUltimate.CanSlotAsUltimate)
        {
            throw new ArgumentException(
                $"Martial fusion requires an ultimate card (canSlotAsUltimate == true), but '{eldritchUltimate.Id}' is not slottable.",
                nameof(eldritchUltimate));
        }

        if (!string.Equals(eldritchUltimate.CorruptionBehavior?.Trim(), CorruptBehavior, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Martial fusion requires a CORRUPT (克系) ultimate, but '{eldritchUltimate.Id}' has corruptionBehavior '{eldritchUltimate.CorruptionBehavior}'.",
                nameof(eldritchUltimate));
        }

        var strippedCount = 0;
        var normalEffects = PurifyEffects(eldritchUltimate.NormalState.Effects, markBoneArmorBreak: false, ref strippedCount);

        var altSource = eldritchUltimate.AltState?.Effects ?? normalEffects;
        var altSourceAlreadyPurified = eldritchUltimate.AltState is null;
        var altEffects = altSourceAlreadyPurified
            ? MarkBoneArmorBreak(altSource!)
            : PurifyEffects(altSource, markBoneArmorBreak: true, ref strippedCount);

        var isSpecialPair = string.Equals(commonerCard.Id, SpecialChaidaoId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(eldritchUltimate.Id, SpecialWanjianId, StringComparison.OrdinalIgnoreCase);
        var trimmedCustom = string.IsNullOrWhiteSpace(customName) ? null : customName.Trim();
        var coreName = trimmedCustom
            ?? (isSpecialPair
                ? SpecialFusedName
                : $"{commonerCard.NormalState.Name}·{eldritchUltimate.NormalState.Name}");
        var normalName = trimmedCustom is not null
            ? trimmedCustom
            : isSpecialPair
                ? SpecialFusedName
                : $"【融通】{coreName}";
        var altName = $"【去魅】{coreName}";

        var normalFlavor = $"以市井俗招《{commonerCard.NormalState.Name}》化去《{eldritchUltimate.NormalState.Name}》的克系污染，融通而成的自创去魅绝学。";
        var altFlavor = $"去魅觉醒：{commonerCard.NormalState.Name}的破骨甲刀意融入绝学，招招直透骨甲且不染污染。";
        var normalArt = commonerCard.NormalState.ArtOverlayId;
        var altArt = commonerCard.AltState?.ArtOverlayId ?? commonerCard.NormalState.ArtOverlayId;

        var normalState = new CardStateDefinition(
            normalName,
            normalFlavor,
            normalArt,
            eldritchUltimate.NormalState.Cost,
            normalEffects);
        var altState = new CardStateDefinition(
            altName,
            altFlavor,
            altArt,
            eldritchUltimate.AltState?.Cost ?? eldritchUltimate.NormalState.Cost,
            altEffects);

        var fused = new CardDefinition(
            id: $"fused_{commonerCard.Id}_{eldritchUltimate.Id}",
            archetype: CommonerArchetype,
            rarity: UltimateRarity,
            cardType: eldritchUltimate.CardType,
            comboRole: eldritchUltimate.ComboRole,
            parryStyle: eldritchUltimate.ParryStyle,
            canSlotAsUltimate: true,
            corruptionBehavior: AwakenPurifyBehavior,
            normalState: normalState,
            altState: altState,
            isPollution: false,
            unplayable: false,
            exhaustOnPlay: eldritchUltimate.ExhaustOnPlay,
            retainInHand: false);

        return new FusionResult(fused, commonerCard.Id, eldritchUltimate.Id, strippedCount);
    }

    private static bool IsStrippedCostEffect(CardEffectDefinition effect)
    {
        var op = effect.Op.Trim().ToUpperInvariant();
        return op switch
        {
            "INJECT_CARD" => true,
            "LOSE_HP" => true,
            "MODIFY_INSIGHT" => effect.Base > 0 || effect.Upgraded > 0,
            _ => false,
        };
    }

    private static IReadOnlyList<CardEffectDefinition> PurifyEffects(
        IReadOnlyList<CardEffectDefinition> effects,
        bool markBoneArmorBreak,
        ref int strippedCount)
    {
        var result = new List<CardEffectDefinition>(effects.Count);
        foreach (var effect in effects)
        {
            if (IsStrippedCostEffect(effect))
            {
                strippedCount++;
                continue;
            }

            result.Add(TransformEffect(effect, markBoneArmorBreak, ref strippedCount));
        }

        return Array.AsReadOnly(result.ToArray());
    }

    private static CardEffectDefinition TransformEffect(
        CardEffectDefinition effect,
        bool markBoneArmorBreak,
        ref int strippedCount)
    {
        var then = effect.Then is null ? null : PurifyEffects(effect.Then, markBoneArmorBreak, ref strippedCount);
        var ifTrue = effect.IfTrue is null ? null : PurifyEffects(effect.IfTrue, markBoneArmorBreak, ref strippedCount);
        var ifFalse = effect.IfFalse is null ? null : PurifyEffects(effect.IfFalse, markBoneArmorBreak, ref strippedCount);
        var parryCounter = effect.ParryCounterEffects is null
            ? null
            : PurifyEffects(effect.ParryCounterEffects, markBoneArmorBreak, ref strippedCount);

        var isAltDamage = markBoneArmorBreak
            && string.Equals(effect.Op.Trim(), "DEAL_DAMAGE", StringComparison.OrdinalIgnoreCase);

        return new CardEffectDefinition(
            op: effect.Op,
            target: effect.Target,
            @base: effect.Base,
            upgraded: effect.Upgraded,
            hits: effect.Hits,
            ignoreBlock: effect.IgnoreBlock,
            ignoreBoneArmor: effect.IgnoreBoneArmor || isAltDamage,
            condition: effect.Condition,
            then: then,
            ifTrue: ifTrue,
            ifFalse: ifFalse,
            resource: effect.Resource,
            perStackBonus: effect.PerStackBonus,
            perStackUpgradedBonus: effect.PerStackUpgradedBonus,
            status: effect.Status,
            cardId: effect.CardId,
            zone: effect.Zone,
            count: effect.Count,
            cardFilter: effect.CardFilter,
            parryStyle: effect.ParryStyle,
            counterReflectPercent: effect.CounterReflectPercent,
            parryCounterEffects: parryCounter,
            scaleBy: effect.ScaleBy,
            scaleFactor: effect.ScaleFactor,
            scaleUpgradedFactor: effect.ScaleUpgradedFactor,
            ratioPercent: effect.RatioPercent,
            healPerStack: effect.HealPerStack,
            postureBreakPerStacks: effect.PostureBreakPerStacks,
            qiPerStacks: effect.QiPerStacks,
            powerId: effect.PowerId,
            costDelta: effect.CostDelta,
            filterTag: effect.FilterTag,
            includeBoneArmor: effect.IncludeBoneArmor,
            maxTriggersPerCombat: effect.MaxTriggersPerCombat);
    }

    /// <summary>
    /// Clone an already-purified effect list into the variant state, forcing bone-armor piercing on
    /// every <c>DEAL_DAMAGE</c> (including nested conditional branches). No effects are stripped.
    /// </summary>
    private static IReadOnlyList<CardEffectDefinition> MarkBoneArmorBreak(IReadOnlyList<CardEffectDefinition> effects)
    {
        var result = new List<CardEffectDefinition>(effects.Count);
        foreach (var effect in effects)
        {
            result.Add(MarkEffectBoneArmorBreak(effect));
        }

        return Array.AsReadOnly(result.ToArray());
    }

    private static CardEffectDefinition MarkEffectBoneArmorBreak(CardEffectDefinition effect)
    {
        var then = effect.Then is null ? null : MarkBoneArmorBreak(effect.Then);
        var ifTrue = effect.IfTrue is null ? null : MarkBoneArmorBreak(effect.IfTrue);
        var ifFalse = effect.IfFalse is null ? null : MarkBoneArmorBreak(effect.IfFalse);
        var parryCounter = effect.ParryCounterEffects is null ? null : MarkBoneArmorBreak(effect.ParryCounterEffects);
        var isDamage = string.Equals(effect.Op.Trim(), "DEAL_DAMAGE", StringComparison.OrdinalIgnoreCase);

        return new CardEffectDefinition(
            op: effect.Op,
            target: effect.Target,
            @base: effect.Base,
            upgraded: effect.Upgraded,
            hits: effect.Hits,
            ignoreBlock: effect.IgnoreBlock,
            ignoreBoneArmor: effect.IgnoreBoneArmor || isDamage,
            condition: effect.Condition,
            then: then,
            ifTrue: ifTrue,
            ifFalse: ifFalse,
            resource: effect.Resource,
            perStackBonus: effect.PerStackBonus,
            perStackUpgradedBonus: effect.PerStackUpgradedBonus,
            status: effect.Status,
            cardId: effect.CardId,
            zone: effect.Zone,
            count: effect.Count,
            cardFilter: effect.CardFilter,
            parryStyle: effect.ParryStyle,
            counterReflectPercent: effect.CounterReflectPercent,
            parryCounterEffects: parryCounter,
            scaleBy: effect.ScaleBy,
            scaleFactor: effect.ScaleFactor,
            scaleUpgradedFactor: effect.ScaleUpgradedFactor,
            ratioPercent: effect.RatioPercent,
            healPerStack: effect.HealPerStack,
            postureBreakPerStacks: effect.PostureBreakPerStacks,
            qiPerStacks: effect.QiPerStacks,
            powerId: effect.PowerId,
            costDelta: effect.CostDelta,
            filterTag: effect.FilterTag,
            includeBoneArmor: effect.IncludeBoneArmor,
            maxTriggersPerCombat: effect.MaxTriggersPerCombat);
    }
}
