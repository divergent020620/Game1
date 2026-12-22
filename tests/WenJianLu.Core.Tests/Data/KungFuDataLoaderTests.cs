using System.Text.Json.Nodes;
using WenJianLu.Core.Data;
using Xunit;

namespace WenJianLu.Core.Tests.Data;

public sealed class KungFuDataLoaderTests
{
    [Fact]
    public void LoadFromFile_ReadsAllSevenDualStateKungfus()
    {
        var catalog = KungFuDataLoader.LoadFromFile(GetDataPath("kungfu.json"));

        Assert.Equal(7, catalog.Count);
        Assert.Equal(7, catalog.Kungfus.Count);
        Assert.Equal(7, catalog.KungfusById.Count);
        Assert.Equal(
            new[]
            {
                "kf_tuna", "kf_songtao", "kf_zixia", "kf_wangqing",
                "kf_jiaofu", "kf_suanpan", "kf_yanhuo"
            },
            catalog.Kungfus.Select(kungfu => kungfu.Id));

        AssertKungFu(
            catalog,
            "kf_tuna",
            archetype: "NONE",
            rarity: "BASIC",
            corruptionBehavior: "AWAKEN_PURIFY",
            normalName: "庄稼把式吐纳",
            altName: "【凡心定锚】喘匀这口气",
            traitId: "trait_commoner_sinew",
            breakthroughEvent: "ON_WIN_WITHOUT_ULTIMATE",
            breakthroughTarget: 3);
        AssertKungFu(
            catalog,
            "kf_songtao",
            archetype: "QINGCHENG",
            rarity: "RARE",
            corruptionBehavior: "CORRUPT",
            normalName: "松涛剑诀",
            altName: "松髓蚀骨诀",
            traitId: "trait_brittle_sword",
            breakthroughEvent: "ON_FINISHER_KILL",
            breakthroughTarget: 6);
        AssertKungFu(
            catalog,
            "kf_zixia",
            archetype: "QINGCHENG",
            rarity: "EPIC",
            corruptionBehavior: "CORRUPT",
            normalName: "青城紫霞功",
            altName: "星彩食髓法",
            traitId: "trait_star_arm",
            breakthroughEvent: "ON_THREE_STAGE_COMBO",
            breakthroughTarget: 15);
        AssertKungFu(
            catalog,
            "kf_wangqing",
            archetype: "QINGCHENG",
            rarity: "LEGENDARY",
            corruptionBehavior: "CORRUPT",
            normalName: "太上忘情剑典",
            altName: "无名剑冢录",
            traitId: "trait_sword_tinnitus",
            breakthroughEvent: "ON_FINISHER_PLAYED_SAME_TURN",
            breakthroughTarget: 2);
        AssertKungFu(
            catalog,
            "kf_jiaofu",
            archetype: "COMMONER",
            rarity: "RARE",
            corruptionBehavior: "AWAKEN_PURIFY",
            normalName: "脚夫行气诀",
            altName: "【凡心定锚】铁肩担道",
            traitId: "trait_iron_feet",
            breakthroughEvent: "ON_PARRY_TRIGGERED",
            breakthroughTarget: 6);
        AssertKungFu(
            catalog,
            "kf_suanpan",
            archetype: "COMMONER",
            rarity: "EPIC",
            corruptionBehavior: "AWAKEN_PURIFY",
            normalName: "算盘心法·斤斤计较",
            altName: "【凡心定锚】铁算平魔录",
            traitId: "trait_sharp_abacus",
            breakthroughEvent: "ON_DEBT_APPLIED_TOTAL",
            breakthroughTarget: 30);
        AssertKungFu(
            catalog,
            "kf_yanhuo",
            archetype: "COMMONER",
            rarity: "LEGENDARY",
            corruptionBehavior: "AWAKEN_PURIFY",
            normalName: "人间烟火经",
            altName: "【凡心定锚】万法归凡·烟火真身",
            traitId: "trait_untainted_mortal",
            breakthroughEvent: "ON_ELITE_OR_BOSS_POLLUTION_BURNED",
            breakthroughTarget: 10);
    }

