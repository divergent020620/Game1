using System.Text.Json.Nodes;
using WenJianLu.Core.Data;
using Xunit;

namespace WenJianLu.Core.Tests.Data;

public sealed class Sprint2DataLoaderTests
{
    [Fact]
    public void LoadCardsFromFile_ReadsSprint2CatalogWithExactDualStateNumbers()
    {
        var cards = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_sprint2.json"));

        Assert.Equal(9, cards.CardsById.Count);
        Assert.Equal(10, cards.StarterDeckCardIds.Count);
        Assert.Equal(2, cards.StarterDeckCardIds.Count(id => id == "qc_bajian"));
        Assert.Equal(2, cards.StarterDeckCardIds.Count(id => id == "qc_yunlong"));
        Assert.Equal(2, cards.StarterDeckCardIds.Count(id => id == "qc_guiqiao"));
        Assert.Equal(1, cards.StarterDeckCardIds.Count(id => id == "qc_tingfeng"));
        Assert.Equal(1, cards.StarterDeckCardIds.Count(id => id == "qc_jianji"));
        Assert.Equal(2, cards.StarterDeckCardIds.Count(id => id == "sj_chaidao"));

        var deck = StarterDeckBuilder.BuildStarterDeck(cards);
        Assert.Equal(10, deck.Count);
        Assert.All(deck, card => Assert.False(card.IsPollution));

        AssertQingchengComboSamples(cards);
        AssertParryAndCommonerSamples(cards);
        AssertPollutionCards(cards);
    }

