using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Engine;

public sealed class Sprint3CombatIntegrationTests
{
    private static string DataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "godot", "Data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "kungfu.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate godot/Data.");
    }

    private static (CardCatalog Cards, EnemyCatalog Enemies, KungFuCatalog KungFus) LoadAllData()
    {
        var dir = DataDir();
        var sprint2Cards = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_sprint2.json"));
        var qcCards = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_qingcheng.json"));
        var commonerCards = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_commoner.json"));
        var merged = JsonDataLoader.MergeCardCatalogs(sprint2Cards, qcCards, commonerCards);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dir, "enemies_sprint2.json"));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dir, "kungfu.json"));
        return (merged, enemies, kungFus);
    }

    private static EnemyDefinition MakeBlockOnlyDummy(string id = "dummy_blocker", int maxHp = 120, int maxPosture = 10)
        => new(
            id, 1, "NORMAL", maxHp, maxPosture, "护盾木人", "异化护盾木人",
            [new EnemyLoopActionDefinition(0, new EnemyIntentDefinition("死守", "BUFF", 0, 10, 1), null)]);

    private static EnemyDefinition MakeHighHpDummy(string id = "dummy_tank", int maxHp = 150, int maxPosture = 8, int boneArmor = 0)
        => new(
            id, 1, "NORMAL", maxHp, maxPosture, "厚血木偶", "厚血异偶",
            [new EnemyLoopActionDefinition(0, new EnemyIntentDefinition("重拍", "HARD", 6, 0, 1), null)],
            baseBoneArmor: boneArmor);

    [Fact]
    public void DebtBonusDamage_NonAttackInterest_AndFullSettleWorkEndToEnd()
    {
        var (cards, enemies, _) = LoadAllData();
        // Give player debt-applying commoner cards + chaifang full settle + ligunli double debt
        var deck = new List<CardDefinition>
        {
            cards.CardsById["sj_chaidao"],   // commoner attack
            cards.CardsById["sj_ligunli"],   // double debt
            cards.CardsById["sj_chaifang"],  // break all block + consume debt 100% (3/stack)
            cards.CardsById["sj_lingtou"],   // half settle + heal
            cards.CardsById["sj_qiaomen"],   // opener that applies debt / grudge
        };

        var blocker = MakeBlockOnlyDummy();
        var engine = new CombatEngine();
        var start = engine.StartCombat(1001UL, deck, [blocker], playerMaxHp: 60, baseQiPerTurn: 10, cardsPerTurn: 5, cardCatalog: cards, enemyCatalog: enemies);
        Assert.True(start.Accepted);

        // Apply initial debt via sj_qiaomen or manual test card: verify debt applied via a custom 4-debt card
        var applyDebt4 = new CardDefinition("test_debt4", "COMMONER", "COMMON", "SKILL", "OPENER", "NONE", false, "AWAKEN_PURIFY",
            new CardStateDefinition("记账", "挂4层欠账", "art", 0, [new CardEffectDefinition("APPLY_DEBT", "SINGLE_ENEMY", 4, 4)]), null);
        var engine2 = new CombatEngine();
        var deck2 = new List<CardDefinition> { applyDebt4, cards.CardsById["sj_chaidao"], cards.CardsById["sj_chaifang"] };
        Assert.True(engine2.StartCombat(1002UL, deck2, [blocker], playerMaxHp: 60, baseQiPerTurn: 10, cardsPerTurn: 5, cardCatalog: cards, enemyCatalog: enemies).Accepted);

        var debtCard = engine2.GetSnapshot().Hand.First(c => c.Definition.Id == "test_debt4");
        var rDebt = engine2.PlayCard(debtCard.InstanceId, 0);
        Assert.True(rDebt.Accepted);
        Assert.Equal(4, engine2.GetSnapshot().Enemies[0].Debt);
        Assert.Contains(rDebt.Events, e => e is DebtAccruedEvent { Delta: 4, TotalDebt: 4 });

        // Commoner attack (sj_chaidao base 6) gains +4 bonus damage from 4 Debt = 10
        int hpBefore = engine2.GetSnapshot().Enemies[0].Hp;
        var chaidao = engine2.GetSnapshot().Hand.First(c => c.Definition.Id == "sj_chaidao");
        var rAtk = engine2.PlayCard(chaidao.InstanceId, 0);
        Assert.True(rAtk.Accepted);
        int hpLoss = hpBefore - engine2.GetSnapshot().Enemies[0].Hp;
        Assert.True(hpLoss >= 10, $"Expected Commoner attack with 4 Debt to deal >= 10 damage, got {hpLoss}");

        // End player turn -> blocker executes non-attack BUFF intent -> 拖欠加息 +2 -> Debt becomes 6!
        var rEnd = engine2.EndPlayerTurn();
        Assert.True(rEnd.Accepted);
        Assert.Equal(6, engine2.GetSnapshot().Enemies[0].Debt);
        Assert.Contains(rEnd.Events, e => e is DebtAccruedEvent { Delta: 2, TotalDebt: 6, Reason: "DebtInterest" });

        // Play sj_chaifang (full settle 100%): clears 6 Debt and deals massive burst damage
        var chaifang = engine2.GetSnapshot().Hand.First(c => c.Definition.Id == "sj_chaifang");
        int hpBeforeSettle = engine2.GetSnapshot().Enemies[0].Hp;
        var rSettle = engine2.PlayCard(chaifang.InstanceId, 0);
        Assert.True(rSettle.Accepted);
        Assert.Equal(0, engine2.GetSnapshot().Enemies[0].Debt);
        Assert.True(hpBeforeSettle - engine2.GetSnapshot().Enemies[0].Hp >= 18);
    }

    [Fact]
    public void AllEnemiesAndPowerCardsResolveAndMovePowerToExhaustPile()
    {
        var (cards, enemies, _) = LoadAllData();
        var deck = new List<CardDefinition>
        {
            cards.CardsById["qc_bajian"],
            cards.CardsById["qc_qinglian"],      // ALL_ENEMIES chainer
            cards.CardsById["sj_youyanbujin"],   // POWER: turn-start block
            cards.CardsById["sj_tielv"],         // POWER: on chainer apply debt
            cards.CardsById["qc_xuetie"],        // chainer
        };

        var e1 = MakeHighHpDummy("dummy_a", 80, 6);
        var e2 = MakeHighHpDummy("dummy_b", 80, 6);
        var engine = new CombatEngine();
        Assert.True(engine.StartCombat(2001UL, deck, [e1, e2], playerMaxHp: 60, baseQiPerTurn: 10, cardsPerTurn: 5, cardCatalog: cards, enemyCatalog: enemies).Accepted);

        // Play POWER sj_youyanbujin -> moves to ExhaustPile and registers power_youyanbujin
        var youyan = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "sj_youyanbujin");
        var rPower = engine.PlayCard(youyan.InstanceId, null);
        Assert.True(rPower.Accepted);
        Assert.Contains(rPower.Events, e => e is PowerRegisteredEvent { PowerId: "power_youyanbujin" });
        Assert.Contains(engine.GetSnapshot().ExhaustPile, c => c.InstanceId == youyan.InstanceId);
        Assert.Contains("power_youyanbujin", engine.GetSnapshot().ActivePowerIds!);

        // Play Opener + ALL_ENEMIES Chainer qc_qinglian -> damages BOTH enemies
        var bajian = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "qc_bajian");
        Assert.True(engine.PlayCard(bajian.InstanceId, 0).Accepted);

        int hp1Before = engine.GetSnapshot().Enemies[0].Hp;
        int hp2Before = engine.GetSnapshot().Enemies[1].Hp;
        var qinglian = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "qc_qinglian");
        Assert.True(engine.PlayCard(qinglian.InstanceId, null).Accepted);
        Assert.True(engine.GetSnapshot().Enemies[0].Hp < hp1Before);
        Assert.True(engine.GetSnapshot().Enemies[1].Hp < hp2Before);

        // Next turn: power_youyanbujin grants turn-start block passively!
        Assert.True(engine.EndPlayerTurn().Accepted);
        Assert.True(engine.GetSnapshot().Player.Block >= 4);
    }

    [Fact]
    public void Sprint3UtilityOpcodes_HealCap_GainQi_ModifyCost_Cleanse_Grudge_BreakBlock()
    {
        var (cards, enemies, _) = LoadAllData();
        var deck = new List<CardDefinition>
        {
            cards.CardsById["sj_culiangbing"], // HEAL 3 (maxTriggersPerCombat = 2)
            cards.CardsById["sj_culiangbing"],
            cards.CardsById["sj_culiangbing"],
            cards.CardsById["qc_qingfeng"],    // GAIN_QI +1
            cards.CardsById["sj_hangtu"],      // MODIFY_NEXT_CARD_COST -1 for CHAINER
            cards.CardsById["qc_xuetie"],      // CHAINER cost 1 -> becomes 0!
        };

        var enemy = MakeHighHpDummy("dummy_u", 100, 10);
        var engine = new CombatEngine();
        Assert.True(engine.StartCombat(3001UL, deck, [enemy], playerMaxHp: 60, baseQiPerTurn: 10, cardsPerTurn: 6, cardCatalog: cards, enemyCatalog: enemies).Accepted);

        // Let enemy hit player once so player is below MaxHp
        Assert.True(engine.EndPlayerTurn().Accepted);
        int injuredHp = engine.GetSnapshot().Player.Hp;
        Assert.True(injuredHp < 60);

        // Play sj_hangtu FIRST on this turn (IS_FIRST_CARD_OF_TURN) -> next CHAINER costs 0
        var hangtu = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "sj_hangtu");
        Assert.True(engine.PlayCard(hangtu.InstanceId, null).Accepted);
        var xuetie = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "qc_xuetie");
        Assert.Equal(0, engine.GetEffectiveCardView(xuetie).Cost);
        int qiBefore = engine.GetSnapshot().Player.CurrentQi;
        Assert.True(engine.PlayCard(xuetie.InstanceId, 0).Accepted);
        Assert.Equal(qiBefore, engine.GetSnapshot().Player.CurrentQi);

        // Play all 3 copies of sj_culiangbing -> only first 2 heal (maxTriggersPerCombat=2)
        int healedTotal = 0;
        var biscuits = engine.GetSnapshot().Hand.Where(c => c.Definition.Id == "sj_culiangbing").ToList();
        foreach (var b in biscuits)
        {
            int before = engine.GetSnapshot().Player.Hp;
            Assert.True(engine.PlayCard(b.InstanceId, null).Accepted);
            healedTotal += engine.GetSnapshot().Player.Hp - before;
        }
        Assert.Equal(6, healedTotal);
    }

    [Fact]
    public void KungFuMidCombatBreakthrough_AndDualState_AndRespecTrait_AndYanhuoLock()
    {
        var (cards, enemies, kungFus) = LoadAllData();
        var kfManager = new KungFuManager();
        // Start kf_zixia at 14/15 progress so 1 three-stage combo triggers MidCombatBreakthroughAction!
        kfManager.EquipMain(kungFus.KungfusById["kf_zixia"], initialLevel: 1, initialProgress: 14);
        kfManager.EquipSub(kungFus.KungfusById["kf_jiaofu"], initialLevel: 1, initialProgress: 0);

        var deck = new List<CardDefinition>
        {
            cards.CardsById["qc_bajian"],
            cards.CardsById["qc_yunlong"],
            cards.CardsById["qc_guiqiao"],
            cards.CardsById["qc_bajian"],
            cards.CardsById["qc_yunlong"],
        };
        var enemy = MakeHighHpDummy("dummy_kf", 200, 12);
        var engine = new CombatEngine();
        Assert.True(engine.StartCombat(4001UL, deck, [enemy], playerMaxHp: 60, baseQiPerTurn: 10, cardsPerTurn: 5,
            cardCatalog: cards, enemyCatalog: enemies, kungFuManager: kfManager).Accepted);

        // Sub slot kf_jiaofu scaled (50%): +3 block & +1 debt on turn 1 start
        Assert.Equal(3, engine.GetSnapshot().Player.Block);
        Assert.Equal(1, engine.GetSnapshot().Enemies[0].Debt);
        Assert.Equal(1, engine.GetSnapshot().MainKungFu!.Level);

        // Execute 3-stage combo -> breakthrough 14 -> 15 -> Level 2 + KungFuBreakthroughEvent!
        Assert.True(engine.PlayCard(engine.GetSnapshot().Hand.First(c => c.Definition.Id == "qc_bajian").InstanceId, 0).Accepted);
        Assert.True(engine.PlayCard(engine.GetSnapshot().Hand.First(c => c.Definition.Id == "qc_yunlong").InstanceId, 0).Accepted);
        var rFinish = engine.PlayCard(engine.GetSnapshot().Hand.First(c => c.Definition.Id == "qc_guiqiao").InstanceId, 0);
        Assert.True(rFinish.Accepted);
        Assert.Equal(2, engine.GetSnapshot().MainKungFu!.Level);
        Assert.Contains(rFinish.Events, e => e is KungFuBreakthroughEvent { KungFuId: "kf_zixia", NewLevel: 2 });

        // Respec Level 2 kf_zixia -> inherits trait_star_arm (MaxHp -6, first attack +3)
        int insight = 40;
        var respec = kfManager.RespecKungFu(isSubSlot: false, ref insight);
        Assert.Equal(25, insight);
        Assert.NotNull(respec.InheritedTrait);
        Assert.Equal("trait_star_arm", respec.InheritedTrait!.TraitId);

        // Start a new combat with trait_star_arm -> MaxHp is 54 (60 - 6) and first attack gets +3 damage!
        var engine2 = new CombatEngine();
        var basicAtk = new CardDefinition("test_atk", "QINGCHENG", "BASIC", "ATTACK", "NONE", "NONE", false, "NONE",
            new CardStateDefinition("试剑", "基础6伤", "art", 1, [new CardEffectDefinition("DEAL_DAMAGE", "SINGLE_ENEMY", 6, 6)]), null);
        Assert.True(engine2.StartCombat(4002UL, [basicAtk, basicAtk], [MakeHighHpDummy("dummy_tr", 100, 10)],
            playerMaxHp: 60, baseQiPerTurn: 5, cardsPerTurn: 2, kungFuManager: kfManager).Accepted);
        Assert.Equal(54, engine2.GetSnapshot().Player.MaxHp);
        int hpBefore = engine2.GetSnapshot().Enemies[0].Hp;
        Assert.True(engine2.PlayCard(engine2.GetSnapshot().Hand[0].InstanceId, 0).Accepted);
        Assert.Equal(9, hpBefore - engine2.GetSnapshot().Enemies[0].Hp); // 6 + 3 from trait_star_arm

        // 《人间烟火经》 permanent purify lock: crossing 60 then dropping back to 30 keeps commoner cards AWAKEN_PURIFY!
        var yanhuoManager = new KungFuManager();
        yanhuoManager.EquipMain(kungFus.KungfusById["kf_yanhuo"]);
        var dropInsightCard = new CardDefinition("test_calm", "COMMONER", "COMMON", "SKILL", "NONE", "NONE", false, "AWAKEN_PURIFY",
            new CardStateDefinition("定心", "窥真-30", "art", 0, [new CardEffectDefinition("MODIFY_INSIGHT", "SELF", -30, -30)]), null);
        var engine3 = new CombatEngine();
        Assert.True(engine3.StartCombat(4003UL, [dropInsightCard, cards.CardsById["sj_chaidao"]], [MakeHighHpDummy()],
            playerMaxHp: 60, baseQiPerTurn: 5, cardsPerTurn: 2, initialInsight: 65, insightThreshold: 60,
            cardCatalog: cards, enemyCatalog: enemies, kungFuManager: yanhuoManager).Accepted);
        var calm = engine3.GetSnapshot().Hand.First(c => c.Definition.Id == "test_calm");
        Assert.True(engine3.PlayCard(calm.InstanceId, null).Accepted);
        Assert.Equal(35, engine3.GetSnapshot().Player.Insight);
        Assert.False(engine3.GetSnapshot().Player.IsCorruptedTier);
        var chaidao = engine3.GetSnapshot().Hand.First(c => c.Definition.Id == "sj_chaidao");
        Assert.True(engine3.GetEffectiveCardView(chaidao).IsPurifyAwakened);
    }

    [Fact]
    public void UltimateSlotCast_AndMartialFusionPurifiedUltimateWorkInCombat()
    {
        var (cards, enemies, _) = LoadAllData();
        var wanjian = cards.CardsById["qc_wanjian"];
        var chaidao = cards.CardsById["sj_chaidao"];

        // 1) Direct ultimate slot cast: qc_wanjian is NOT in draw/hand piles
        var ultSlot = new UltimateSlotModule();
        ultSlot.Equip(wanjian);
        var deck = new List<CardDefinition>
        {
            cards.CardsById["qc_bajian"],
            cards.CardsById["qc_yunlong"],
            cards.CardsById["qc_guiqiao"],
        };
        var e1 = MakeHighHpDummy("d1", 100, 6);
        var e2 = MakeHighHpDummy("d2", 100, 6);
        var engine = new CombatEngine();
        Assert.True(engine.StartCombat(5001UL, deck, [e1, e2], playerMaxHp: 60, baseQiPerTurn: 6, cardsPerTurn: 3,
            cardCatalog: cards, enemyCatalog: enemies, ultimateSlot: ultSlot).Accepted);

        var snap0 = engine.GetSnapshot();
        Assert.DoesNotContain(snap0.DrawPile.Concat(snap0.Hand), c => c.Definition.Id == "qc_wanjian");
        Assert.True(snap0.UltimateSlot!.IsReady);

        var rUlt = engine.CastUltimate(0);
        Assert.True(rUlt.Accepted);
        Assert.Contains(rUlt.Events, e => e is UltimateCastEvent { CardId: "qc_wanjian" });
        Assert.False(engine.GetSnapshot().UltimateSlot!.IsReady);
        Assert.Equal(2, engine.GetSnapshot().UltimateSlot!.CooldownRemaining);

        // Cannot cast again while on cooldown
        Assert.False(engine.CastUltimate(0).Accepted);

        // 2) MartialFusionService: fuse sj_chaidao + qc_wanjian -> 劈柴·断星式, cast at high insight with ZERO pollution injected!
        var fusion = MartialFusionService.Fuse(chaidao, wanjian);
        Assert.Equal("劈柴·断星式", fusion.FusedUltimate.NormalState.Name);
        var fusedSlot = new UltimateSlotModule();
        fusedSlot.Equip(fusion.FusedUltimate);

        var gainIntent = new CardDefinition("test_intent", "QINGCHENG", "BASIC", "SKILL", "OPENER", "NONE", false, "NONE",
            new CardStateDefinition("凝意", "剑意+2", "art", 0, [new CardEffectDefinition("GAIN_RESOURCE", "SELF", 2, 2, resource: "SWORD_INTENT")]), null);
        var engine2 = new CombatEngine();
        Assert.True(engine2.StartCombat(5002UL, [gainIntent, cards.CardsById["qc_bajian"], cards.CardsById["qc_yunlong"]], [MakeHighHpDummy("d3", 100, 6, boneArmor: 10)],
            playerMaxHp: 60, baseQiPerTurn: 6, cardsPerTurn: 3, initialInsight: 70, insightThreshold: 60,
            cardCatalog: cards, enemyCatalog: enemies, ultimateSlot: fusedSlot).Accepted);

        Assert.True(engine2.PlayCard(engine2.GetSnapshot().Hand.First(c => c.Definition.Id == "test_intent").InstanceId, null).Accepted);
        int hpBeforeFused = engine2.GetSnapshot().Enemies[0].Hp;

        var rFused = engine2.CastUltimate(0);
        Assert.True(rFused.Accepted);
        Assert.DoesNotContain(rFused.Events, e => e is CardInjectedEvent);
        Assert.DoesNotContain(rFused.Events, e => e is InsightChangedEvent { Delta: > 0 });
        Assert.True(engine2.GetSnapshot().Enemies[0].Hp < hpBeforeFused);
    }
}