    [Fact]
    public void LoadFromFile_ParsesConcreteKungFuEffectsFields()
    {
        var catalog = KungFuDataLoader.LoadFromFile(GetDataPath("kungfu.json"));

        // 青城紫霞功 2 重：每回合首张【起手】费用 -1（costDelta 与负 base/upgraded）
        var zixia = catalog.KungfusById["kf_zixia"];
        var zixiaTier2 = zixia.Normal.Tiers[1];
        var costModifier = zixiaTier2.Triggers[0].Effects[0];
        Assert.Equal("ON_TURN_START", zixiaTier2.Triggers[0].Event);
        Assert.Equal("MODIFY_NEXT_CARD_COST", costModifier.Op);
        Assert.Equal(-1, costModifier.Base);
        Assert.Equal(-1, costModifier.Upgraded);
        Assert.Equal(-1, costModifier.CostDelta);
        Assert.Equal("OPENER", costModifier.FilterTag);

        // 星彩食髓法：回合开始向抽牌堆塞 1 张【呓语】
        var starInject = zixia.AltState!.Triggers
            .SelectMany(trigger => trigger.Effects)
            .Single(effect => effect.Op == "INJECT_CARD");
        Assert.Equal("pol_whisper", starInject.CardId);
        Assert.Equal("DRAW_PILE", starInject.Zone);
        Assert.Equal(1, starInject.Count);

        // 星斑左臂散功底蕴：首攻 +3 伤害，最大生命永久 -6
        var starArm = zixia.RespecInheritance;
        Assert.Equal("星斑左臂", starArm.Name);
        Assert.Equal(2, starArm.MinLevelRequired);
        Assert.Equal(new[] { "ON_FIRST_ATTACK_EACH_TURN", "ON_ACQUIRE_PERMANENT" }, starArm.Effects.Select(e => e.Event));
        Assert.Equal("ADD_DAMAGE", starArm.Effects[0].Op);
        Assert.Equal(3, starArm.Effects[0].Base);
        Assert.Equal("MODIFY_MAX_HP", starArm.Effects[1].Op);
        Assert.Equal(-6, starArm.Effects[1].Base);

        // 铁算平魔录：焚毁污染 → 全体敌人 4 层欠账
        var suanpan = catalog.KungfusById["kf_suanpan"];
        var altDebt = suanpan.AltState!.Triggers
            .SelectMany(trigger => trigger.Effects)
            .Single(effect => effect.Op == "APPLY_DEBT");
        Assert.Equal("ALL_ENEMIES", altDebt.Target);
        Assert.Equal(4, altDebt.Base);

        // 万法归凡·烟火真身：回合末全体真实伤害按目标欠账缩放
        var yanhuo = catalog.KungfusById["kf_yanhuo"];
        var debtDamage = yanhuo.AltState!.Triggers
            .SelectMany(trigger => trigger.Effects)
            .Single(effect => effect.Op == "DEAL_DAMAGE");
        Assert.Equal("ALL_ENEMIES", debtDamage.Target);
        Assert.Equal("TARGET_DEBT", debtDamage.ScaleBy);
        Assert.Equal(1, debtDamage.ScaleFactor);
        Assert.Equal(1, debtDamage.ScaleUpgradedFactor);
        Assert.True(debtDamage.IgnoreBlock);
        Assert.True(debtDamage.IncludeBoneArmor);
        Assert.Equal("NO_POLLUTION_IN_HAND", debtDamage.Condition);

        // 太上忘情剑典：收势消耗剑意每层额外增伤提升至 +5
        var wangqing = catalog.KungfusById["kf_wangqing"];
        var finisherBonus = wangqing.Normal.Tiers[0].Triggers[0].Effects[0];
        Assert.Equal("MODIFY_FINISHER_INTENT_BONUS", finisherBonus.Op);
        Assert.Equal(5, finisherBonus.Base);
        Assert.Equal("SWORD_INTENT", finisherBonus.Resource);

        // 庄稼把式吐纳：2 重开局 +4 架势 & 散功底蕴每场免疫首次污染伤害
        var tuna = catalog.KungfusById["kf_tuna"];
        var combatStartBlock = tuna.Normal.Tiers[1].Triggers
            .Single(trigger => trigger.Event == "ON_COMBAT_START")
            .Effects.Single();
        Assert.Equal("GAIN_BLOCK", combatStartBlock.Op);
        Assert.Equal(4, combatStartBlock.Base);
        var sinew = Assert.Single(tuna.RespecInheritance.Effects);
        Assert.Equal("IMMUNE_DAMAGE", sinew.Op);
        Assert.Equal(1, sinew.MaxTriggersPerCombat);
    }

