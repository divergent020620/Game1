using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using Xunit;

namespace WenJianLu.Core.Tests.Domain;

public sealed class UltimateAndFusionTests
{
    // ---- UltimateSlotModule ----

    [Fact]
    public void UltimateSlot_Defaults_EmptyNotReadyWithTwoTurnCooldown()
    {
        var slot = new UltimateSlotModule();

        Assert.Equal(2, UltimateSlotModule.DefaultCooldownTurns);
        Assert.Equal(2, slot.MaxCooldown);
        Assert.Equal(0, slot.CooldownRemaining);
        Assert.Null(slot.SlottedUltimate);
        Assert.False(slot.HasUltimate);
        Assert.False(slot.IsReady);

        var snapshot = slot.GetSnapshot();
        Assert.Null(snapshot.CardId);
        Assert.Null(snapshot.EffectiveName);
        Assert.Equal(0, snapshot.Cost);
        Assert.Equal(0, snapshot.CooldownRemaining);
        Assert.Equal(2, snapshot.MaxCooldown);
        Assert.False(snapshot.IsReady);
        Assert.False(snapshot.RequiresEnemyTarget);
    }

    [Fact]
    public void Equip_RejectsNullAndNonUltimateCards()
    {
        var slot = new UltimateSlotModule();
        var commonerCard = BuildChaidaoCard();

        Assert.Throws<ArgumentNullException>(() => slot.Equip(null!));
        var ex = Assert.Throws<ArgumentException>(() => slot.Equip(commonerCard));
        Assert.Contains("canSlotAsUltimate", ex.Message, StringComparison.Ordinal);
        Assert.False(slot.HasUltimate);
        Assert.False(slot.IsReady);
    }

    [Fact]
    public void Equip_UltimateCard_StartsReadyWithSnapshotProjection()
    {
        var slot = new UltimateSlotModule();
        var ultimate = BuildSingleTargetUltimate();

        slot.Equip(ultimate);

        Assert.True(slot.HasUltimate);
        Assert.Same(ultimate, slot.SlottedUltimate);
        Assert.Equal(0, slot.CooldownRemaining);
        Assert.True(slot.IsReady);

        var snapshot = slot.GetSnapshot();
        Assert.Equal("qc_dianxing", snapshot.CardId);
        Assert.Equal("点星剑", snapshot.EffectiveName);
        Assert.Equal(2, snapshot.Cost);
        Assert.Equal(0, snapshot.CooldownRemaining);
        Assert.Equal(2, snapshot.MaxCooldown);
        Assert.True(snapshot.IsReady);
        Assert.True(snapshot.RequiresEnemyTarget);
    }

    [Fact]
    public void Snapshot_RequiresEnemyTarget_IsFalseForAllEnemyOnlyUltimate()
    {
        var slot = new UltimateSlotModule();
        slot.Equip(BuildAllEnemiesUltimate());

        var snapshot = slot.GetSnapshot();

        Assert.False(snapshot.RequiresEnemyTarget);
        Assert.Equal("万剑归宗", snapshot.EffectiveName);
    }

    [Fact]
    public void OnCast_EntersTwoTurnCooldownAndTurnStartTicksDownToReady()
    {
        var slot = new UltimateSlotModule();
        slot.Equip(BuildWanJianGuiZong());

        slot.OnCast();

        Assert.Equal(2, slot.CooldownRemaining);
        Assert.False(slot.IsReady);
        Assert.False(slot.GetSnapshot().IsReady);
        Assert.Equal(2, slot.GetSnapshot().CooldownRemaining);

        slot.OnTurnStart();
        Assert.Equal(1, slot.CooldownRemaining);
        Assert.False(slot.IsReady);

        slot.OnTurnStart();
        Assert.Equal(0, slot.CooldownRemaining);
        Assert.True(slot.IsReady);

        // Further turn starts clamp at zero instead of going negative.
        slot.OnTurnStart();
        Assert.Equal(0, slot.CooldownRemaining);
        Assert.True(slot.IsReady);
    }

    [Fact]
    public void OnCast_WithoutSlottedUltimate_Throws()
    {
        var slot = new UltimateSlotModule();

        Assert.Throws<InvalidOperationException>(() => slot.OnCast());
    }