    private static void AssertQingchengComboSamples(CardCatalog cards)
    {
        var bajian = cards.CardsById["qc_bajian"];
        Assert.Equal("ATTACK", bajian.CardType);
        Assert.Equal("OPENER", bajian.ComboRole);
        Assert.Equal("CORRUPT", bajian.CorruptionBehavior);
        Assert.Equal("NONE", bajian.ParryStyle);
        Assert.Equal(0, bajian.NormalState.Cost);
        Assert.Equal("拔剑式", bajian.NormalState.Name);
        Assert.Equal(2, bajian.NormalState.Effects.Count);
        AssertDamage(bajian.NormalState.Effects[0], 5, 8, hits: 1);

        var bajianConditional = bajian.NormalState.Effects[1];
        Assert.Equal("CONDITIONAL", bajianConditional.Op);
        Assert.Equal("IS_FIRST_CARD_OF_TURN", bajianConditional.Condition);
        var bajianThen = RequireEffects(bajianConditional.Then);
        Assert.Equal(2, bajianThen.Count);
        Assert.Equal("DRAW_CARDS", bajianThen[0].Op);
        Assert.Equal(("SELF", 1, 1), (bajianThen[0].Target, bajianThen[0].Base, bajianThen[0].Upgraded));
        Assert.Equal("GAIN_RESOURCE", bajianThen[1].Op);
        Assert.Equal("SWORD_INTENT", bajianThen[1].Resource);
        Assert.Equal(("SELF", 1, 1), (bajianThen[1].Target, bajianThen[1].Base, bajianThen[1].Upgraded));

        var fuyin = Assert.IsType<CardStateDefinition>(bajian.AltState);
        Assert.Equal("剥皮引", fuyin.Name);
        Assert.Equal(0, fuyin.Cost);
        Assert.Equal(3, fuyin.Effects.Count);
        AssertDamage(fuyin.Effects[0], 7, 10, hits: 1);
        Assert.Equal("APPLY_STATUS", fuyin.Effects[1].Op);
        Assert.Equal("INTERNAL_INJURY", fuyin.Effects[1].Status);
        Assert.Equal(("SINGLE_ENEMY", 2, 2), (fuyin.Effects[1].Target, fuyin.Effects[1].Base, fuyin.Effects[1].Upgraded));
        var fuyinConditional = fuyin.Effects[2];
        Assert.Equal("CONDITIONAL", fuyinConditional.Op);
        Assert.Equal("IS_FIRST_CARD_OF_TURN", fuyinConditional.Condition);
        var fuyinThen = RequireEffects(fuyinConditional.Then);
        Assert.Equal(3, fuyinThen.Count);
        Assert.Equal(("DRAW_CARDS", "SELF", 2, 2), (fuyinThen[0].Op, fuyinThen[0].Target, fuyinThen[0].Base, fuyinThen[0].Upgraded));
        Assert.Equal(("MODIFY_INSIGHT", "SELF", 2, 2), (fuyinThen[1].Op, fuyinThen[1].Target, fuyinThen[1].Base, fuyinThen[1].Upgraded));
        Assert.Equal("INJECT_CARD", fuyinThen[2].Op);
        Assert.Equal("pol_whisper", fuyinThen[2].CardId);
        Assert.Equal("DISCARD_PILE", fuyinThen[2].Zone);
        Assert.Equal(1, fuyinThen[2].Count);

        var yunlong = cards.CardsById["qc_yunlong"];
        Assert.Equal(("ATTACK", "CHAINER", "CORRUPT"), (yunlong.CardType, yunlong.ComboRole, yunlong.CorruptionBehavior));
        Assert.Equal(1, yunlong.NormalState.Cost);
        Assert.Equal("云龙三折", yunlong.NormalState.Name);
        var yunlongBranch = Assert.Single(yunlong.NormalState.Effects);
        Assert.Equal("BRANCH_DAMAGE", yunlongBranch.Op);
        Assert.Equal("COMBO_CHAINER_TRIGGERED", yunlongBranch.Condition);
        var yunlongTrue = RequireEffects(yunlongBranch.IfTrue);
        Assert.Equal(2, yunlongTrue.Count);
        AssertDamage(yunlongTrue[0], 6, 8, hits: 2);
        Assert.Equal("BREAK_POSTURE", yunlongTrue[1].Op);
        Assert.Equal(("SINGLE_ENEMY", 1, 1), (yunlongTrue[1].Target, yunlongTrue[1].Base, yunlongTrue[1].Upgraded));
        var yunlongFalse = RequireEffects(yunlongBranch.IfFalse);
        AssertDamage(Assert.Single(yunlongFalse), 6, 8, hits: 1);

        var nigu = Assert.IsType<CardStateDefinition>(yunlong.AltState);
        Assert.Equal("逆骨三错", nigu.Name);
        var niguBranch = Assert.Single(nigu.Effects);
        Assert.Equal("BRANCH_DAMAGE", niguBranch.Op);
        Assert.Equal("COMBO_CHAINER_TRIGGERED", niguBranch.Condition);
        var niguTrue = RequireEffects(niguBranch.IfTrue);
        Assert.Equal(2, niguTrue.Count);
        AssertDamage(niguTrue[0], 8, 10, hits: 3);
        Assert.Equal("LOSE_HP", niguTrue[1].Op);
        Assert.Equal(("SELF", 2, 2), (niguTrue[1].Target, niguTrue[1].Base, niguTrue[1].Upgraded));
        var niguFalse = RequireEffects(niguBranch.IfFalse);
        Assert.Equal(2, niguFalse.Count);
        AssertDamage(niguFalse[0], 8, 10, hits: 2);
        Assert.Equal("BREAK_POSTURE", niguFalse[1].Op);
        Assert.Equal(("SINGLE_ENEMY", 2, 2), (niguFalse[1].Target, niguFalse[1].Base, niguFalse[1].Upgraded));

        var guiqiao = cards.CardsById["qc_guiqiao"];
        Assert.Equal(("ATTACK", "FINISHER", "CORRUPT"), (guiqiao.CardType, guiqiao.ComboRole, guiqiao.CorruptionBehavior));
        Assert.Equal(1, guiqiao.NormalState.Cost);
        Assert.Equal("归鞘斩", guiqiao.NormalState.Name);
        Assert.Equal(2, guiqiao.NormalState.Effects.Count);
        var guiqiaoConsume = guiqiao.NormalState.Effects[0];
        Assert.Equal("CONSUME_RESOURCE_DAMAGE", guiqiaoConsume.Op);
        Assert.Equal(("SINGLE_ENEMY", 9, 12), (guiqiaoConsume.Target, guiqiaoConsume.Base, guiqiaoConsume.Upgraded));
        Assert.Equal("SWORD_INTENT", guiqiaoConsume.Resource);
        Assert.Equal((3, 4), (guiqiaoConsume.PerStackBonus, guiqiaoConsume.PerStackUpgradedBonus));
        var guiqiaoConditional = guiqiao.NormalState.Effects[1];
        Assert.Equal("CONDITIONAL", guiqiaoConditional.Op);
        Assert.Equal("COMBO_FINISHER_TRIGGERED", guiqiaoConditional.Condition);
        var guiqiaoGuard = Assert.Single(RequireEffects(guiqiaoConditional.Then));
        Assert.Equal("GAIN_BLOCK", guiqiaoGuard.Op);
        Assert.Equal(("SELF", 6, 9), (guiqiaoGuard.Target, guiqiaoGuard.Base, guiqiaoGuard.Upgraded));

        var heguan = Assert.IsType<CardStateDefinition>(guiqiao.AltState);
        Assert.Equal("合棺斩", heguan.Name);
        Assert.Equal(2, heguan.Effects.Count);
        var heguanConsume = heguan.Effects[0];
        Assert.Equal("CONSUME_RESOURCE_DAMAGE", heguanConsume.Op);
        Assert.Equal((12, 16), (heguanConsume.Base, heguanConsume.Upgraded));
        Assert.Equal("SWORD_INTENT", heguanConsume.Resource);
        Assert.Equal((5, 5), (heguanConsume.PerStackBonus, heguanConsume.PerStackUpgradedBonus));
        var heguanConditional = heguan.Effects[1];
        Assert.Equal("CONDITIONAL", heguanConditional.Op);
        Assert.Equal("COMBO_FINISHER_TRIGGERED", heguanConditional.Condition);
        var heguanThen = RequireEffects(heguanConditional.Then);
        Assert.Equal(2, heguanThen.Count);
        Assert.Equal("GAIN_BLOCK", heguanThen[0].Op);
        Assert.Equal((10, 10), (heguanThen[0].Base, heguanThen[0].Upgraded));
        var burnWhisper = heguanThen[1];
        Assert.Equal("BURN_POLLUTION", burnWhisper.Op);
        Assert.Equal("HAND", burnWhisper.Zone);
        Assert.Equal(new[] { "pol_whisper" }, RequireStrings(burnWhisper.CardFilter));
        Assert.Equal(1, burnWhisper.Count);
        var burnBonus = Assert.Single(RequireEffects(burnWhisper.Then));
        AssertDamage(burnBonus, 8, 8, hits: 1);
    }

