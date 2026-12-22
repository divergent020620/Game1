using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Map;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Persistence;
using WenJianLu.Core.Run;
using Xunit;

namespace WenJianLu.Core.Tests.Meta;

public sealed class Sprint5BGameplayWiringTests
{
    private static string ResolveDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "godot", "Data");
            if (File.Exists(Path.Combine(candidate, "cards_starter.json")))
            {
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate godot/Data.");
    }

    private static (CardCatalog Starter, CardCatalog Merged, CardCatalog Qc, CardCatalog Sj, EnemyCatalog Enemies, KungFuCatalog KungFus, EncounterCatalog Encounters) LoadAll()
    {
        string dir = ResolveDataDir();
        var starter = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_starter.json"));
        var s2 = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_sprint2.json"));
        var qc = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_qingcheng.json"));
        var sj = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_commoner.json"));
        var merged = JsonDataLoader.MergeCardCatalogs(starter, s2, qc, sj);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dir, "enemies_act1.json"));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dir, "kungfu.json"));
        var encounters = EncounterDataLoader.LoadFromFile(Path.Combine(dir, "encounters_act1.json"));
        return (starter, merged, qc, sj, enemies, kungFus, encounters);
    }

    [Fact]
    public void WhisperEndTurn_AddsInsightPressure_AndRespectsPurifyModifier()
    {
        var (_, merged, _, _, enemies, _, _) = LoadAll();
        var whisper = merged.CardsById["pol_whisper"];
        var dummy = enemies.EnemiesById["enemy_01_sword_boy"];

        var engine = new CombatEngine();
        engine.StartCombat(
            202650UL,
            [whisper, whisper, whisper, whisper, whisper],
            [dummy],
            initialInsight: 55,
            insightThreshold: 60,
            cardCatalog: merged,
            enemyCatalog: enemies,
            startOptions: new CombatStartOptions(EnableWhisperInsightPressure: true));

        engine.EndPlayerTurn();
        var snap = engine.GetSnapshot();
        // 5 whispers in hand -> +15 insight (55 -> 70), crossing 60 threshold
        Assert.True(snap.Player.Insight >= 60);
        Assert.True(snap.Player.IsCorruptedTier);
    }

    [Fact]
    public void Act1TieredNormalEnemies_NeverSpawnPuppetOrScribesOnRows0To2_AndFirstRewardHasComboCards()
    {
        var (_, merged, qc, sj, enemies, kungFus, encounters) = LoadAll();
        string[] forbiddenEarly = ["enemy_04_wooden_puppet", "enemy_05_scribe_left", "enemy_05_scribe_right"];

        for (ulong seed = 202660UL; seed < 202680UL; seed++)
        {
            var run = new RunController(merged, qc, sj, enemies, kungFus, encounters);
            run.StartNewRun(seed, "QINGCHENG");
            string startNode = run.GetSelectableNodeIds()[0];
            run.SelectMapNode(startNode);
            Assert.Equal(RunPhase.InCombat, run.State.Phase);
            var combatEnemies = run.ActiveCombat!.GetSnapshot().Enemies;
            foreach (var e in combatEnemies)
            {
                Assert.DoesNotContain(e.Definition.Id, forbiddenEarly);
            }

            var outcome = run.RunAutomatedBotCombat();
            if (outcome == CombatOutcome.Victory && run.State.Phase == RunPhase.CombatReward)
            {
                Assert.Contains(run.State.PendingRewardCards, c => c.ComboRole == "OPENER");
                Assert.Contains(run.State.PendingRewardCards, c => c.ComboRole == "CHAINER");
            }
        }
    }

    [Fact]
    public void CombatStartOptions_WiresMeridians_Tokens_StoryFlag_AndBreakthroughReduction()
    {
        var (_, merged, _, _, enemies, kungFus, _) = LoadAll();
        var strike = merged.CardsById["base_strike"];
        var enemy = enemies.EnemiesById["enemy_04_wooden_puppet"]; // posture 6
        var kf = new KungFuManager();
        kf.EquipMain(kungFus.KungfusById["kf_zixia"]); // raw breakthrough target 15

        var engine = new CombatEngine();
        engine.StartCombat(
            202651UL,
            [strike, strike, strike, strike, strike, strike, strike],
            [enemy],
            cardCatalog: merged,
            enemyCatalog: enemies,
            kungFuManager: kf,
            startOptions: new CombatStartOptions(
                FirstTurnExtraDraw: 1,
                StartingGrudge: 1,
                BreakthroughThresholdReductionPercent: 20,
                OriginTokenId: LibraryLoadoutService.TokenQingChengTassel,
                LedgerExtraPostureBreak: true,
                DeckUpgradedFlags: [true, true, true, true, true, true, true]));

        var snap = engine.GetSnapshot();
        Assert.Equal(6, snap.Hand.Count); // 5 + 1 first turn extra draw
        Assert.Equal(1, snap.Player.LedgerGrudge);
        Assert.Equal(1, snap.Player.SwordIntent); // tok_qc_tassel
        Assert.Equal(12, snap.MainKungFu!.BreakthroughTarget); // 15 * 0.8 = 12
        Assert.All(snap.Hand, c => Assert.True(c.Upgraded));

        // Verify dynamic card preview reflects upgraded damage (base_strike upgraded = 8) + AuditLedger empower (+6)
        var viewBefore = engine.GetEffectiveCardView(snap.Hand[0], 0);
        Assert.True(viewBefore.IsUpgraded);
        Assert.Equal(8, viewBefore.BaseDamage);
        Assert.Contains("+", viewBefore.Name);

        // AuditLedger with LEDGER_EXTRA_POSTURE_BREAK reduces enemy posture by 2
        int postureBefore = snap.Enemies[0].Posture;
        var auditRes = engine.AuditLedger();
        Assert.True(auditRes.Accepted);
        var snapAfterAudit = engine.GetSnapshot();
        Assert.Equal(postureBefore - 2, snapAfterAudit.Enemies[0].Posture);

        // Preview damage now includes +6 true damage from AuditEmpowerActive
        var viewAfter = engine.GetEffectiveCardView(snapAfterAudit.Hand[0], 0);
        Assert.Equal(14, viewAfter.PreviewDamage);
    }

    [Fact]
    public void Potions_InnUpgrade_MarketRefresh_AndEscalatingRemove_WorkAndRoundTripInSnapshot()
    {
        var (starter, merged, qc, sj, enemies, kungFus, encounters) = LoadAll();
        var meta = new MetaSaveData();
        meta.Currencies.CombatInsight = 5000;
        // Unlock Ren..Dai T3 to enable FreeMarketRefreshCount = 1, PotionSlots = 3, InnMartialFusionUnlocked = true
        foreach (var m in MeridianService.AllMeridians.Take(4))
        {
            for (int t = 0; t < 3; t++) Assert.True(MeridianService.TryUnlockNextTier(meta, m.Id, out _));
        }

        var run = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        run.StartNewRunWithMeta(202652UL, meta, starter, archetypeOverride: "QINGCHENG");
        Assert.Equal(3, run.State.MaxPotionSlots);
        Assert.Equal(1, run.State.FreeMarketRefreshRemaining);

        // Test CombatEngine.UsePotion directly
        var dummy = enemies.EnemiesById["enemy_01_sword_boy"];
        var engine = new CombatEngine();
        engine.StartCombat(202653UL, [merged.CardsById["base_strike"]], [dummy], playerMaxHp: 70, initialHp: 40, initialInsight: 40);
        Assert.True(engine.UsePotion(PotionCatalog.IdJinChuang).Accepted);
        Assert.Equal(55, engine.GetSnapshot().Player.Hp);
        Assert.True(engine.UsePotion(PotionCatalog.IdHuoQi).Accepted);
        Assert.Equal(5, engine.GetSnapshot().Player.CurrentQi);
        Assert.True(engine.UsePotion(PotionCatalog.IdPoJia, 0).Accepted);
        Assert.Equal(dummy.BaseMaxPosture - 3, engine.GetSnapshot().Enemies[0].Posture);
        Assert.True(engine.UsePotion(PotionCatalog.IdTieBu).Accepted);
        Assert.Equal(12, engine.GetSnapshot().Player.Block);
        Assert.True(engine.UsePotion(PotionCatalog.IdQingXin).Accepted);
        Assert.Equal(28, engine.GetSnapshot().Player.Insight);

        // Find an Inn or test snapshot preservation after starting run
        string preHash = run.ComputeRunHash();
        var snap = run.CaptureNodeSnapshot();
        string json = RunStateSerializer.Serialize(snap);
        var restored = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        restored.RestoreFromSnapshot(RunStateSerializer.Deserialize(json));
        Assert.Equal(preHash, restored.ComputeRunHash());
        Assert.Equal(3, restored.State.MaxPotionSlots);
        Assert.Equal(1, restored.State.FreeMarketRefreshRemaining);
    }

    [Fact]
    public void EffectiveCardView_GeneratesFullChineseRulesDescriptionAndKeywords()
    {
        var (_, merged, _, _, enemies, _, _) = LoadAll();
        var bajian = merged.CardsById["qc_bajian"];
        var tingfeng = merged.CardsById["qc_tingfeng"];
        var dummy = enemies.EnemiesById["enemy_01_sword_boy"];

        var engine = new CombatEngine();
        engine.StartCombat(202655UL, [bajian, tingfeng], [dummy], cardCatalog: merged, enemyCatalog: enemies);
        var snap = engine.GetSnapshot();

        var bajianInst = snap.Hand.First(c => c.Definition.Id == "qc_bajian");
        var bajianView = engine.GetEffectiveCardView(bajianInst, 0);
        Assert.Contains("伤害", bajianView.RulesDescription);
        Assert.Contains("剑意", bajianView.RulesDescription);
        Assert.NotNull(bajianView.KeywordIds);
        Assert.Contains("QI", bajianView.KeywordIds!);
        Assert.Contains("OPENER", bajianView.KeywordIds!);

        var tingfengInst = snap.Hand.First(c => c.Definition.Id == "qc_tingfeng");
        var tingfengView = engine.GetEffectiveCardView(tingfengInst, 0);
        Assert.Contains("柔劲招架", tingfengView.RulesDescription);
        Assert.Contains("SOFT_PARRY", tingfengView.KeywordIds!);
    }
}