    [Fact]
    public void LoadFromJson_RejectsDuplicateKungFuId()
    {
        var root = ParseValidKungFuCatalog();
        var kungfus = root["kungfus"]!.AsArray();
        kungfus.Add(kungfus[0]!.DeepClone());

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("kf_sample", error.Message);
        Assert.Contains("Duplicate kungfu ID", error.Reason);
        Assert.Equal("kungfus[1].id", error.Location);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("archetype")]
    [InlineData("rarity")]
    [InlineData("element")]
    [InlineData("corruptionBehavior")]
    [InlineData("normal")]
    [InlineData("altState")]
    [InlineData("respecInheritance")]
    public void LoadFromJson_RejectsMissingRequiredKungFuFields(string field)
    {
        var root = ParseValidKungFuCatalog();
        root["kungfus"]![0]!.AsObject().Remove(field);

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains(field, error.Message);
    }

    [Fact]
    public void LoadFromJson_RejectsMissingSchema()
    {
        var root = ParseValidKungFuCatalog();
        root.Remove("$schema");

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("$schema", error.Location);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void LoadFromJson_RejectsNonPositiveBreakthroughTarget(int targetCount)
    {
        var root = ParseValidKungFuCatalog();
        root["kungfus"]![0]!["normal"]!["tiers"]![1]!["breakthrough"]!["targetCount"] = targetCount;

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("kf_sample", error.Message);
        Assert.Contains("targetCount", error.Location);
        Assert.Contains("greater than zero", error.Reason);
    }

    [Fact]
    public void LoadFromJson_RejectsUnknownOpInTriggerEffects()
    {
        var root = ParseValidKungFuCatalog();
        root["kungfus"]![0]!["normal"]!["tiers"]![0]!["triggers"]![0]!["effects"]![0]!["op"] = "UNKNOWN_KUNGFU_OP";

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("UNKNOWN_KUNGFU_OP", error.Message);
        Assert.Contains("kungfus[0](id='kf_sample').normal.tiers[0].triggers[0].effects[0].op", error.Location);
    }

    [Fact]
    public void LoadFromJson_RejectsUnknownOpInAltStateEffects()
    {
        var root = ParseValidKungFuCatalog();
        root["kungfus"]![0]!["altState"]!["triggers"]![0]!["effects"]![0]!["op"] = "UNKNOWN_ALT_OP";

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("UNKNOWN_ALT_OP", error.Message);
        Assert.Contains("altState.triggers[0].effects[0].op", error.Location);
    }

    [Fact]
    public void LoadFromJson_RejectsUnknownOpInRespecInheritanceEffects()
    {
        var root = ParseValidKungFuCatalog();
        root["kungfus"]![0]!["respecInheritance"]!["effects"]![0]!["op"] = "UNKNOWN_RESPEC_OP";

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("UNKNOWN_RESPEC_OP", error.Message);
        Assert.Contains("respecInheritance.effects[0].op", error.Location);
    }

    [Fact]
    public void LoadFromJson_RejectsTierLevelsNotStartingAtOne()
    {
        var root = ParseValidKungFuCatalog();
        root["kungfus"]![0]!["normal"]!["tiers"]![0]!["level"] = 2;

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("normal.tiers[0].level", error.Location);
    }

    [Fact]
    public void LoadFromJson_RejectsAltStateWithoutTiersOrTriggers()
    {
        var root = ParseValidKungFuCatalog();
        root["kungfus"]![0]!["altState"]!.AsObject().Remove("triggers");

        var error = Assert.Throws<DataValidationException>(() => KungFuDataLoader.LoadFromJson(root.ToJsonString()));

        Assert.Contains("altState", error.Location);
        Assert.Contains("requires either tiers or triggers", error.Reason);
    }

    [Fact]
    public void MergeCardCatalogs_MergesCardsAndStarterDecksAndKeepsFirstOnDuplicateId()
    {
        var starter = JsonDataLoader.LoadCardsFromJson(CreateCardCatalogJson(
            "card_a", "card_shared", starterDeck: new[] { "card_a", "card_shared" }));
        var extra = JsonDataLoader.LoadCardsFromJson(CreateCardCatalogJson(
            "card_b", "card_shared", starterDeck: new[] { "card_b" }, sharedCardName: "后表覆盖名"));

        var merged = JsonDataLoader.MergeCardCatalogs(starter, extra);

        Assert.Equal(3, merged.CardsById.Count);
        Assert.True(merged.CardsById.ContainsKey("card_a"));
        Assert.True(merged.CardsById.ContainsKey("card_b"));
        // First catalog wins for duplicate IDs.
        Assert.Equal("测试招式-card_a", merged.CardsById["card_a"].NormalState.Name);
        Assert.Equal("测试招式-card_shared", merged.CardsById["card_shared"].NormalState.Name);
        Assert.Equal(
            new[] { "card_a", "card_shared", "card_b" },
            merged.StarterDeckCardIds);
    }

    [Fact]
    public void MergeCardCatalogs_RealCatalogsMergeIntoUnifiedCatalog()
    {
        var starter = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_starter.json"));
        var sprint2 = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_sprint2.json"));

        var merged = JsonDataLoader.MergeCardCatalogs(starter, sprint2);

        Assert.Equal(13, merged.CardsById.Count);
        Assert.Equal(20, merged.StarterDeckCardIds.Count);
        Assert.All(merged.StarterDeckCardIds, id => Assert.True(merged.CardsById.ContainsKey(id)));
    }

    [Fact]
    public void MergeCardCatalogs_RejectsNullCatalog()
    {
        var catalog = JsonDataLoader.LoadCardsFromJson(CreateCardCatalogJson("card_a", "card_b", new[] { "card_a" }));

        Assert.Throws<ArgumentNullException>(() => JsonDataLoader.MergeCardCatalogs(null!));
        Assert.Throws<ArgumentException>(() => JsonDataLoader.MergeCardCatalogs(catalog, null!));
    }

    [Fact]
    public void LoadCardsFromJson_SupportsAllTwelveSprint3OpsAndNewFields()
    {
        var effects = new JsonArray
        {
            Simple("APPLY_DEBT", "SINGLE_ENEMY", 3),
            Simple("DOUBLE_DEBT", "SINGLE_ENEMY", 0),
            new JsonObject
            {
                ["op"] = "CONSUME_DEBT_DAMAGE",
                ["target"] = "SINGLE_ENEMY",
                ["base"] = 4,
                ["upgraded"] = 6,
                ["ratioPercent"] = 50,
                ["healPerStack"] = 1,
                ["postureBreakPerStacks"] = 5,
                ["qiPerStacks"] = 10
            },
            Simple("HEAL", "SELF", 5),
            Simple("GAIN_QI", "SELF", 1),
            new JsonObject
            {
                ["op"] = "MODIFY_NEXT_CARD_COST",
                ["target"] = "SELF",
                ["base"] = -1,
                ["upgraded"] = -1,
                ["costDelta"] = -1,
                ["filterTag"] = "CHAINER"
            },
            new JsonObject
            {
                ["op"] = "PULL_CARD",
                ["target"] = "SELF",
                ["base"] = 1,
                ["upgraded"] = 1,
                ["zone"] = "DRAW_PILE",
                ["filterTag"] = "OPENER"
            },
            new JsonObject
            {
                ["op"] = "DISCARD_CARDS",
                ["target"] = "SELF",
                ["base"] = 1,
                ["upgraded"] = 1,
                ["count"] = 1,
                ["then"] = new JsonArray { Simple("GAIN_BLOCK", "SELF", 3) }
            },
            Simple("CLEANSE_SELF_DEBUFF", "SELF", 1),
            new JsonObject
            {
                ["op"] = "REGISTER_POWER",
                ["target"] = "SELF",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["powerId"] = "power_songfeng_sword_intent"
            },
            Simple("GRANT_LEDGER_GRUDGE", "SELF", 1),
            new JsonObject
            {
                ["op"] = "BREAK_ALL_BLOCK",
                ["target"] = "ALL_ENEMIES",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["ignoreBlock"] = true,
                ["includeBoneArmor"] = true
            },
            new JsonObject
            {
                ["op"] = "DEAL_DAMAGE",
                ["target"] = "ALL_ENEMIES",
                ["base"] = 4,
                ["upgraded"] = 6,
                ["scaleBy"] = "TARGET_DEBT",
                ["scaleFactor"] = 1,
                ["scaleUpgradedFactor"] = 2,
                ["maxTriggersPerCombat"] = 3
            },
            new JsonObject
            {
                ["op"] = "MODIFY_INSIGHT",
                ["target"] = "SELF",
                ["base"] = -2,
                ["upgraded"] = -3
            }
        };

        var catalog = JsonDataLoader.LoadCardsFromJson(CreateCardCatalogJson("card_a", "card_b", new[] { "card_a" }, effects: effects));
        var parsed = catalog.CardsById["card_a"].NormalState.Effects;

        Assert.Equal(14, parsed.Count);
        Assert.Equal("APPLY_DEBT", parsed[0].Op);
        Assert.Equal("DOUBLE_DEBT", parsed[1].Op);

        var settle = parsed[2];
        Assert.Equal("CONSUME_DEBT_DAMAGE", settle.Op);
        Assert.Equal(50, settle.RatioPercent);
        Assert.Equal(1, settle.HealPerStack);
        Assert.Equal(5, settle.PostureBreakPerStacks);
        Assert.Equal(10, settle.QiPerStacks);
        Assert.Equal(100, parsed[0].RatioPercent); // default unchanged

        var cost = parsed[5];
        Assert.Equal(-1, cost.Base);
        Assert.Equal(-1, cost.CostDelta);
        Assert.Equal("CHAINER", cost.FilterTag);

        var pull = parsed[6];
        Assert.Equal("DRAW_PILE", pull.Zone);
        Assert.Equal("OPENER", pull.FilterTag);

        var discard = parsed[7];
        Assert.Equal("DISCARD_CARDS", discard.Op);
        var thenEffect = Assert.Single(discard.Then!);
        Assert.Equal("GAIN_BLOCK", thenEffect.Op);
        Assert.Equal(3, thenEffect.Base);

        Assert.Equal("CLEANSE_SELF_DEBUFF", parsed[8].Op);
        Assert.Equal("power_songfeng_sword_intent", parsed[9].PowerId);
        Assert.Equal("GRANT_LEDGER_GRUDGE", parsed[10].Op);

        var breakAll = parsed[11];
        Assert.Equal("ALL_ENEMIES", breakAll.Target);
        Assert.True(breakAll.IgnoreBlock);
        Assert.True(breakAll.IncludeBoneArmor);

        var scaledDamage = parsed[12];
        Assert.Equal("TARGET_DEBT", scaledDamage.ScaleBy);
        Assert.Equal(1, scaledDamage.ScaleFactor);
        Assert.Equal(2, scaledDamage.ScaleUpgradedFactor);
        Assert.Equal(3, scaledDamage.MaxTriggersPerCombat);

        var insight = parsed[13];
        Assert.Equal(-2, insight.Base);
        Assert.Equal(-3, insight.Upgraded);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsUnknownOpInsideDiscardCardsThen()
    {
        var effects = new JsonArray
        {
            new JsonObject
            {
                ["op"] = "DISCARD_CARDS",
                ["target"] = "SELF",
                ["base"] = 1,
                ["upgraded"] = 1,
                ["count"] = 1,
                ["then"] = new JsonArray
                {
                    new JsonObject { ["op"] = "UNKNOWN_DISCARD_OP", ["target"] = "SELF", ["base"] = 1, ["upgraded"] = 1 }
                }
            }
        };

        var json = CreateCardCatalogJson("card_a", "card_b", new[] { "card_a" }, effects: effects);
        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("UNKNOWN_DISCARD_OP", error.Message);
        Assert.Contains("normalState.effects[0].then[0].op", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsNegativeMagnitudeOnOpsOtherThanInsightAndCost()
    {
        var effects = new JsonArray { Simple("DEAL_DAMAGE", "SINGLE_ENEMY", -4) };
        var json = CreateCardCatalogJson("card_a", "card_b", new[] { "card_a" }, effects: effects);

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("DEAL_DAMAGE", error.Message);
        Assert.Contains("negative", error.Reason);
        Assert.Contains("normalState.effects[0].", error.Location);
        Assert.True(error.Location.EndsWith(".base", StringComparison.Ordinal) || error.Location.EndsWith(".upgraded", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadCardsFromJson_RejectsRegisterPowerWithoutPowerId()
    {
        var effects = new JsonArray { Simple("REGISTER_POWER", "SELF", 0) };
        var json = CreateCardCatalogJson("card_a", "card_b", new[] { "card_a" }, effects: effects);

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("REGISTER_POWER", error.Reason);
        Assert.EndsWith("normalState.effects[0].powerId", error.Location);
    }

    [Fact]
    public void DefaultAllowedOps_ContainsSprint1To3Ops()
    {
        var expected = new[]
        {
            "DEAL_DAMAGE", "GAIN_BLOCK", "DRAW_CARDS", "BREAK_POSTURE", "GAIN_RESOURCE",
            "CONSUME_RESOURCE_DAMAGE", "APPLY_PARRY", "MODIFY_INSIGHT", "INJECT_CARD",
            "BURN_POLLUTION", "LOSE_HP", "APPLY_STATUS", "CONDITIONAL", "BRANCH_DAMAGE",
            "APPLY_DEBT", "DOUBLE_DEBT", "CONSUME_DEBT_DAMAGE", "HEAL", "GAIN_QI",
            "MODIFY_NEXT_CARD_COST", "PULL_CARD", "DISCARD_CARDS", "CLEANSE_SELF_DEBUFF",
            "REGISTER_POWER", "GRANT_LEDGER_GRUDGE", "BREAK_ALL_BLOCK"
        };

        Assert.All(expected, op => Assert.Contains(op, JsonDataLoader.DefaultAllowedOps));
        Assert.All(expected, op => Assert.Contains(op, KungFuDataLoader.DefaultAllowedOps));
        Assert.DoesNotContain("NOT_A_REAL_OP", JsonDataLoader.DefaultAllowedOps);
    }

    private static void AssertKungFu(
        KungFuCatalog catalog,
        string id,
        string archetype,
        string rarity,
        string corruptionBehavior,
        string normalName,
        string altName,
        string traitId,
        string breakthroughEvent,
        int breakthroughTarget)
    {
        var kungfu = catalog.KungfusById[id];
        Assert.Equal(archetype, kungfu.Archetype);
        Assert.Equal(rarity, kungfu.Rarity);
        Assert.Equal(corruptionBehavior, kungfu.CorruptionBehavior);
        Assert.False(string.IsNullOrWhiteSpace(kungfu.Element));

        Assert.Equal(normalName, kungfu.Normal.Name);
        Assert.InRange(kungfu.Normal.Tiers.Count, 1, 2);
        for (int index = 0; index < kungfu.Normal.Tiers.Count; index++)
        {
            var tier = kungfu.Normal.Tiers[index];
            Assert.Equal(index + 1, tier.Level);
            Assert.False(string.IsNullOrWhiteSpace(tier.Desc));
            Assert.NotEmpty(tier.Triggers);
        }

        var baseTier = kungfu.Normal.Tiers[0];
        Assert.Null(baseTier.Breakthrough);
        var secondTier = kungfu.Normal.Tiers[1];
        var breakthrough = Assert.IsType<KungFuBreakthroughCondition>(secondTier.Breakthrough);
        Assert.Equal(breakthroughEvent, breakthrough.Event);
        Assert.Equal(breakthroughTarget, breakthrough.TargetCount);
        Assert.True(breakthrough.TargetCount > 0);

        var altState = Assert.IsType<KungFuStateDefinition>(kungfu.AltState);
        Assert.Equal(altName, altState.Name);
        Assert.False(string.IsNullOrWhiteSpace(altState.Desc));
        Assert.NotEmpty(altState.Triggers);

        var subSlot = Assert.IsType<KungFuSubSlotModifier>(kungfu.SubSlotModifier);
        Assert.InRange(subSlot.ScalePercent, 1, 100);
        Assert.False(string.IsNullOrWhiteSpace(subSlot.Desc));

        var respec = kungfu.RespecInheritance;
        Assert.Equal(traitId, respec.TraitId);
        Assert.Equal(2, respec.MinLevelRequired);
        Assert.False(string.IsNullOrWhiteSpace(respec.Name));
        Assert.False(string.IsNullOrWhiteSpace(respec.Desc));
        Assert.NotEmpty(respec.Effects);
        Assert.All(respec.Effects, effect =>
        {
            Assert.False(string.IsNullOrWhiteSpace(effect.Event));
            Assert.Contains(effect.Op, KungFuDataLoader.DefaultAllowedOps);
        });
    }

    private static JsonObject Simple(string op, string target, int value) => new()
    {
        ["op"] = op,
        ["target"] = target,
        ["base"] = value,
        ["upgraded"] = value
    };

    private static JsonObject ParseValidKungFuCatalog() => JsonNode.Parse("""
        {
          "$schema": "https://wenjianlu.dev/schemas/kungfu.v1.json",
          "kungfus": [
            {
              "id": "kf_sample",
              "archetype": "QINGCHENG",
              "rarity": "EPIC",
              "element": "YANG",
              "corruptionBehavior": "CORRUPT",
              "normal": {
                "name": "示例心法",
                "desc": "示例。",
                "tiers": [
                  {
                    "level": 1,
                    "desc": "每回合抽 1 张牌。",
                    "triggers": [
                      {
                        "event": "ON_TURN_START",
                        "effects": [
                          { "op": "DRAW_CARDS", "target": "SELF", "base": 1, "upgraded": 1 }
                        ]
                      }
                    ]
                  },
                  {
                    "level": 2,
                    "breakthrough": { "event": "ON_THREE_STAGE_COMBO", "targetCount": 5 },
                    "desc": "每回合抽 1 张牌，额外回复 1 点真气。",
                    "triggers": [
                      {
                        "event": "ON_TURN_START",
                        "effects": [
                          { "op": "GAIN_QI", "target": "SELF", "base": 1, "upgraded": 1 }
                        ]
                      }
                    ]
                  }
                ]
              },
              "altState": {
                "name": "示例异化",
                "desc": "示例异化效果。",
                "triggers": [
                  {
                    "event": "ON_TURN_START",
                    "effects": [
                      { "op": "MODIFY_INSIGHT", "target": "SELF", "base": 2, "upgraded": 2 }
                    ]
                  }
                ]
              },
              "subSlotModifier": {
                "scalePercent": 50,
                "desc": "辅修时效果减半。"
              },
              "respecInheritance": {
                "minLevelRequired": 2,
                "traitId": "trait_sample",
                "name": "示例底蕴",
                "desc": "散功底蕴示例。",
                "effects": [
                  {
                    "event": "ON_ACQUIRE_PERMANENT",
                    "op": "MODIFY_MAX_HP",
                    "target": "SELF",
                    "base": -5,
                    "upgraded": -5
                  }
                ]
              }
            }
          ]
        }
        """)!.AsObject();

    private static string CreateCardCatalogJson(
        string firstId,
        string secondId,
        string[] starterDeck,
        string? sharedCardName = null,
        JsonArray? effects = null)
    {
        JsonObject MakeCard(string id, string? nameOverride = null) => new()
        {
            ["id"] = id,
            ["archetype"] = "NONE",
            ["rarity"] = "COMMON",
            ["cardType"] = "ATTACK",
            ["comboRole"] = "NONE",
            ["parryStyle"] = "NONE",
            ["canSlotAsUltimate"] = false,
            ["corruptionBehavior"] = "CORRUPT",
            ["normalState"] = new JsonObject
            {
                ["name"] = nameOverride ?? $"测试招式-{id}",
                ["flavorText"] = "测试说明",
                ["artOverlayId"] = "art_sample",
                ["cost"] = 1,
                ["effects"] = effects?.DeepClone() ?? new JsonArray { Simple("DEAL_DAMAGE", "SINGLE_ENEMY", 5) }
            }
        };

        var cards = new JsonArray { MakeCard(firstId, sharedCardName) };
        if (!string.Equals(firstId, secondId, StringComparison.Ordinal))
        {
            cards.Add(MakeCard(secondId, sharedCardName));
        }

        var root = new JsonObject
        {
            ["$schema"] = "https://wenjianlu.dev/schemas/card.v1.json",
            ["starterDeck"] = new JsonArray(starterDeck.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()),
            ["cards"] = cards
        };
        return root.ToJsonString();
    }

    private static string GetDataPath(string fileName)
    {
        var repositoryRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        return Path.Combine(repositoryRoot, "godot", "Data", fileName);
    }
}