    private static void AssertParryAndCommonerSamples(CardCatalog cards)
    {
        var tingfeng = cards.CardsById["qc_tingfeng"];
        Assert.Equal(("PARRY", "NONE", "SOFT", "CORRUPT"), (tingfeng.CardType, tingfeng.ComboRole, tingfeng.ParryStyle, tingfeng.CorruptionBehavior));
        Assert.Equal(1, tingfeng.NormalState.Cost);
        Assert.Equal("青城听风架", tingfeng.NormalState.Name);
        var softParry = Assert.Single(tingfeng.NormalState.Effects);
        Assert.Equal("APPLY_PARRY", softParry.Op);
        Assert.Equal(("SELF", 7, 10, "SOFT"), (softParry.Target, softParry.Base, softParry.Upgraded, softParry.ParryStyle));
        var softCounters = RequireEffects(softParry.ParryCounterEffects);
        Assert.Equal(2, softCounters.Count);
        Assert.Equal("GAIN_RESOURCE", softCounters[0].Op);
        Assert.Equal(("SELF", "SWORD_INTENT", 2, 2), (softCounters[0].Target, softCounters[0].Resource, softCounters[0].Base, softCounters[0].Upgraded));
        Assert.Equal("BREAK_POSTURE", softCounters[1].Op);
        Assert.Equal(("SINGLE_ENEMY", 2, 2), (softCounters[1].Target, softCounters[1].Base, softCounters[1].Upgraded));

        var gujie = Assert.IsType<CardStateDefinition>(tingfeng.AltState);
        Assert.Equal("骨节逆折架", gujie.Name);
        var corruptedParry = Assert.Single(gujie.Effects);
        Assert.Equal("APPLY_PARRY", corruptedParry.Op);
        Assert.Equal((10, 13, "SOFT"), (corruptedParry.Base, corruptedParry.Upgraded, corruptedParry.ParryStyle));
        Assert.Equal(60, corruptedParry.CounterReflectPercent);
        var corruptedCounters = RequireEffects(corruptedParry.ParryCounterEffects);
        var insightCounter = Assert.Single(corruptedCounters);
        Assert.Equal("MODIFY_INSIGHT", insightCounter.Op);
        Assert.Equal(("SELF", 2, 2), (insightCounter.Target, insightCounter.Base, insightCounter.Upgraded));

        var jianji = cards.CardsById["qc_jianji"];
        Assert.Equal(("PARRY", "NONE", "HARD", "CORRUPT"), (jianji.CardType, jianji.ComboRole, jianji.ParryStyle, jianji.CorruptionBehavior));
        Assert.Equal(1, jianji.NormalState.Cost);
        Assert.Equal("剑脊格挡", jianji.NormalState.Name);
        var hardParry = Assert.Single(jianji.NormalState.Effects);
        Assert.Equal("APPLY_PARRY", hardParry.Op);
        Assert.Equal((6, 9, "HARD"), (hardParry.Base, hardParry.Upgraded, hardParry.ParryStyle));
        var hardCounters = RequireEffects(hardParry.ParryCounterEffects);
        Assert.Equal(2, hardCounters.Count);
        Assert.Equal("DEAL_DAMAGE", hardCounters[0].Op);
        Assert.Equal(("ATTACKER", 4, 6), (hardCounters[0].Target, hardCounters[0].Base, hardCounters[0].Upgraded));
        Assert.False(hardCounters[0].IgnoreBlock);
        Assert.Equal("GAIN_RESOURCE", hardCounters[1].Op);
        Assert.Equal(("SELF", "SWORD_INTENT", 1, 1), (hardCounters[1].Target, hardCounters[1].Resource, hardCounters[1].Base, hardCounters[1].Upgraded));

        var heimo = Assert.IsType<CardStateDefinition>(jianji.AltState);
        Assert.Equal("黑墨凝盾", heimo.Name);
        var corruptedHardParry = Assert.Single(heimo.Effects);
        Assert.Equal("APPLY_PARRY", corruptedHardParry.Op);
        Assert.Equal((9, 12, "HARD"), (corruptedHardParry.Base, corruptedHardParry.Upgraded, corruptedHardParry.ParryStyle));
        var corruptedHardCounters = RequireEffects(corruptedHardParry.ParryCounterEffects);
        Assert.Equal(2, corruptedHardCounters.Count);
        Assert.Equal("DEAL_DAMAGE", corruptedHardCounters[0].Op);
        Assert.Equal(("ATTACKER", 7, 9), (corruptedHardCounters[0].Target, corruptedHardCounters[0].Base, corruptedHardCounters[0].Upgraded));
        Assert.True(corruptedHardCounters[0].IgnoreBlock);
        Assert.Equal("INJECT_CARD", corruptedHardCounters[1].Op);
        Assert.Equal("pol_whisper", corruptedHardCounters[1].CardId);
        Assert.Equal("DISCARD_PILE", corruptedHardCounters[1].Zone);
        Assert.Equal(1, corruptedHardCounters[1].Count);

        var chaidao = cards.CardsById["sj_chaidao"];
        Assert.Equal(("ATTACK", "CHAINER", "AWAKEN_PURIFY"), (chaidao.CardType, chaidao.ComboRole, chaidao.CorruptionBehavior));
        Assert.Equal(1, chaidao.NormalState.Cost);
        Assert.Equal("柴刀劈硬木", chaidao.NormalState.Name);
        var chaidaoBranch = Assert.Single(chaidao.NormalState.Effects);
        Assert.Equal("BRANCH_DAMAGE", chaidaoBranch.Op);
        Assert.Equal("TARGET_HAS_BLOCK_OR_DEFEND_INTENT", chaidaoBranch.Condition);
        var chaidaoTrue = RequireEffects(chaidaoBranch.IfTrue);
        Assert.Equal(2, chaidaoTrue.Count);
        AssertDamage(chaidaoTrue[0], 11, 15, hits: 1);
        Assert.Equal("BREAK_POSTURE", chaidaoTrue[1].Op);
        Assert.Equal(("SINGLE_ENEMY", 1, 1), (chaidaoTrue[1].Target, chaidaoTrue[1].Base, chaidaoTrue[1].Upgraded));
        var chaidaoFalse = RequireEffects(chaidaoBranch.IfFalse);
        AssertDamage(Assert.Single(chaidaoFalse), 7, 10, hits: 1);

        var niujie = Assert.IsType<CardStateDefinition>(chaidao.AltState);
        Assert.Equal("【去魅】顺纹解牛刀", niujie.Name);
        Assert.Equal(3, niujie.Effects.Count);
        var niujieDamage = niujie.Effects[0];
        Assert.Equal("DEAL_DAMAGE", niujieDamage.Op);
        Assert.Equal((9, 13), (niujieDamage.Base, niujieDamage.Upgraded));
        Assert.True(niujieDamage.IgnoreBlock);
        Assert.True(niujieDamage.IgnoreBoneArmor);
        var niujieBreak = niujie.Effects[1];
        Assert.Equal("BREAK_POSTURE", niujieBreak.Op);
        Assert.Equal(("SINGLE_ENEMY", 2, 2), (niujieBreak.Target, niujieBreak.Base, niujieBreak.Upgraded));
        var niujieBurn = niujie.Effects[2];
        Assert.Equal("BURN_POLLUTION", niujieBurn.Op);
        Assert.Equal("HAND", niujieBurn.Zone);
        Assert.Equal(new[] { "pol_whisper" }, RequireStrings(niujieBurn.CardFilter));
        Assert.Equal(1, niujieBurn.Count);
    }

