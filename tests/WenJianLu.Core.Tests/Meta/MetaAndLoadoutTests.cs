using WenJianLu.Core.Data;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Run;
using Xunit;

namespace WenJianLu.Core.Tests.Meta;

public sealed class MetaAndLoadoutTests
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
    public void MeridianService_EnforcesPrerequisitesAndDeductsCombatInsight()
    {
        var meta = new MetaSaveData();
        meta.Currencies.CombatInsight = 500;

        // Cannot unlock 02_chong before 01_ren
        Assert.False(MeridianService.TryUnlockNextTier(meta, MeridianService.IdChong, out string? err));
        Assert.NotNull(err);
        Assert.Equal(500, meta.Currencies.CombatInsight);

        // Unlock 01_ren Tier 1..3
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdRen, out _));
        Assert.Equal(1, meta.GetMeridianTier(MeridianService.IdRen));
        Assert.Equal(470, meta.Currencies.CombatInsight);

        // Now 02_chong Tier 1 is allowed
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdChong, out _));
        Assert.Equal(1, meta.GetMeridianTier(MeridianService.IdChong));
        Assert.Equal(420, meta.Currencies.CombatInsight);
    }

    [Fact]
    public void MeridianService_ComputesMeridians1To4Modifiers_AndRevealsSigilOn7And8()
    {
        var meta = new MetaSaveData();
        meta.Currencies.CombatInsight = 10_000;

        foreach (var meridian in MeridianService.AllMeridians.Take(4))
        {
            for (int t = 0; t < 3; t++)
            {
                Assert.True(MeridianService.TryUnlockNextTier(meta, meridian.Id, out string? err), err);
            }
        }

        var mods = MeridianService.ComputeRunModifiers(meta);
        Assert.Equal(78, mods.BaseMaxHp);
        Assert.Equal(2, mods.PostCombatHeal);
        Assert.Equal(40, mods.InnHealPercent);
        Assert.True(mods.SubKungFuSlotUnlocked);
        Assert.Equal(20, mods.BreakthroughThresholdReductionPercent);
        Assert.Equal(2, mods.MaxRespecTraits);
        Assert.True(mods.UltimateSlotUnlocked);
        Assert.True(mods.UltimateStartReady);
        Assert.True(mods.StealTwoOfOneUnlocked);
        Assert.Equal(30, mods.StartingSilverBonus);
        Assert.Equal(3, mods.PotionSlots);
        Assert.Equal(15, mods.MarketDiscountPercent);
        Assert.Equal(1, mods.FreeMarketRefreshCount);
        Assert.True(mods.InnMartialFusionUnlocked);
        Assert.False(meta.SigilReveal.CopperFigureCracked);
        Assert.False(meta.SigilReveal.OldGodSigilRevealed);

        // Unlock 05..07 (Tier 1 each) -> CopperFigureCracked = true
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYangQiao, out _));
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYinQiao, out _));
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYangWei, out _));
        Assert.True(meta.SigilReveal.CopperFigureCracked);
        Assert.False(meta.SigilReveal.OldGodSigilRevealed);

        // Unlock 08_yinwei Tier 1..3 -> OldGodSigilRevealed = true, and max budget reaches 12 when 05 is T3 + 08 is T3
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYinWei, out _));
        Assert.True(meta.SigilReveal.OldGodSigilRevealed);

        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYangQiao, out _));
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYangQiao, out _));
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYinWei, out _));
        Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdYinWei, out _));
        Assert.Equal(12, MeridianService.ComputeMaxLoadoutBudget(meta));
    }

    [Fact]
    public void TempleSettlement_AwardsCurrencies_HighInsightBonus_AndRecordsSeenCodex()
    {
        var (_, merged, qc, sj, enemies, kungFus, encounters) = LoadAll();
        var run = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        run.StartNewRun(202605UL, "QINGCHENG", initialInsight: 65);
        string firstNode = run.GetSelectableNodeIds()[0];
        run.SelectMapNode(firstNode);
        if (run.State.Phase == RunPhase.InCombat)
        {
            run.RunAutomatedBotCombat();
        }

        var meta = new MetaSaveData();
        var report = TempleSettlementService.SettleRun(meta, run.State);

        Assert.True(report.CombatInsightGained > 0);
        Assert.True(report.MartialScrollsGained > 0);
        Assert.True(report.HighInsightBonusScrolls > 0);
        Assert.Equal(report.CombatInsightGained, meta.Currencies.CombatInsight);
        Assert.Equal(report.MartialScrollsGained, meta.Currencies.MartialScrolls);
        Assert.Contains("qc_bajian", meta.Codex.SeenCardIds);
        Assert.Contains("kf_zixia", meta.Codex.SeenKungFuIds);
        Assert.Equal(1, meta.NarrativeFlags.CompletedRuns);
    }

    [Fact]
    public void LibraryLoadout_EnforcesTwoStepUnlock_ForbidsUltimateAndLegendary_AndValidates12PointBudget()
    {
        var (starter, merged, _, _, _, kungFus, _) = LoadAll();
        var meta = new MetaSaveData();
        meta.Currencies.MartialScrolls = 200;

        // 1. Unseen card cannot be unlocked
        Assert.False(LibraryLoadoutService.TryUnlockCard(meta, merged, "qc_bajian", out _));

        // 2. Ultimate card & Legendary kungfu strictly forbidden even if seen
        meta.Codex.SeenCardIds.Add("qc_wanjian");
        meta.Codex.SeenKungFuIds.Add("kf_wangqing");
        Assert.False(LibraryLoadoutService.TryUnlockCard(meta, merged, "qc_wanjian", out _));
        Assert.False(LibraryLoadoutService.TryUnlockKungFu(meta, kungFus, "kf_wangqing", out _));

        // 3. Mark seen & unlock valid cards, kungfu, and token
        meta.Codex.SeenCardIds.Add("qc_bajian");
        meta.Codex.SeenCardIds.Add("qc_songfeng");
        meta.Codex.SeenCardIds.Add("qc_xuetie");
        meta.Codex.SeenKungFuIds.Add("kf_zixia");
        meta.Codex.SeenKungFuIds.Add("kf_songtao");

        Assert.True(LibraryLoadoutService.TryUnlockCard(meta, merged, "qc_bajian", out _));
        Assert.True(LibraryLoadoutService.TryUnlockCard(meta, merged, "qc_songfeng", out _));
        Assert.True(LibraryLoadoutService.TryUnlockCard(meta, merged, "qc_xuetie", out _));
        Assert.True(LibraryLoadoutService.TryUnlockKungFu(meta, kungFus, "kf_zixia", out _));
        Assert.True(LibraryLoadoutService.TryUnlockKungFu(meta, kungFus, "kf_songtao", out _));
        Assert.True(LibraryLoadoutService.TryUnlockToken(meta, LibraryLoadoutService.TokenQingChengTassel, out _));

        // Valid 12-point loadout: Epic KungFu (6) + 2 Common cards (4) + Origin Token (2) = 12
        var validConfig = new ActiveLoadoutConfig
        {
            EquippedKungFuId = "kf_zixia",
            ReplacedCardIds = ["qc_bajian", "qc_songfeng"],
            OriginTokenId = LibraryLoadoutService.TokenQingChengTassel,
        };

        var validRes = LibraryLoadoutService.ValidateLoadout(meta, validConfig, merged, kungFus, budgetOverride: 12);
        Assert.True(validRes.IsValid, validRes.Error);
        Assert.Equal(12, validRes.UsedPoints);

        var built = LibraryLoadoutService.BuildStartingLoadout(meta, validConfig, starter, merged, kungFus, budgetOverride: 12);
        Assert.Equal(10, built.StartingDeck.Count);
        Assert.Equal("qc_bajian", built.StartingDeck[0].Id);
        Assert.Equal("qc_songfeng", built.StartingDeck[1].Id);
        Assert.Equal("kf_zixia", built.MainKungFu.Id);
        Assert.Equal(LibraryLoadoutService.TokenQingChengTassel, built.OriginTokenId);

        // Over-budget (12 + 3 remove = 15 > 12) rejected
        var overBudget = new ActiveLoadoutConfig
        {
            EquippedKungFuId = "kf_zixia",
            ReplacedCardIds = ["qc_bajian", "qc_songfeng"],
            OriginTokenId = LibraryLoadoutService.TokenQingChengTassel,
            RemovedBaseSlotIndex = 0,
        };
        var overRes = LibraryLoadoutService.ValidateLoadout(meta, overBudget, merged, kungFus, budgetOverride: 12);
        Assert.False(overRes.IsValid);
        Assert.Equal(15, overRes.UsedPoints);

        // Exceeding common card quota (4 > 3) rejected
        var tooManyCommon = new ActiveLoadoutConfig
        {
            ReplacedCardIds = ["qc_bajian", "qc_bajian", "qc_songfeng", "qc_xuetie"],
        };
        Assert.False(LibraryLoadoutService.ValidateLoadout(meta, tooManyCommon, merged, kungFus, budgetOverride: 12).IsValid);

        // Valid removal shrinks deck from 10 -> 9
        var withRemoval = new ActiveLoadoutConfig
        {
            EquippedKungFuId = "kf_songtao", // 3
            ReplacedCardIds = ["qc_bajian"], // 2
            RemovedBaseSlotIndex = 4, // 3 (total 8 <= 12)
        };
        var builtRemoved = LibraryLoadoutService.BuildStartingLoadout(meta, withRemoval, starter, merged, kungFus, budgetOverride: 12);
        Assert.Equal(9, builtRemoved.StartingDeck.Count);
        Assert.Equal(8, builtRemoved.UsedPoints);
    }
}
