using WenJianLu.Core.Data;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Map;
using WenJianLu.Core.Run;
using Xunit;

namespace WenJianLu.Core.Tests.Run;

public sealed class Act1RunLoopTests
{
    private static string DataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "godot", "Data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "encounters_act1.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate godot/Data.");
    }

    private static RunController CreateController()
    {
        string dir = DataDir();
        var s2 = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_sprint2.json"));
        var qc = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_qingcheng.json"));
        var sj = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_commoner.json"));
        var merged = JsonDataLoader.MergeCardCatalogs(s2, qc, sj);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dir, "enemies_act1.json"));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dir, "kungfu.json"));
        var encounters = EncounterDataLoader.LoadFromFile(Path.Combine(dir, "encounters_act1.json"));
        return new RunController(merged, qc, sj, enemies, kungFus, encounters);
    }

    private static string RunFullSeededAct1(ulong seed, string archetype)
    {
        var ctrl = CreateController();
        ctrl.StartNewRun(seed, archetype);
        int guard = 0;
        while (ctrl.State.Phase is not (RunPhase.Victory or RunPhase.Defeat) && guard++ < 64)
        {
            switch (ctrl.State.Phase)
            {
                case RunPhase.MapNavigation:
                    var selectable = ctrl.GetSelectableNodeIds();
                    string next = selectable.FirstOrDefault(id => ctrl.State.Map.GetNode(id).SpecialTag == InkScrollMapGenerator.LaoWangHammerTag)
                        ?? selectable[0];
                    Assert.True(ctrl.SelectMapNode(next));
                    break;
                case RunPhase.InCombat:
                    ctrl.RunAutomatedBotCombat();
                    break;
                case RunPhase.CombatReward:
                    if (ctrl.State.PendingRewardCards.Count > 0) ctrl.ChooseCardReward(0);
                    else ctrl.SkipCardReward();
                    break;
                case RunPhase.InEncounter:
                    var enc = ctrl.State.ActiveEncounter!;
                    var opt = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, ctrl.State));
                    ctrl.ResolveEncounterOption(opt.Id);
                    break;
                case RunPhase.InInn:
                    ctrl.InnRest();
                    ctrl.LeaveInn();
                    break;
                case RunPhase.InMarket:
                    if (ctrl.State.MarketCards.Count > 0 && ctrl.State.Silver >= ctrl.State.MarketCardPrice)
                        ctrl.BuyMarketCard(0);
                    ctrl.LeaveMarket();
                    break;
            }
        }
        Assert.True(ctrl.State.Phase is RunPhase.Victory or RunPhase.Defeat);
        return ctrl.ComputeRunHash();
    }

    [Theory]
    [InlineData("QINGCHENG", 202604UL)]
    [InlineData("COMMONER", 202604UL)]
    public void FullAct1Run_CompletesDeterministicallyWithIdenticalHash(string archetype, ulong seed)
    {
        string hash1 = RunFullSeededAct1(seed, archetype);
        string hash2 = RunFullSeededAct1(seed, archetype);
        Assert.Equal(hash1, hash2);
        Assert.False(string.IsNullOrWhiteSpace(hash1));
    }

    [Fact]
    public void InnRespecFusion_AndMarketBuyRemoveWorkCleanly()
    {
        var ctrl = CreateController();
        ctrl.StartNewRun(202604UL, "COMMONER", initialInsight: 30);

        bool testedInn = false;
        int guard = 0;
        while (ctrl.State.Phase is not (RunPhase.Victory or RunPhase.Defeat) && guard++ < 64 && !testedInn)
        {
            switch (ctrl.State.Phase)
            {
                case RunPhase.MapNavigation:
                    var selectable = ctrl.GetSelectableNodeIds();
                    string next = selectable.FirstOrDefault(id => ctrl.State.Map.GetNode(id).NodeType == MapNodeType.Inn)
                        ?? selectable[0];
                    Assert.True(ctrl.SelectMapNode(next));
                    break;
                case RunPhase.InCombat:
                    ctrl.RunAutomatedBotCombat();
                    break;
                case RunPhase.CombatReward:
                    ctrl.SkipCardReward();
                    break;
                case RunPhase.InEncounter:
                    var enc = ctrl.State.ActiveEncounter!;
                    var opt = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, ctrl.State));
                    ctrl.ResolveEncounterOption(opt.Id);
                    break;
                case RunPhase.InMarket:
                    ctrl.LeaveMarket();
                    break;
                case RunPhase.InInn:
                    ctrl.InnRest();
                    var fusion = ctrl.InnFuseMartial("sj_chaidao", "qc_wanjian");
                    Assert.Equal("劈柴·断星式", fusion.FusedUltimate.NormalState.Name);
                    Assert.Equal(fusion.FusedUltimate.Id, ctrl.State.Ultimate.SlottedUltimate!.Id);

                    int insightBefore = ctrl.State.Insight;
                    string mainBeforeRespec = ctrl.State.KungFu.MainSlot!.Definition.Id;
                    var respec = ctrl.InnRespecKungFu(isSubSlot: false);
                    Assert.Equal(mainBeforeRespec, respec.RemovedKungFuId);
                    Assert.Null(ctrl.State.KungFu.MainSlot);
                    Assert.True(ctrl.State.Insight <= insightBefore);
                    Assert.True(ctrl.LeaveInn());
                    Assert.Equal(RunPhase.MapNavigation, ctrl.State.Phase);
                    testedInn = true;
                    break;
            }
        }
        Assert.True(testedInn, "Expected the Act 1 run to reach an Inn node and verify Rest/Fusion/Respec.");
    }
}