    private static void AssertPollutionCards(CardCatalog cards)
    {
        var expectations = new (string Id, string Name, bool RetainInHand)[]
        {
            ("pol_whisper", "呓语", false),
            ("pol_egg", "活卵", true),
            ("pol_madness", "癫狂", true),
        };

        foreach (var (id, name, retainInHand) in expectations)
        {
            var pollution = cards.CardsById[id];
            Assert.True(pollution.IsPollution);
            Assert.True(pollution.Unplayable);
            Assert.False(pollution.ExhaustOnPlay);
            Assert.Equal(retainInHand, pollution.RetainInHand);
            Assert.Equal("NONE", pollution.CorruptionBehavior);
            Assert.Equal("NONE", pollution.ComboRole);
            Assert.Equal("NONE", pollution.ParryStyle);
            Assert.Equal(0, pollution.NormalState.Cost);
            Assert.Equal(name, pollution.NormalState.Name);
            Assert.Empty(pollution.NormalState.Effects);
            Assert.Null(pollution.AltState);
        }
    }

    [Fact]
    public void LoadEnemiesFromFile_ReadsSprint2EnemiesWithDualStateFields()
    {
        var enemies = JsonDataLoader.LoadEnemiesFromFile(GetDataPath("enemies_sprint2.json"));

        Assert.Equal(3, enemies.EnemiesById.Count);

        var swordBoy = enemies.EnemiesById["enemy_qc_sword_boy"];
        Assert.Equal(1, swordBoy.Act);
        Assert.Equal(36, swordBoy.BaseMaxHp);
        Assert.Equal(4, swordBoy.BaseMaxPosture);
        Assert.Equal<int?>(3, swordBoy.CorruptedMaxPosture);
        Assert.Equal(0, swordBoy.BaseBoneArmor);
        Assert.Equal(5, swordBoy.OnStaggerBreakSelfDamage);
        Assert.Equal("pol_whisper", swordBoy.OnFastHitInjectCardId);
        Assert.Equal("青城闭关剑童", swordBoy.NormalName);
        Assert.Equal("剑骨寄生体", swordBoy.CorruptedName);
        Assert.Equal(new[] { 0, 1 }, swordBoy.LoopActions.Select(action => action.Step));

        var swordBoyFast = swordBoy.LoopActions[0];
        Assert.Equal(("青城快剑", "FAST", 4, 2, 0), (swordBoyFast.Normal.Name, swordBoyFast.Normal.Style, swordBoyFast.Normal.Damage, swordBoyFast.Normal.Hits, swordBoyFast.Normal.Block));
        var swordBoyFastCorrupted = Assert.IsType<EnemyIntentDefinition>(swordBoyFast.Corrupted);
        Assert.Equal(("骨剑连刺", "FAST", 4, 2), (swordBoyFastCorrupted.Name, swordBoyFastCorrupted.Style, swordBoyFastCorrupted.Damage, swordBoyFastCorrupted.Hits));
        var swordBoyGuard = swordBoy.LoopActions[1];
        Assert.Equal(("横剑架势", "BUFF", 0, 6), (swordBoyGuard.Normal.Name, swordBoyGuard.Normal.Style, swordBoyGuard.Normal.Damage, swordBoyGuard.Normal.Block));
        Assert.Equal("骨刺撑架", Assert.IsType<EnemyIntentDefinition>(swordBoyGuard.Corrupted).Name);

        var puppet = enemies.EnemiesById["enemy_qc_wooden_puppet"];
        Assert.Equal(55, puppet.BaseMaxHp);
        Assert.Equal(6, puppet.BaseMaxPosture);
        Assert.Equal(4, puppet.BaseBoneArmor);
        Assert.Null(puppet.CorruptedMaxPosture);
        Assert.Equal("外门试剑木偶", puppet.NormalName);
        Assert.Equal("缝合工友傀儡", puppet.CorruptedName);
        Assert.Equal(2, puppet.LoopActions.Count);
        var puppetHard = puppet.LoopActions[0].Normal;
        Assert.Equal(("木臂重拍", "HARD", 10, 1), (puppetHard.Name, puppetHard.Style, puppetHard.Damage, puppetHard.Hits));
        Assert.Equal("缝合重锤", Assert.IsType<EnemyIntentDefinition>(puppet.LoopActions[0].Corrupted).Name);
        var puppetArmor = puppet.LoopActions[1].Normal;
        Assert.Equal(("叠甲架势", "BUFF", 8), (puppetArmor.Name, puppetArmor.Style, puppetArmor.Block));

        var worm = enemies.EnemiesById["minion_worm_servant"];
        Assert.Equal(2, worm.Act);
        Assert.Equal(15, worm.BaseMaxHp);
        Assert.Equal(2, worm.BaseMaxPosture);
        Assert.Equal("虫侍", worm.NormalName);
        Assert.Equal("虫侍", worm.CorruptedName);
        var wormAttack = Assert.Single(worm.LoopActions);
        Assert.Equal(("啃噬", "FAST", 4, 1), (wormAttack.Normal.Name, wormAttack.Normal.Style, wormAttack.Normal.Damage, wormAttack.Normal.Hits));
        Assert.Null(wormAttack.Corrupted);
    }