    [Fact]
    public void ReduceCooldown_FromParryOrCombo_ClampsAtZeroAndReturnsAppliedAmount()
    {
        var slot = new UltimateSlotModule();
        slot.Equip(BuildWanJianGuiZong());
        slot.OnCast();

        Assert.Equal(1, slot.ReduceCooldown(1));
        Assert.Equal(1, slot.CooldownRemaining);

        Assert.Equal(0, slot.ReduceCooldown(-3));
        Assert.Equal(1, slot.CooldownRemaining);

        Assert.Equal(1, slot.ReduceCooldown(5));
        Assert.Equal(0, slot.CooldownRemaining);
        Assert.True(slot.IsReady);

        Assert.Equal(0, slot.ReduceCooldown(1));
        Assert.Equal(0, slot.CooldownRemaining);
    }

    [Fact]
    public void Equip_AndClear_ResetCooldownState()
    {
        var slot = new UltimateSlotModule();
        slot.Equip(BuildWanJianGuiZong());
        slot.OnCast();
        Assert.Equal(2, slot.CooldownRemaining);

        var replacement = BuildAllEnemiesUltimate();
        slot.Equip(replacement);
        Assert.Same(replacement, slot.SlottedUltimate);
        Assert.Equal(0, slot.CooldownRemaining);
        Assert.True(slot.IsReady);

        slot.OnCast();
        slot.Clear();
        Assert.False(slot.HasUltimate);
        Assert.Null(slot.SlottedUltimate);
        Assert.Equal(0, slot.CooldownRemaining);
        Assert.False(slot.IsReady);
    }

