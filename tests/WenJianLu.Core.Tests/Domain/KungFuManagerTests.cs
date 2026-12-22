using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Domain;

public sealed class KungFuManagerTests
{
    // ---- Fixtures ----

    private static KungFuCatalog LoadCatalog()
    {
        var repositoryRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        return KungFuDataLoader.LoadFromFile(Path.Combine(repositoryRoot, "godot", "Data", "kungfu.json"));
    }

    private static KungFuManager ManagerWithMain(KungFuCatalog catalog, string mainId, int level = 1, int progress = 0)
    {
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById[mainId], level, progress);
        return manager;
    }

    private static ComboStateChangedEvent ComboFinished(long seq, int turn, int chainCount = 3)
        => new(seq, turn, ComboStage.Chained, ComboStage.Finished, chainCount, ComboRole.Finisher);

    private static ComboStateChangedEvent ComboOpened(long seq, int turn)
        => new(seq, turn, ComboStage.Idle, ComboStage.Opened, 1, ComboRole.Opener);

    private static ParryTriggeredEvent Parry(long seq, int turn = 1)
        => new(seq, turn, ParryStyle.Soft, "enemy_0", 2, 0);

    private static DebtAccruedEvent Debt(long seq, int delta, int turn = 1)
        => new(seq, turn, "enemy_0", delta, Math.Max(0, delta), "TEST");

    private static PollutionBurnedEvent Burned(long seq, int turn = 1)
        => new(seq, turn, (int)seq, "pol_whisper", "TEST");

    // ---- 装备与槽位 ----

    [Fact]
    public void EquipMain_SetsDefaults_AndInitialValues()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();

        Assert.Null(manager.MainSlot);
        Assert.Null(manager.SubSlot);
        Assert.Empty(manager.PermanentTraits);
        Assert.Empty(manager.PermanentTraitIds);

        var zixia = catalog.KungfusById["kf_zixia"];
        manager.EquipMain(zixia);

        Assert.NotNull(manager.MainSlot);
        var slot = manager.MainSlot!;
        Assert.Same(zixia, slot.Definition);
        Assert.Equal(1, slot.Level);
        Assert.Equal(0, slot.BreakthroughProgress);
        Assert.False(slot.IsSubSlot);
        Assert.Null(manager.SubSlot);

        manager.EquipMain(zixia, initialLevel: 1, initialProgress: 12);
        Assert.Equal(12, manager.MainSlot!.BreakthroughProgress);

        manager.EquipMain(catalog.KungfusById["kf_suanpan"], initialLevel: 2, initialProgress: 30);
        Assert.Equal(2, manager.MainSlot!.Level);
        Assert.Equal(30, manager.MainSlot.BreakthroughProgress);
    }

    [Fact]
    public void Equip_RejectsNull_AndConflictingDuplicateIds()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();

        Assert.Throws<ArgumentNullException>(() => manager.EquipMain(null!));
        Assert.Throws<ArgumentNullException>(() => manager.EquipSub(null!));

        var zixia = catalog.KungfusById["kf_zixia"];
        manager.EquipMain(zixia);

        var ex = Assert.Throws<ArgumentException>(() => manager.EquipSub(zixia));
        Assert.Contains("kf_zixia", ex.Message, StringComparison.Ordinal);
        Assert.Null(manager.SubSlot);

        // Reverse order: sub equipped first, then main with the same id is also rejected.
        var other = new KungFuManager();
        other.EquipSub(catalog.KungfusById["kf_jiaofu"]);
        Assert.Throws<ArgumentException>(() => other.EquipMain(catalog.KungfusById["kf_jiaofu"]));
        Assert.Null(other.MainSlot);
    }

    [Fact]
    public void EquipSub_SetsIsSubSlot_AndAcceptsDistinctKungFu()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"]);
        manager.EquipSub(catalog.KungfusById["kf_jiaofu"], initialLevel: 1, initialProgress: 4);

        Assert.NotNull(manager.SubSlot);
        Assert.True(manager.SubSlot!.IsSubSlot);
        Assert.Equal("kf_jiaofu", manager.SubSlot.Definition.Id);
        Assert.Equal(4, manager.SubSlot.BreakthroughProgress);
        Assert.Equal("kf_zixia", manager.MainSlot!.Definition.Id);
    }

    // ---- 突破元数据 ----

    [Theory]
    [InlineData("kf_tuna", "ON_WIN_WITHOUT_ULTIMATE", 3)]
    [InlineData("kf_songtao", "ON_FINISHER_KILL", 6)]
    [InlineData("kf_zixia", "ON_THREE_STAGE_COMBO", 15)]
    [InlineData("kf_wangqing", "ON_FINISHER_PLAYED_SAME_TURN", 2)]
    [InlineData("kf_jiaofu", "ON_PARRY_TRIGGERED", 6)]
    [InlineData("kf_suanpan", "ON_DEBT_APPLIED_TOTAL", 30)]
    [InlineData("kf_yanhuo", "ON_ELITE_OR_BOSS_POLLUTION_BURNED", 10)]
    public void RuntimeState_ReadsTier2BreakthroughMetadata_FromRealCatalog(string id, string expectedEvent, int expectedTarget)
    {
        var catalog = LoadCatalog();
        var slot = new KungFuRuntimeState(catalog.KungfusById[id]);

        Assert.Equal(expectedEvent, slot.BreakthroughEventName);
        Assert.Equal(expectedTarget, slot.BreakthroughTarget);
        Assert.True(slot.CanBreakthrough);
        Assert.Equal(1, slot.Level);
        Assert.Equal(0, slot.BreakthroughProgress);
        Assert.False(slot.IsSubSlot);
    }

    [Fact]
    public void RuntimeState_AtLevel2_CannotBreakthrough()
    {
        var catalog = LoadCatalog();
        var slot = new KungFuRuntimeState(catalog.KungfusById["kf_zixia"], level: 2);

        Assert.Equal(15, slot.BreakthroughTarget);
        Assert.False(slot.CanBreakthrough);
    }

    [Fact]
    public void RuntimeState_WithoutTier2Breakthrough_HasZeroTarget_AndCannotBreakthrough()
    {
        var catalog = LoadCatalog();
        var zixia = catalog.KungfusById["kf_zixia"];
        // Custom definition whose normal state has only a single trigger-less-condition tier.
        var tier1 = new KungFuTierDefinition(1, "only tier", null, Array.Empty<KungFuTriggerDefinition>());
        var custom = new KungFuDefinition(
            "kf_custom",
            "NONE",
            "BASIC",
            "NONE",
            "CORRUPT",
            new KungFuStateDefinition("自定义", "desc", new[] { tier1 }, null),
            null,
            null,
            zixia.RespecInheritance);
        var slot = new KungFuRuntimeState(custom);

        Assert.Equal(0, slot.BreakthroughTarget);
        Assert.Null(slot.BreakthroughEventName);
        Assert.False(slot.CanBreakthrough);
    }

    // ---- 主副修衰减 ----

    [Fact]
    public void GetScalePercent_MainIs100_SubUsesModifierOrFallsBackTo50()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"]);
        manager.EquipSub(catalog.KungfusById["kf_jiaofu"]);

        Assert.Equal(100, manager.GetScalePercent(manager.MainSlot!));
        Assert.Equal(50, manager.GetScalePercent(manager.SubSlot!));

        var zixia = catalog.KungfusById["kf_zixia"];
        var noModifier = new KungFuDefinition(
            "kf_no_modifier", "NONE", "BASIC", "NONE", "CORRUPT", zixia.Normal, zixia.AltState, null, zixia.RespecInheritance);
        var subState = new KungFuRuntimeState(noModifier, isSubSlot: true);
        Assert.Equal(50, manager.GetScalePercent(subState));
    }

    [Fact]
    public void GetScalePercent_SubWithCustomModifier_UsesDeclaredPercent()
    {
        var catalog = LoadCatalog();
        var zixia = catalog.KungfusById["kf_zixia"];
        var custom = new KungFuDefinition(
            "kf_custom_mod", "NONE", "BASIC", "NONE", "CORRUPT", zixia.Normal, zixia.AltState,
            new KungFuSubSlotModifier(30, "custom"), zixia.RespecInheritance);
        var manager = new KungFuManager();
        manager.EquipSub(custom);

        Assert.Equal(30, manager.GetScalePercent(manager.SubSlot!));
    }

    [Theory]
    [InlineData(10, 50, 5)]
    [InlineData(3, 50, 1)]
    [InlineData(1, 50, 1)]     // floor of 1 for positive raw values
    [InlineData(1, 1, 1)]      // 0 scaled -> clamped to 1
    [InlineData(10, 100, 10)]  // 100% returns raw
    [InlineData(10, 120, 10)]  // >=100 returns raw
    [InlineData(0, 50, 0)]     // zero stays zero
    [InlineData(-5, 50, -5)]   // negative values are not scaled
    public void ScaleValue_AppliesSubSlotAttenuationWithFloorOne(int raw, int scalePercent, int expected)
    {
        var manager = new KungFuManager();

        Assert.Equal(expected, manager.ScaleValue(raw, scalePercent));
    }

    // ---- 双态解析 ----

    [Fact]
    public void IsAltStateActive_CorruptKungFu_SwitchesOnlyAtInsightThreshold()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"]);
        var slot = manager.MainSlot!;
        var insight = new InsightService(initialInsight: 59);

        Assert.False(manager.IsAltStateActive(slot, insight));
        Assert.Equal("青城紫霞功", manager.GetEffectiveName(slot, insight));

        insight.ModifyInsight(1);
        Assert.True(manager.IsAltStateActive(slot, insight));
        Assert.Equal("星彩食髓法", manager.GetEffectiveName(slot, insight));

        // CORRUPT kungfus ignore the permanent purify lock while below the threshold.
        var lowInsight = new InsightService(initialInsight: 0) { PermanentPurifyAwakened = true };
        Assert.False(manager.IsAltStateActive(slot, lowInsight));
        Assert.Equal("青城紫霞功", manager.GetEffectiveName(slot, lowInsight));
    }

    [Fact]
    public void IsAltStateActive_AwakenPurifyKungFu_SwitchesAtThresholdOrWhenPermanentlyAnchored()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_jiaofu"]);
        var slot = manager.MainSlot!;
        var insight = new InsightService(initialInsight: 0);

        Assert.False(manager.IsAltStateActive(slot, insight));
        Assert.Equal("脚夫行气诀", manager.GetEffectiveName(slot, insight));

        insight.PermanentPurifyAwakened = true;
        Assert.True(manager.IsAltStateActive(slot, insight));
        Assert.Equal("【凡心定锚】铁肩担道", manager.GetEffectiveName(slot, insight));

        insight.PermanentPurifyAwakened = false;
        insight.ModifyInsight(60);
        Assert.True(manager.IsAltStateActive(slot, insight));
        Assert.Contains("凡心定锚", manager.GetEffectiveName(slot, insight), StringComparison.Ordinal);
    }

    [Fact]
    public void IsAltStateActive_DefinitionWithoutAltState_IsAlwaysFalse()
    {
        var catalog = LoadCatalog();
        var zixia = catalog.KungfusById["kf_zixia"];
        var noAlt = new KungFuDefinition(
            "kf_no_alt", "NONE", "BASIC", "NONE", "CORRUPT", zixia.Normal, null, null, zixia.RespecInheritance);
        var slot = new KungFuRuntimeState(noAlt);
        var manager = new KungFuManager();
        var insight = new InsightService(initialInsight: 80) { PermanentPurifyAwakened = true };

        Assert.False(manager.IsAltStateActive(slot, insight));
        Assert.Equal("青城紫霞功", manager.GetEffectiveName(slot, insight));
    }

    // ---- 《人间烟火经》凡心永久定锚 ----

    [Fact]
    public void CheckAndApplyYanhuoPermanentPurify_MainSlotAtThreshold_LocksPermanentPurify()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_yanhuo");
        var insight = new InsightService(initialInsight: 59);

        Assert.False(manager.CheckAndApplyYanhuoPermanentPurify(insight));
        Assert.False(insight.PermanentPurifyAwakened);

        insight.ModifyInsight(1);
        Assert.True(manager.CheckAndApplyYanhuoPermanentPurify(insight));
        Assert.True(insight.PermanentPurifyAwakened);

        // Once anchored, dropping below the threshold keeps the alt state active.
        insight.ModifyInsight(-40);
        Assert.False(insight.IsCorruptedTier);
        Assert.True(manager.IsAltStateActive(manager.MainSlot!, insight));
        Assert.Equal("【凡心定锚】万法归凡·烟火真身", manager.GetEffectiveName(manager.MainSlot!, insight));
    }

    [Fact]
    public void CheckAndApplyYanhuoPermanentPurify_SubSlotAlsoTriggers_OtherKungFuDoesNot()
    {
        var catalog = LoadCatalog();
        var subManager = new KungFuManager();
        subManager.EquipMain(catalog.KungfusById["kf_zixia"]);
        subManager.EquipSub(catalog.KungfusById["kf_yanhuo"]);
        var insight = new InsightService(initialInsight: 60);

        Assert.True(subManager.CheckAndApplyYanhuoPermanentPurify(insight));
        Assert.True(insight.PermanentPurifyAwakened);

        var otherManager = ManagerWithMain(catalog, "kf_zixia");
        var otherInsight = new InsightService(initialInsight: 80);
        Assert.False(otherManager.CheckAndApplyYanhuoPermanentPurify(otherInsight));
        Assert.False(otherInsight.PermanentPurifyAwakened);

        var emptyManager = new KungFuManager();
        Assert.False(emptyManager.CheckAndApplyYanhuoPermanentPurify(new InsightService(initialInsight: 80)));
    }

    // ---- 双态触发器查询 ----

    [Fact]
    public void GetActiveTriggers_NormalState_UsesCurrentLevelTierTriggers_CaseInsensitive()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"], initialLevel: 1);
        var slot = manager.MainSlot!;
        var insight = new InsightService(initialInsight: 0);

        var triggers = manager.GetActiveTriggers(slot, insight, "on_opener_played_first");
        var trigger = Assert.Single(triggers);
        Assert.Equal("ON_OPENER_PLAYED_FIRST", trigger.Event);
        var effect = Assert.Single(trigger.Effects);
        Assert.Equal("DRAW_CARDS", effect.Op);
        Assert.Equal(1, effect.Base);

        Assert.Empty(manager.GetActiveTriggers(slot, insight, "ON_TURN_START"));
        Assert.Empty(manager.GetActiveTriggers(slot, insight, ""));
    }

    [Fact]
    public void GetActiveTriggers_Level2_ActivatesTier2Triggers()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"], initialLevel: 2);
        var slot = manager.MainSlot!;
        manager.CommitBreakthrough(slot); // idempotent at level 2
        var insight = new InsightService(initialInsight: 0);

        Assert.Equal(2, slot.Level);
        var turnStart = Assert.Single(manager.GetActiveTriggers(slot, insight, "ON_TURN_START"));
        Assert.Equal("MODIFY_NEXT_CARD_COST", Assert.Single(turnStart.Effects).Op);

        var opener = Assert.Single(manager.GetActiveTriggers(slot, insight, "ON_OPENER_PLAYED_FIRST"));
        Assert.Equal("DRAW_CARDS", Assert.Single(opener.Effects).Op);
    }

    [Fact]
    public void GetActiveTriggers_AltState_ReplacesNormalTriggers()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"]);
        var slot = manager.MainSlot!;
        var insight = new InsightService(initialInsight: 60);

        // Alt state 星彩食髓法 has two ON_TURN_START triggers (GAIN_QI and INJECT_CARD).
        var turnStart = manager.GetActiveTriggers(slot, insight, "on_turn_start");
        Assert.Equal(2, turnStart.Count);
        Assert.Contains(turnStart, t => Assert.Single(t.Effects).Op == "GAIN_QI");
        Assert.Contains(turnStart, t => Assert.Single(t.Effects).Op == "INJECT_CARD");

        var openerPlayed = Assert.Single(manager.GetActiveTriggers(slot, insight, "ON_OPENER_PLAYED"));
        Assert.Equal("GAIN_RESOURCE", Assert.Single(openerPlayed.Effects).Op);

        // Normal-tier triggers are inactive while in alt state.
        Assert.Empty(manager.GetActiveTriggers(slot, insight, "ON_OPENER_PLAYED_FIRST"));
    }

    [Fact]
    public void GetActiveTriggers_UnknownTierLevel_ReturnsEmpty()
    {
        var catalog = LoadCatalog();
        var slot = new KungFuRuntimeState(catalog.KungfusById["kf_zixia"], level: 5);
        var manager = new KungFuManager();
        var insight = new InsightService(initialInsight: 0);

        Assert.Empty(manager.GetActiveTriggers(slot, insight, "ON_OPENER_PLAYED_FIRST"));
    }

    [Fact]
    public void GetActiveRespecTraitEffects_MatchesPermanentTraitsByEvent_CaseInsensitive()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();

        Assert.Empty(manager.GetActiveRespecTraitEffects("ON_FIRST_ATTACK_EACH_TURN"));

        var starArm = catalog.KungfusById["kf_zixia"].RespecInheritance;
        manager.AddPermanentTrait(starArm);

        var attackEffects = manager.GetActiveRespecTraitEffects("on_first_attack_each_turn");
        var addDamage = Assert.Single(attackEffects);
        Assert.Equal("ADD_DAMAGE", addDamage.Op);
        Assert.Equal(3, addDamage.Base);

        var maxHp = Assert.Single(manager.GetActiveRespecTraitEffects("ON_ACQUIRE_PERMANENT"));
        Assert.Equal("MODIFY_MAX_HP", maxHp.Op);
        Assert.Equal(-6, maxHp.Base);

        // Second trait sharing the same event adds its own effects.
        manager.AddPermanentTrait(catalog.KungfusById["kf_songtao"].RespecInheritance);
        Assert.Equal(2, manager.GetActiveRespecTraitEffects("ON_ACQUIRE_PERMANENT").Count);

        // Multiple effects inside one trait with the same event are all returned.
        manager.AddPermanentTrait(catalog.KungfusById["kf_wangqing"].RespecInheritance);
        var combatStart = manager.GetActiveRespecTraitEffects("ON_COMBAT_START");
        Assert.Equal(2, combatStart.Count);
        Assert.Contains(combatStart, e => e.Op == "ADD_DAMAGE" && e.Base == 6);
        Assert.Contains(combatStart, e => e.Op == "INJECT_CARD");

        Assert.Empty(manager.GetActiveRespecTraitEffects("ON_NOT_A_REAL_EVENT"));
        Assert.Empty(manager.GetActiveRespecTraitEffects(""));
    }

    // ---- 临阵突破两阶段协议 ----

    [Fact]
    public void RecordAndDetect_BelowTargetAccumulates_AtTargetReportsWithoutChangingLevel_CommitUpgrades()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_zixia", level: 1, progress: 13);
        var slot = manager.MainSlot!;

        Assert.Empty(manager.RecordAndDetectReadyBreakthroughs("ON_THREE_STAGE_COMBO"));
        Assert.Equal(14, slot.BreakthroughProgress);
        Assert.Equal(1, slot.Level);

        var atTarget = manager.RecordAndDetectReadyBreakthroughs("ON_THREE_STAGE_COMBO");
        Assert.Same(slot, Assert.Single(atTarget));
        Assert.Equal(15, slot.BreakthroughProgress);
        Assert.Equal(1, slot.Level);

        // Commit at exactly the target.
        Assert.True(manager.CommitBreakthrough(slot));
        Assert.Equal(2, slot.Level);
        Assert.False(manager.CommitBreakthrough(slot));

        // Another cycle: overshoot by a larger increment.
        manager.EquipMain(catalog.KungfusById["kf_zixia"], 1, 0);
        var second = manager.MainSlot!;
        Assert.Empty(manager.RecordAndDetectReadyBreakthroughs("ON_THREE_STAGE_COMBO", 10));
        Assert.Equal(10, second.BreakthroughProgress);

        var ready = manager.RecordAndDetectReadyBreakthroughs("on_three_stage_combo", 7); // case-insensitive
        Assert.Same(second, Assert.Single(ready));
        Assert.Equal(17, second.BreakthroughProgress);
        Assert.Equal(1, second.Level); // detection never mutates Level

        Assert.True(manager.CommitBreakthrough(second));
        Assert.Equal(2, second.Level);

        // Once at 2 重, further events no longer accumulate or report.
        Assert.Empty(manager.RecordAndDetectReadyBreakthroughs("ON_THREE_STAGE_COMBO", 5));
        Assert.Equal(17, second.BreakthroughProgress);
    }

    [Fact]
    public void RecordAndDetect_IgnoresNonMatchingEvents_AndNegativeIncrementThrows()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_zixia", 1, 0);

        Assert.Empty(manager.RecordAndDetectReadyBreakthroughs("ON_PARRY_TRIGGERED", 50));
        Assert.Equal(0, manager.MainSlot!.BreakthroughProgress);

        Assert.Throws<ArgumentOutOfRangeException>(() => manager.RecordAndDetectReadyBreakthroughs("ON_THREE_STAGE_COMBO", -1));
    }

    [Fact]
    public void RecordAndDetect_ChecksBothMainAndSubSlots()
    {
        var catalog = LoadCatalog();
        var zixia = catalog.KungfusById["kf_zixia"];
        // EquipSub rejects a duplicate ID, so the sub slot reuses the real zixia definition under another ID.
        var zixiaSubVariant = new KungFuDefinition(
            "kf_zixia_sub_variant", zixia.Archetype, zixia.Rarity, zixia.Element, zixia.CorruptionBehavior,
            zixia.Normal, zixia.AltState, zixia.SubSlotModifier, zixia.RespecInheritance);
        var manager = new KungFuManager();
        manager.EquipMain(zixia, 1, 14);                 // ON_THREE_STAGE_COMBO 15
        manager.EquipSub(zixiaSubVariant, 1, 14);        // same event on sub slot

        var ready = manager.RecordAndDetectReadyBreakthroughs("ON_THREE_STAGE_COMBO");
        Assert.Equal(2, ready.Count);
        Assert.Same(manager.MainSlot, ready[0]);
        Assert.Same(manager.SubSlot, ready[1]);
        Assert.False(ready[0].IsSubSlot);
        Assert.True(ready[1].IsSubSlot);
        Assert.Equal(1, manager.MainSlot!.Level);
        Assert.Equal(1, manager.SubSlot!.Level);

        // Only the sub slot matches a different event.
        var otherManager = new KungFuManager();
        otherManager.EquipMain(catalog.KungfusById["kf_zixia"], 1, 0);
        otherManager.EquipSub(catalog.KungfusById["kf_jiaofu"], 1, 5);
        var subReady = otherManager.RecordAndDetectReadyBreakthroughs("ON_PARRY_TRIGGERED");
        Assert.Same(otherManager.SubSlot, Assert.Single(subReady));
        Assert.Equal(0, otherManager.MainSlot!.BreakthroughProgress);
    }

    // ---- EventBus 自动计数绑定 ----

    [Fact]
    public void BindToEventBus_ComboFinished_CountsZixiaTo15AndCommitsViaCallback()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_zixia", 1, 0);
        var bus = new CombatEventBus();
        var readySlots = new List<KungFuRuntimeState>();

        using var binding = manager.BindToEventBus(bus, slot =>
        {
            readySlots.Add(slot);
            Assert.True(manager.CommitBreakthrough(slot));
        });

        // Opened events never count toward ON_THREE_STAGE_COMBO.
        for (int i = 0; i < 5; i++)
        {
            bus.Publish(ComboOpened(i + 1, 1));
        }

        Assert.Equal(0, manager.MainSlot!.BreakthroughProgress);
        Assert.Empty(readySlots);

        for (int i = 0; i < 14; i++)
        {
            bus.Publish(ComboFinished(100 + i, 1 + i));
        }

        Assert.Equal(14, manager.MainSlot!.BreakthroughProgress);
        Assert.Equal(1, manager.MainSlot!.Level);
        Assert.Empty(readySlots);

        bus.Publish(ComboFinished(200, 20));

        Assert.Equal(15, manager.MainSlot!.BreakthroughProgress);
        Assert.Same(manager.MainSlot, Assert.Single(readySlots));
        Assert.Equal(2, manager.MainSlot!.Level);
    }

    [Fact]
    public void BindToEventBus_TwoFinishersInSameTurn_TriggersWangqingBreakthrough()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_wangqing", 1, 0);
        var bus = new CombatEventBus();
        var ready = new List<KungFuRuntimeState>();

        using var binding = manager.BindToEventBus(bus, slot =>
        {
            ready.Add(slot);
            manager.CommitBreakthrough(slot);
        });

        // One finisher in turn 1 and one in turn 2: same-turn condition not met.
        bus.Publish(ComboFinished(1, 1));
        bus.Publish(ComboFinished(2, 2));
        Assert.Equal(0, manager.MainSlot!.BreakthroughProgress);
        Assert.Empty(ready);

        // First finisher in turn 3 alone still does not satisfy "同回合 2 次收势".
        bus.Publish(ComboFinished(3, 3));
        Assert.Equal(0, manager.MainSlot!.BreakthroughProgress);

        // Second finisher in the same turn (turn 3) reaches ON_FINISHER_PLAYED_SAME_TURN target 2.
        bus.Publish(ComboFinished(4, 3));
        Assert.Equal(2, manager.MainSlot!.BreakthroughProgress);
        Assert.Same(manager.MainSlot, Assert.Single(ready));
        Assert.Equal(2, manager.MainSlot!.Level);
    }

    [Fact]
    public void BindToEventBus_ParryTriggered_CountsJiaofuTo6()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_jiaofu", 1, 0);
        var bus = new CombatEventBus();
        var ready = new List<KungFuRuntimeState>();

        using var binding = manager.BindToEventBus(bus, slot =>
        {
            ready.Add(slot);
            manager.CommitBreakthrough(slot);
        });

        for (int i = 0; i < 5; i++)
        {
            bus.Publish(Parry(i + 1));
        }

        Assert.Equal(5, manager.MainSlot!.BreakthroughProgress);
        Assert.Empty(ready);

        bus.Publish(Parry(6));
        Assert.Equal(6, manager.MainSlot!.BreakthroughProgress);
        Assert.Same(manager.MainSlot, Assert.Single(ready));
        Assert.Equal(2, manager.MainSlot!.Level);
    }

    [Fact]
    public void BindToEventBus_DebtAccrued_AccumulatesPositiveDeltaOnly()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_suanpan", 1, 0);
        var bus = new CombatEventBus();
        var ready = new List<KungFuRuntimeState>();

        using var binding = manager.BindToEventBus(bus, slot =>
        {
            ready.Add(slot);
            manager.CommitBreakthrough(slot);
        });

        bus.Publish(Debt(1, 10));
        bus.Publish(Debt(2, 0));
        bus.Publish(Debt(3, -4));
        Assert.Equal(10, manager.MainSlot!.BreakthroughProgress);

        bus.Publish(Debt(4, 5));
        Assert.Equal(15, manager.MainSlot!.BreakthroughProgress);
        Assert.Empty(ready);

        bus.Publish(Debt(5, 20)); // overshoot: 15 + 20 = 35 >= 30
        Assert.Equal(35, manager.MainSlot!.BreakthroughProgress);
        Assert.Same(manager.MainSlot, Assert.Single(ready));
        Assert.Equal(2, manager.MainSlot!.Level);
    }

    [Fact]
    public void BindToEventBus_PollutionBurned_YanhuoRequiresEliteOrBossEncounter()
    {
        var catalog = LoadCatalog();

        var eliteManager = ManagerWithMain(catalog, "kf_yanhuo", 1, 0);
        var eliteBus = new CombatEventBus();
        var eliteReady = new List<KungFuRuntimeState>();
        using (eliteManager.BindToEventBus(eliteBus, slot =>
        {
            eliteReady.Add(slot);
            eliteManager.CommitBreakthrough(slot);
        }, isEliteOrBossEncounter: true))
        {
            for (int i = 0; i < 9; i++)
            {
                eliteBus.Publish(Burned(i + 1));
            }

            Assert.Equal(9, eliteManager.MainSlot!.BreakthroughProgress);
            Assert.Empty(eliteReady);

            eliteBus.Publish(Burned(10));
            Assert.Equal(10, eliteManager.MainSlot!.BreakthroughProgress);
            Assert.Same(eliteManager.MainSlot, Assert.Single(eliteReady));
            Assert.Equal(2, eliteManager.MainSlot!.Level);
        }

        var normalManager = ManagerWithMain(catalog, "kf_yanhuo", 1, 0);
        var normalBus = new CombatEventBus();
        var normalReady = new List<KungFuRuntimeState>();
        using (normalManager.BindToEventBus(normalBus, slot =>
        {
            normalReady.Add(slot);
            normalManager.CommitBreakthrough(slot);
        }, isEliteOrBossEncounter: false))
        {
            for (int i = 0; i < 12; i++)
            {
                normalBus.Publish(Burned(i + 1));
            }

            Assert.Equal(0, normalManager.MainSlot!.BreakthroughProgress);
            Assert.Empty(normalReady);
            Assert.Equal(1, normalManager.MainSlot!.Level);
        }
    }

    [Fact]
    public void BindToEventBus_BothSlotsTrackIndependently()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"], 1, 14);  // combo 15
        manager.EquipSub(catalog.KungfusById["kf_jiaofu"], 1, 5);   // parry 6
        var bus = new CombatEventBus();
        var ready = new List<KungFuRuntimeState>();

        using var binding = manager.BindToEventBus(bus, slot =>
        {
            ready.Add(slot);
            manager.CommitBreakthrough(slot);
        });

        bus.Publish(Parry(1));
        Assert.Same(manager.SubSlot, Assert.Single(ready));
        Assert.Equal(2, manager.SubSlot!.Level);
        Assert.Equal(1, manager.MainSlot!.Level);

        bus.Publish(ComboFinished(2, 1));
        Assert.Equal(2, ready.Count);
        Assert.Same(manager.MainSlot, ready[1]);
        Assert.Equal(2, manager.MainSlot!.Level);
        Assert.Equal(15, manager.MainSlot!.BreakthroughProgress);
    }

    [Fact]
    public void BindToEventBus_Dispose_RemovesAllSubscriptions()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_zixia", 1, 0);
        var bus = new CombatEventBus();
        int callbackCount = 0;

        var binding = manager.BindToEventBus(bus, _ => callbackCount++);
        binding.Dispose();
        binding.Dispose(); // idempotent

        for (int i = 0; i < 20; i++)
        {
            bus.Publish(ComboFinished(i + 1, i + 1));
        }

        Assert.Equal(0, manager.MainSlot!.BreakthroughProgress);
        Assert.Equal(0, callbackCount);
        Assert.Equal(1, manager.MainSlot!.Level);
    }

    // ---- 永久底蕴去重 ----

    [Fact]
    public void AddPermanentTrait_DeduplicatesByTraitId_AndHasTraitReportsMembership()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        var starArm = catalog.KungfusById["kf_zixia"].RespecInheritance;

        Assert.False(manager.HasTrait("trait_star_arm"));
        Assert.False(manager.HasTrait(""));
        Assert.Throws<ArgumentNullException>(() => manager.AddPermanentTrait(null!));

        manager.AddPermanentTrait(starArm);
        manager.AddPermanentTrait(starArm);
        // A structurally distinct instance with the same TraitId is still a duplicate.
        var duplicate = new RespecTraitDefinition(2, "trait_star_arm", "副本", "副本", starArm.Effects);
        manager.AddPermanentTrait(duplicate);

        var only = Assert.Single(manager.PermanentTraits);
        Assert.Same(starArm, only);
        Assert.Equal(new[] { "trait_star_arm" }, manager.PermanentTraitIds);
        Assert.True(manager.HasTrait("trait_star_arm"));
        Assert.False(manager.HasTrait("TRAIT_STAR_ARM"));

        manager.AddPermanentTrait(catalog.KungfusById["kf_jiaofu"].RespecInheritance);
        Assert.Equal(2, manager.PermanentTraits.Count);
        Assert.Equal(new[] { "trait_star_arm", "trait_iron_feet" }, manager.PermanentTraitIds);
    }

    // ---- 散功重修 ----

    [Fact]
    public void RespecKungFu_EmptySlot_ThrowsInvalidOperationException()
    {
        var manager = new KungFuManager();
        int insight = 50;

        Assert.Throws<InvalidOperationException>(() => manager.RespecKungFu(false, ref insight));
        Assert.Throws<InvalidOperationException>(() => manager.RespecKungFu(true, ref insight));
        Assert.Equal(50, insight);
    }

    [Fact]
    public void RespecKungFu_Level1_RemovesKungFu_ReducesInsight_NoTraitInherited()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_zixia", level: 1, progress: 10);
        int insight = 40;

        var result = manager.RespecKungFu(false, ref insight);

        Assert.Equal("kf_zixia", result.RemovedKungFuId);
        Assert.Equal(40, result.OldInsight);
        Assert.Equal(25, result.NewInsight);
        Assert.Equal(25, insight);
        Assert.Null(result.InheritedTrait);
        Assert.Null(manager.MainSlot);
        Assert.Empty(manager.PermanentTraits);
        Assert.False(manager.HasTrait("trait_star_arm"));
    }

    [Fact]
    public void RespecKungFu_Level2_InheritsTrait_ClampsInsightAtZero()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_zixia");
        Assert.True(manager.CommitBreakthrough(manager.MainSlot!));
        int insight = 10;

        var result = manager.RespecKungFu(false, ref insight);

        Assert.Equal("kf_zixia", result.RemovedKungFuId);
        Assert.Equal(10, result.OldInsight);
        Assert.Equal(0, result.NewInsight);
        Assert.Equal(0, insight);
        Assert.NotNull(result.InheritedTrait);
        Assert.Same(catalog.KungfusById["kf_zixia"].RespecInheritance, result.InheritedTrait);
        Assert.Equal("trait_star_arm", result.InheritedTrait!.TraitId);
        Assert.Null(manager.MainSlot);
        Assert.True(manager.HasTrait("trait_star_arm"));
        Assert.Same(result.InheritedTrait, Assert.Single(manager.PermanentTraits));

        // The inherited trait's effects are now queryable for the next combat.
        var effect = Assert.Single(manager.GetActiveRespecTraitEffects("ON_FIRST_ATTACK_EACH_TURN"));
        Assert.Equal("ADD_DAMAGE", effect.Op);
        Assert.Equal(3, effect.Base);
    }

    [Fact]
    public void RespecKungFu_SubSlot_ClearsOnlySubSlot_AndRespectsReductionArguments()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        manager.EquipMain(catalog.KungfusById["kf_zixia"]);
        manager.EquipSub(catalog.KungfusById["kf_jiaofu"], initialLevel: 2);
        int insight = 30;

        var result = manager.RespecKungFu(isSubSlot: true, ref insight, insightReduction: 0);

        Assert.Equal("kf_jiaofu", result.RemovedKungFuId);
        Assert.Equal(30, insight);
        Assert.Equal(30, result.NewInsight);
        Assert.Equal("trait_iron_feet", result.InheritedTrait!.TraitId);
        Assert.Null(manager.SubSlot);
        Assert.NotNull(manager.MainSlot);
        Assert.Equal("kf_zixia", manager.MainSlot!.Definition.Id);

        // Negative reduction is clamped to zero (no insight gain).
        manager.EquipSub(catalog.KungfusById["kf_jiaofu"], initialLevel: 1);
        insight = 22;
        var noChange = manager.RespecKungFu(true, ref insight, insightReduction: -10);
        Assert.Equal(22, insight);
        Assert.Null(noChange.InheritedTrait);
        Assert.Null(manager.SubSlot);
    }

    [Fact]
    public void RespecKungFu_RepeatedRespec_DeduplicatesInheritedTrait()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        int insight = 100;

        manager.EquipMain(catalog.KungfusById["kf_zixia"], initialLevel: 2);
        var first = manager.RespecKungFu(false, ref insight);
        manager.EquipMain(catalog.KungfusById["kf_zixia"], initialLevel: 2);
        var second = manager.RespecKungFu(false, ref insight);

        Assert.Equal(15, first.OldInsight - first.NewInsight);
        Assert.Equal(15, second.OldInsight - second.NewInsight);
        Assert.Equal("trait_star_arm", first.InheritedTrait!.TraitId);
        Assert.Equal("trait_star_arm", second.InheritedTrait!.TraitId);
        Assert.Single(manager.PermanentTraits);
        Assert.Equal(new[] { "trait_star_arm" }, manager.PermanentTraitIds);
    }

    // ---- 快照投影 ----

    [Fact]
    public void GetSlotSnapshot_NullWhenEmpty_ProjectsSlotsLevelsAndDualState()
    {
        var catalog = LoadCatalog();
        var manager = new KungFuManager();
        var insight = new InsightService(initialInsight: 0);

        Assert.Null(manager.GetSlotSnapshot(isSubSlot: false, insight));
        Assert.Null(manager.GetSlotSnapshot(isSubSlot: true, insight));

        manager.EquipMain(catalog.KungfusById["kf_zixia"], initialLevel: 1, initialProgress: 3);
        manager.EquipSub(catalog.KungfusById["kf_jiaofu"], initialLevel: 1, initialProgress: 1);

        var main = manager.GetSlotSnapshot(false, insight);
        Assert.NotNull(main);
        Assert.Equal("kf_zixia", main!.KungFuId);
        Assert.Equal("青城紫霞功", main.EffectiveName);
        Assert.Equal(1, main.Level);
        Assert.Equal(3, main.BreakthroughProgress);
        Assert.Equal(15, main.BreakthroughTarget);
        Assert.False(main.IsSubSlot);
        Assert.False(main.IsAltStateActive);
        Assert.Equal(100, main.EffectiveScalePercent);

        var sub = manager.GetSlotSnapshot(true, insight);
        Assert.NotNull(sub);
        Assert.Equal("kf_jiaofu", sub!.KungFuId);
        Assert.Equal("脚夫行气诀", sub.EffectiveName);
        Assert.Equal(6, sub.BreakthroughTarget);
        Assert.True(sub.IsSubSlot);
        Assert.False(sub.IsAltStateActive);
        Assert.Equal(50, sub.EffectiveScalePercent);

        // Cross the 60 insight line: CORRUPT main mutates, AWAKEN_PURIFY sub also awakens at threshold.
        insight.ModifyInsight(60);
        var mainAlt = manager.GetSlotSnapshot(false, insight)!;
        Assert.True(mainAlt.IsAltStateActive);
        Assert.Equal("星彩食髓法", mainAlt.EffectiveName);
        Assert.Equal(100, mainAlt.EffectiveScalePercent);

        var subAlt = manager.GetSlotSnapshot(true, insight)!;
        Assert.True(subAlt.IsAltStateActive);
        Assert.Equal("【凡心定锚】铁肩担道", subAlt.EffectiveName);
        Assert.Equal(50, subAlt.EffectiveScalePercent);

        // Snapshot stays a live projection of breakthrough progress.
        manager.RecordAndDetectReadyBreakthroughs("ON_THREE_STAGE_COMBO", 5);
        Assert.Equal(8, manager.GetSlotSnapshot(false, insight)!.BreakthroughProgress);
    }

    [Fact]
    public void GetSlotSnapshot_YanhuoPermanentPurify_ShowsAltStateBelowThreshold()
    {
        var catalog = LoadCatalog();
        var manager = ManagerWithMain(catalog, "kf_yanhuo", level: 1, progress: 2);
        var insight = new InsightService(initialInsight: 60);

        Assert.True(manager.CheckAndApplyYanhuoPermanentPurify(insight));
        insight.ModifyInsight(-60);

        var snapshot = manager.GetSlotSnapshot(false, insight)!;
        Assert.Equal("kf_yanhuo", snapshot.KungFuId);
        Assert.Equal("【凡心定锚】万法归凡·烟火真身", snapshot.EffectiveName);
        Assert.True(snapshot.IsAltStateActive);
        Assert.Equal(10, snapshot.BreakthroughTarget);
        Assert.Equal(2, snapshot.BreakthroughProgress);
        Assert.False(snapshot.IsSubSlot);
        Assert.Equal(100, snapshot.EffectiveScalePercent);
    }
}