    [Fact]
    public void Sprint1Catalogs_StillLoadWithDefaultSprint2Fields()
    {
        var cards = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_starter.json"));
        Assert.Equal(4, cards.CardsById.Count);
        Assert.All(cards.CardsById.Values, card =>
        {
            Assert.False(card.IsPollution);
            Assert.False(card.Unplayable);
            Assert.False(card.ExhaustOnPlay);
            Assert.False(card.RetainInHand);
            Assert.All(card.NormalState.Effects, effect =>
            {
                Assert.Equal(1, effect.Hits);
                Assert.False(effect.IgnoreBlock);
                Assert.False(effect.IgnoreBoneArmor);
                Assert.Null(effect.Condition);
                Assert.Null(effect.Then);
                Assert.Null(effect.IfTrue);
                Assert.Null(effect.IfFalse);
                Assert.Null(effect.Resource);
                Assert.Null(effect.Status);
                Assert.Null(effect.CardId);
                Assert.Null(effect.Zone);
                Assert.Null(effect.CardFilter);
                Assert.Null(effect.ParryStyle);
                Assert.Null(effect.ParryCounterEffects);
            });
        });

        var enemies = JsonDataLoader.LoadEnemiesFromFile(GetDataPath("enemies_dummy.json"));
        var dummy = enemies.EnemiesById["dummy_qingcheng_puppet"];
        Assert.Null(dummy.CorruptedMaxPosture);
        Assert.Equal(0, dummy.BaseBoneArmor);
        Assert.Equal(0, dummy.OnStaggerBreakSelfDamage);
        Assert.Null(dummy.OnFastHitInjectCardId);
        Assert.All(dummy.LoopActions, action =>
        {
            Assert.Equal(1, action.Normal.Hits);
            Assert.False(action.Normal.Pierce);
            Assert.Null(action.Normal.InjectCardId);
            Assert.Equal(0, action.Normal.InjectCount);
            Assert.Null(action.Normal.InjectZone);
            Assert.Equal(0, action.Normal.InternalInjury);
        });
    }