    [Fact]
    public void Constructor_RejectsNegativeCooldown()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UltimateSlotModule(-1));
        Assert.Equal(3, new UltimateSlotModule(3).MaxCooldown);
    }

    // ---- MartialFusionService ----

    [Fact]
    public void Fuse_RejectsNullArguments()
    {
        var chaidao = BuildChaidaoCard();
        var wanjian = BuildWanJianGuiZong();

        Assert.Throws<ArgumentNullException>(() => MartialFusionService.Fuse(null!, wanjian));
        Assert.Throws<ArgumentNullException>(() => MartialFusionService.Fuse(chaidao, null!));
    }

    [Fact]
    public void Fuse_RejectsNonCommonerFirstCard()
    {
        var qingcheng = Card(
            "qc_bajian",
            "QINGCHENG",
            "COMMON",
            "CORRUPT",
            canSlotAsUltimate: false,
            normal: State("拔剑式", 0, Effect("DEAL_DAMAGE", "SINGLE_ENEMY", 5, 8)));

        var ex = Assert.Throws<ArgumentException>(() => MartialFusionService.Fuse(qingcheng, BuildWanJianGuiZong()));
        Assert.Contains("COMMONER", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Fuse_RejectsNonUltimateEldritchCard()
    {
        var chaidao = BuildChaidaoCard();

        var ex = Assert.Throws<ArgumentException>(() => MartialFusionService.Fuse(chaidao, chaidao));
        Assert.Contains("canSlotAsUltimate", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Fuse_RejectsUltimateThatIsNotCorrupt()
    {
        var chaidao = BuildChaidaoCard();
        var awakenUltimate = Card(
            "qc_purified_ultimate",
            "QINGCHENG",
            "ULTIMATE",
            "AWAKEN_PURIFY",
            canSlotAsUltimate: true,
            normal: State("清心剑式", 3, Effect("DEAL_DAMAGE", "ALL_ENEMIES", 14, 18)),
            alt: State("【去魅】清心剑式", 3, Effect("DEAL_DAMAGE", "ALL_ENEMIES", 18, 22)));

        var ex = Assert.Throws<ArgumentException>(() => MartialFusionService.Fuse(chaidao, awakenUltimate));
        Assert.Contains("CORRUPT", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Fuse_ChaidaoAndWanjianGuiZong_ProducesPiChaiDuanXingShiPurifiedUltimate()
    {
        var chaidao = BuildChaidaoCard();
        var wanjian = BuildWanJianGuiZong();

        var result = MartialFusionService.Fuse(chaidao, wanjian);
        var fused = result.FusedUltimate;

        Assert.Equal("sj_chaidao", result.SourceCommonerCardId);
        Assert.Equal("qc_wanjian", result.SourceEldritchUltimateId);
        Assert.Equal(7, result.StrippedCostEffectCount);

        Assert.Equal("fused_sj_chaidao_qc_wanjian", fused.Id);
        Assert.Equal("COMMONER", fused.Archetype);
        Assert.Equal("ULTIMATE", fused.Rarity);
        Assert.Equal("ATTACK", fused.CardType);
        Assert.True(fused.CanSlotAsUltimate);
        Assert.Equal("AWAKEN_PURIFY", fused.CorruptionBehavior);
        Assert.False(fused.IsPollution);
        Assert.False(fused.Unplayable);

        Assert.Equal("劈柴·断星式", fused.NormalState.Name);
        Assert.NotNull(fused.AltState);
        Assert.Equal("【去魅】劈柴·断星式", fused.AltState!.Name);
        Assert.Equal(3, fused.NormalState.Cost);
        Assert.Equal(3, fused.AltState.Cost);

        // Core ultimate mechanics are preserved: AoE damage and posture break.
        var normalDamage = Assert.Single(fused.NormalState.Effects, e => e.Op == "DEAL_DAMAGE");
        Assert.Equal("ALL_ENEMIES", normalDamage.Target);
        Assert.Equal(16, normalDamage.Base);
        Assert.Equal(22, normalDamage.Upgraded);
        Assert.False(normalDamage.IgnoreBoneArmor);
        var normalBreak = Assert.Single(fused.NormalState.Effects, e => e.Op == "BREAK_POSTURE");
        Assert.Equal("ALL_ENEMIES", normalBreak.Target);
        Assert.Equal(2, normalBreak.Base);

        var altDamage = Assert.Single(fused.AltState.Effects, e => e.Op == "DEAL_DAMAGE");
        Assert.Equal("ALL_ENEMIES", altDamage.Target);
        Assert.Equal(22, altDamage.Base);
        Assert.Equal(30, altDamage.Upgraded);
        Assert.True(altDamage.IgnoreBoneArmor);
        var altBreak = Assert.Single(fused.AltState.Effects, e => e.Op == "BREAK_POSTURE");
        Assert.Equal(3, altBreak.Base);

        // Non-positive insight effects are not a corruption cost and survive purification.
        var keptInsight = Assert.Single(fused.AltState.Effects, e => e.Op == "MODIFY_INSIGHT");
        Assert.Equal(-1, keptInsight.Base);
        Assert.Equal(-1, keptInsight.Upgraded);

        // Nested branches keep their benign effects and gain bone-armor piercing in alt state.
        var altConditional = Assert.Single(fused.AltState.Effects, e => e.Op == "CONDITIONAL");
        var nestedAltDamage = Assert.Single(altConditional.Then!);
        Assert.Equal("DEAL_DAMAGE", nestedAltDamage.Op);
        Assert.True(nestedAltDamage.IgnoreBoneArmor);

        // Zero corruption cost remains at any depth in either state.
        AssertNoBannedCostEffects(fused.NormalState.Effects);
        AssertNoBannedCostEffects(fused.AltState.Effects);
        AssertAllDamagePiercesBoneArmorInAlt(fused.AltState.Effects);

        // The fused ultimate can be slotted and is ready immediately.
        var slot = new UltimateSlotModule();
        slot.Equip(fused);
        Assert.True(slot.IsReady);
        var snapshot = slot.GetSnapshot();
        Assert.Equal("fused_sj_chaidao_qc_wanjian", snapshot.CardId);
        Assert.Equal("劈柴·断星式", snapshot.EffectiveName);
        Assert.Equal(3, snapshot.Cost);
        Assert.True(snapshot.IsReady);
    }

    [Fact]
    public void Fuse_CustomName_OverridesBothStateNames()
    {
        var result = MartialFusionService.Fuse(BuildChaidaoCard(), BuildWanJianGuiZong(), customName: "  断星斩  ");

        Assert.Equal("断星斩", result.FusedUltimate.NormalState.Name);
        Assert.Equal("【去魅】断星斩", result.FusedUltimate.AltState!.Name);
    }

    [Fact]
    public void Fuse_GenericPair_UsesCompositeFusionName()
    {
        var otherCommoner = Card(
            "sj_other",
            "COMMONER",
            "RARE",
            "AWAKEN_PURIFY",
            canSlotAsUltimate: false,
            normal: State("扁担横扫", 1, Effect("DEAL_DAMAGE", "ALL_ENEMIES", 6, 9)),
            alt: State("【去魅】扁担横扫", 1, Effect("DEAL_DAMAGE", "ALL_ENEMIES", 9, 12)));
        var otherUltimate = Card(
            "qc_qianmu",
            "QINGCHENG",
            "ULTIMATE",
            "CORRUPT",
            canSlotAsUltimate: true,
            normal: State("千目裂空", 3,
                Effect("DEAL_DAMAGE", "ALL_ENEMIES", 18, 24),
                Effect("INJECT_CARD", "SELF", cardId: "pol_egg", zone: "DRAW_PILE", count: 1)),
            alt: State("【异化】千目裂空", 3,
                Effect("DEAL_DAMAGE", "ALL_ENEMIES", 24, 32),
                Effect("LOSE_HP", "SELF", 3, 3)));

        var result = MartialFusionService.Fuse(otherCommoner, otherUltimate);

        Assert.Equal("fused_sj_other_qc_qianmu", result.FusedUltimate.Id);
        Assert.Equal("【融通】扁担横扫·千目裂空", result.FusedUltimate.NormalState.Name);
        Assert.Equal("【去魅】扁担横扫·千目裂空", result.FusedUltimate.AltState!.Name);
        Assert.Equal(2, result.StrippedCostEffectCount);
        AssertNoBannedCostEffects(result.FusedUltimate.NormalState.Effects);
        AssertNoBannedCostEffects(result.FusedUltimate.AltState.Effects);
        AssertAllDamagePiercesBoneArmorInAlt(result.FusedUltimate.AltState.Effects);
    }

    // ---- Fixtures ----

    private static CardDefinition BuildChaidaoCard()
    {
        // Mirrors the real 柴刀劈硬木 / 【去魅】顺纹解牛刀 data in godot/Data/cards_sprint2.json.
        return Card(
            "sj_chaidao",
            "COMMONER",
            "COMMON",
            "AWAKEN_PURIFY",
            canSlotAsUltimate: false,
            normal: State("柴刀劈硬木", 1,
                Effect("BRANCH_DAMAGE", "SINGLE_ENEMY", 0, 0,
                    condition: "TARGET_HAS_BLOCK_OR_DEFEND_INTENT",
                    ifTrue: new[]
                    {
                        Effect("DEAL_DAMAGE", "SINGLE_ENEMY", 11, 15),
                        Effect("BREAK_POSTURE", "SINGLE_ENEMY", 1, 1),
                    },
                    ifFalse: new[] { Effect("DEAL_DAMAGE", "SINGLE_ENEMY", 7, 10) })),
            alt: State("【去魅】顺纹解牛刀", 1,
                Effect("DEAL_DAMAGE", "SINGLE_ENEMY", 9, 13, ignoreBlock: true, ignoreBoneArmor: true),
                Effect("BREAK_POSTURE", "SINGLE_ENEMY", 2, 2),
                Effect("BURN_POLLUTION", "SELF", 0, 0, zone: "HAND", cardFilter: new[] { "pol_whisper" }, count: 1)),
            comboRole: "CHAINER");
    }

    private static CardDefinition BuildWanJianGuiZong()
    {
        var normal = State("万剑归宗", 3,
            Effect("DEAL_DAMAGE", "ALL_ENEMIES", 16, 22),
            Effect("BREAK_POSTURE", "ALL_ENEMIES", 2, 3),
            Effect("MODIFY_INSIGHT", "SELF", 2, 3),
            Effect("INJECT_CARD", "SELF", cardId: "pol_whisper", zone: "DISCARD_PILE", count: 1),
            Effect("LOSE_HP", "SELF", 4, 4),
            Effect("CONDITIONAL", "SELF", 0, 0,
                condition: "IS_FIRST_CARD_OF_TURN",
                then: new[]
                {
                    Effect("INJECT_CARD", "SELF", cardId: "pol_egg", zone: "DRAW_PILE", count: 1),
                }));
        var alt = State("【异化】万剑归宗", 3,
            Effect("DEAL_DAMAGE", "ALL_ENEMIES", 22, 30),
            Effect("BREAK_POSTURE", "ALL_ENEMIES", 3, 4),
            Effect("MODIFY_INSIGHT", "SELF", 3, 4),
            Effect("MODIFY_INSIGHT", "SELF", -1, -1),
            Effect("LOSE_HP", "SELF", 3, 3),
            Effect("CONDITIONAL", "SELF", 0, 0,
                condition: "TARGET_HAS_BLOCK_OR_DEFEND_INTENT",
                then: new[]
                {
                    Effect("LOSE_HP", "SELF", 2, 2),
                    Effect("DEAL_DAMAGE", "ALL_ENEMIES", 5, 8),
                }));
        return Card("qc_wanjian", "QINGCHENG", "ULTIMATE", "CORRUPT", true, normal, alt);
    }

    private static CardDefinition BuildSingleTargetUltimate()
    {
        return Card(
            "qc_dianxing",
            "QINGCHENG",
            "ULTIMATE",
            "CORRUPT",
            canSlotAsUltimate: true,
            normal: State("点星剑", 2, Effect("DEAL_DAMAGE", "SINGLE_ENEMY", 14, 19)),
            alt: State("【异化】点星剑", 2, Effect("DEAL_DAMAGE", "SINGLE_ENEMY", 19, 26)));
    }

    private static CardDefinition BuildAllEnemiesUltimate()
    {
        return Card(
            "qc_wanjian",
            "QINGCHENG",
            "ULTIMATE",
            "CORRUPT",
            canSlotAsUltimate: true,
            normal: State("万剑归宗", 3, Effect("DEAL_DAMAGE", "ALL_ENEMIES", 16, 22)),
            alt: State("【异化】万剑归宗", 3, Effect("DEAL_DAMAGE", "ALL_ENEMIES", 22, 30)));
    }

    private static CardDefinition Card(
        string id,
        string archetype,
        string rarity,
        string corruptionBehavior,
        bool canSlotAsUltimate,
        CardStateDefinition normal,
        CardStateDefinition? alt = null,
        string cardType = "ATTACK",
        string comboRole = "NONE",
        string parryStyle = "NONE")
        => new(
            id,
            archetype,
            rarity,
            cardType,
            comboRole,
            parryStyle,
            canSlotAsUltimate,
            corruptionBehavior,
            normal,
            alt);

    private static CardStateDefinition State(string name, int cost, params CardEffectDefinition[] effects)
        => new(name, $"{name} flavor", $"art_{name}", cost, effects);

    private static CardEffectDefinition Effect(
        string op,
        string target,
        int @base = 0,
        int upgraded = 0,
        bool ignoreBlock = false,
        bool ignoreBoneArmor = false,
        string? condition = null,
        IReadOnlyList<CardEffectDefinition>? then = null,
        IReadOnlyList<CardEffectDefinition>? ifTrue = null,
        IReadOnlyList<CardEffectDefinition>? ifFalse = null,
        string? cardId = null,
        string? zone = null,
        int count = 0,
        IReadOnlyList<string>? cardFilter = null)
        => new(
            op,
            target,
            @base,
            upgraded,
            ignoreBlock: ignoreBlock,
            ignoreBoneArmor: ignoreBoneArmor,
            condition: condition,
            then: then,
            ifTrue: ifTrue,
            ifFalse: ifFalse,
            cardId: cardId,
            zone: zone,
            count: count,
            cardFilter: cardFilter);

    private static void AssertNoBannedCostEffects(IReadOnlyList<CardEffectDefinition> effects)
    {
        foreach (var effect in effects)
        {
            Assert.NotEqual("INJECT_CARD", effect.Op);
            Assert.NotEqual("LOSE_HP", effect.Op);
            if (effect.Op == "MODIFY_INSIGHT")
            {
                Assert.False(effect.Base > 0 || effect.Upgraded > 0, "Positive MODIFY_INSIGHT must be stripped.");
            }

            if (effect.Then is not null)
            {
                AssertNoBannedCostEffects(effect.Then);
            }

            if (effect.IfTrue is not null)
            {
                AssertNoBannedCostEffects(effect.IfTrue);
            }

            if (effect.IfFalse is not null)
            {
                AssertNoBannedCostEffects(effect.IfFalse);
            }

            if (effect.ParryCounterEffects is not null)
            {
                AssertNoBannedCostEffects(effect.ParryCounterEffects);
            }
        }
    }

    private static void AssertAllDamagePiercesBoneArmorInAlt(IReadOnlyList<CardEffectDefinition> effects)
    {
        foreach (var effect in effects)
        {
            if (effect.Op == "DEAL_DAMAGE")
            {
                Assert.True(effect.IgnoreBoneArmor, "Alt-state DEAL_DAMAGE must inherit 去魅破骨甲 (IgnoreBoneArmor).");
            }

            if (effect.Then is not null)
            {
                AssertAllDamagePiercesBoneArmorInAlt(effect.Then);
            }

            if (effect.IfTrue is not null)
            {
                AssertAllDamagePiercesBoneArmorInAlt(effect.IfTrue);
            }

            if (effect.IfFalse is not null)
            {
                AssertAllDamagePiercesBoneArmorInAlt(effect.IfFalse);
            }

            if (effect.ParryCounterEffects is not null)
            {
                AssertAllDamagePiercesBoneArmorInAlt(effect.ParryCounterEffects);
            }
        }
    }
}