    [Fact]
    public void LoadCardsFromJson_RejectsUnknownOpInsideConditionalThenWithCardAndPathContext()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray
        {
            new JsonObject
            {
                ["op"] = "CONDITIONAL",
                ["target"] = "SELF",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["condition"] = "IS_FIRST_CARD_OF_TURN",
                ["then"] = new JsonArray
                {
                    new JsonObject { ["op"] = "UNKNOWN_THEN_OP", ["target"] = "SELF", ["base"] = 1, ["upgraded"] = 1 }
                }
            }
        });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("UNKNOWN_THEN_OP", error.Message);
        Assert.Contains("normalState.effects[0].then[0].op", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsUnknownOpInsideBranchDamageTrueList()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray
        {
            new JsonObject
            {
                ["op"] = "BRANCH_DAMAGE",
                ["target"] = "SINGLE_ENEMY",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["condition"] = "TARGET_HAS_BLOCK_OR_DEFEND_INTENT",
                ["ifTrue"] = new JsonArray
                {
                    new JsonObject { ["op"] = "UNKNOWN_TRUE_OP", ["target"] = "SINGLE_ENEMY", ["base"] = 11, ["upgraded"] = 15 }
                },
                ["ifFalse"] = new JsonArray { DamageEffect(7) }
            }
        });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("UNKNOWN_TRUE_OP", error.Message);
        Assert.Contains("normalState.effects[0].ifTrue[0].op", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsUnknownOpInsideBranchDamageFalseList()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray
        {
            new JsonObject
            {
                ["op"] = "BRANCH_DAMAGE",
                ["target"] = "SINGLE_ENEMY",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["condition"] = "COMBO_CHAINER_TRIGGERED",
                ["ifTrue"] = new JsonArray { DamageEffect(6) },
                ["ifFalse"] = new JsonArray
                {
                    new JsonObject { ["op"] = "UNKNOWN_FALSE_OP", ["target"] = "SINGLE_ENEMY", ["base"] = 6, ["upgraded"] = 6 }
                }
            }
        });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("UNKNOWN_FALSE_OP", error.Message);
        Assert.Contains("normalState.effects[0].ifFalse[0].op", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsUnknownOpInsideParryCounterEffects()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray
        {
            new JsonObject
            {
                ["op"] = "APPLY_PARRY",
                ["target"] = "SELF",
                ["base"] = 6,
                ["upgraded"] = 9,
                ["parryStyle"] = "HARD",
                ["parryCounterEffects"] = new JsonArray
                {
                    new JsonObject { ["op"] = "UNKNOWN_COUNTER_OP", ["target"] = "ATTACKER", ["base"] = 4, ["upgraded"] = 6 }
                }
            }
        });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("UNKNOWN_COUNTER_OP", error.Message);
        Assert.Contains("normalState.effects[0].parryCounterEffects[0].op", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsConditionalWithoutConditionName()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray
        {
            new JsonObject
            {
                ["op"] = "CONDITIONAL",
                ["target"] = "SELF",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["then"] = new JsonArray { DamageEffect(5) }
            }
        });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("CONDITIONAL", error.Reason);
        Assert.EndsWith("normalState.effects[0].condition", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsBranchDamageWithoutConditionName()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray
        {
            new JsonObject
            {
                ["op"] = "BRANCH_DAMAGE",
                ["target"] = "SINGLE_ENEMY",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["ifTrue"] = new JsonArray { DamageEffect(11) },
                ["ifFalse"] = new JsonArray { DamageEffect(7) }
            }
        });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("BRANCH_DAMAGE", error.Reason);
        Assert.EndsWith("normalState.effects[0].condition", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsBranchDamageMissingFalseBranch()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray
        {
            new JsonObject
            {
                ["op"] = "BRANCH_DAMAGE",
                ["target"] = "SINGLE_ENEMY",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["condition"] = "COMBO_CHAINER_TRIGGERED",
                ["ifTrue"] = new JsonArray { DamageEffect(6) }
            }
        });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("BRANCH_DAMAGE", error.Reason);
        Assert.EndsWith("normalState.effects[0].ifFalse", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_AcceptsNestingAtMaximumDepth()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray { BuildNestedConditional(conditionalDepth: 7) });

        var catalog = JsonDataLoader.LoadCardsFromJson(json);

        Assert.True(catalog.CardsById.ContainsKey("sample_card"));
    }

    [Fact]
    public void LoadCardsFromJson_RejectsNestingBeyondMaximumDepth()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray { BuildNestedConditional(conditionalDepth: 8) });

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains($"maximum depth of {JsonDataLoader.MaxEffectNestingDepth}", error.Reason);
        Assert.Contains("normalState.effects[0]", error.Location);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsEmptyEffectsForPlayableCard()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray());

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("normalState.effects", error.Location);
        Assert.Contains("at least one effect", error.Reason);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsEmptyAltStateEffectsForPlayableCard()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray { DamageEffect(5) }, altEffects: new JsonArray());

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(json));

        Assert.Contains("sample_card", error.Message);
        Assert.Contains("altState.effects", error.Location);
        Assert.Contains("at least one effect", error.Reason);
    }

    [Fact]
    public void LoadCardsFromJson_AllowsEmptyEffectsForUnplayablePollutionCard()
    {
        var json = CreateCatalogWithNormalEffects(new JsonArray(), isPollution: true, unplayable: true);

        var catalog = JsonDataLoader.LoadCardsFromJson(json);
        var card = catalog.CardsById["sample_card"];

        Assert.True(card.IsPollution);
        Assert.True(card.Unplayable);
        Assert.Empty(card.NormalState.Effects);
    }

    private static void AssertDamage(CardEffectDefinition effect, int expectedBase, int expectedUpgraded, int hits)
    {
        Assert.Equal("DEAL_DAMAGE", effect.Op);
        Assert.Equal("SINGLE_ENEMY", effect.Target);
        Assert.Equal(expectedBase, effect.Base);
        Assert.Equal(expectedUpgraded, effect.Upgraded);
        Assert.Equal(hits, effect.Hits);
    }

    private static IReadOnlyList<CardEffectDefinition> RequireEffects(IReadOnlyList<CardEffectDefinition>? effects)
    {
        Assert.NotNull(effects);
        return effects!;
    }

    private static IReadOnlyList<string> RequireStrings(IReadOnlyList<string>? values)
    {
        Assert.NotNull(values);
        return values!;
    }

    private static JsonObject DamageEffect(int damage) => new()
    {
        ["op"] = "DEAL_DAMAGE",
        ["target"] = "SINGLE_ENEMY",
        ["base"] = damage,
        ["upgraded"] = damage
    };

    private static JsonObject BuildNestedConditional(int conditionalDepth)
    {
        JsonNode current = DamageEffect(1);
        for (int index = 0; index < conditionalDepth; index++)
        {
            current = new JsonObject
            {
                ["op"] = "CONDITIONAL",
                ["target"] = "SELF",
                ["base"] = 0,
                ["upgraded"] = 0,
                ["condition"] = "IS_FIRST_CARD_OF_TURN",
                ["then"] = new JsonArray(current)
            };
        }

        return current.AsObject();
    }

    private static string CreateCatalogWithNormalEffects(
        JsonArray normalEffects,
        bool isPollution = false,
        bool unplayable = false,
        JsonArray? altEffects = null)
    {
        var card = new JsonObject
        {
            ["id"] = "sample_card",
            ["archetype"] = "NONE",
            ["rarity"] = "COMMON",
            ["cardType"] = "ATTACK",
            ["comboRole"] = "NONE",
            ["parryStyle"] = "NONE",
            ["canSlotAsUltimate"] = false,
            ["corruptionBehavior"] = "CORRUPT",
            ["isPollution"] = isPollution,
            ["unplayable"] = unplayable,
            ["exhaustOnPlay"] = false,
            ["retainInHand"] = false,
            ["normalState"] = new JsonObject
            {
                ["name"] = "测试招式",
                ["flavorText"] = "测试说明",
                ["artOverlayId"] = "art_sample",
                ["cost"] = 0,
                ["effects"] = normalEffects
            }
        };

        if (altEffects is not null)
        {
            card["altState"] = new JsonObject
            {
                ["name"] = "测试异化",
                ["flavorText"] = "异化说明",
                ["artOverlayId"] = "art_sample_alt",
                ["cost"] = 0,
                ["effects"] = altEffects
            };
        }

        var root = new JsonObject
        {
            ["$schema"] = "https://wenjianlu.dev/schemas/card.v1.json",
            ["starterDeck"] = new JsonArray { "sample_card" },
            ["cards"] = new JsonArray { card }
        };
        return root.ToJsonString();
    }

    private static string GetDataPath(string fileName)
    {
        var repositoryRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        return Path.Combine(repositoryRoot, "godot", "Data", fileName);
    }
}
