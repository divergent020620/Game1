using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Map;
using WenJianLu.Core.Rng;
using WenJianLu.Core.Run;
using Xunit;

namespace WenJianLu.Core.Tests.Encounters;

public sealed class Act1EncountersTests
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

    [Fact]
    public void Act1EncountersJson_LoadsAllSixEncountersAndDualStateTextFlipsAt60()
    {
        var catalog = EncounterDataLoader.LoadFromFile(Path.Combine(DataDir(), "encounters_act1.json"));
        Assert.Equal(6, catalog.EncountersById.Count);

        var shed = catalog.EncountersById["enc_02_collapsed_shed"];
        Assert.Equal(InkScrollMapGenerator.LaoWangHammerTag, shed.SpecialTag);

        var tea = catalog.EncountersById["enc_01_tea_stall"];
        Assert.Equal(tea.NormalText, EncounterResolver.GetEffectivePrompt(tea, 59));
        Assert.Equal(tea.CorruptedText, EncounterResolver.GetEffectivePrompt(tea, 60));
        Assert.NotEqual(tea.NormalText, tea.CorruptedText);
    }

    [Fact]
    public void EncounterOptions_GateByInsightAndMutateRunStateAccurately()
    {
        string dir = DataDir();
        var merged = JsonDataLoader.MergeCardCatalogs(
            JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_sprint2.json")),
            JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_qingcheng.json")),
            JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_commoner.json")));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dir, "kungfu.json"));
        var encounters = EncounterDataLoader.LoadFromFile(Path.Combine(dir, "encounters_act1.json"));

        var rng = new RngContext(500UL);
        var map = InkScrollMapGenerator.GenerateAct1(rng.MapRng, 500UL);
        var kf = new KungFuManager();
        kf.EquipMain(kungFus.KungfusById["kf_zixia"]);
        var state = new RunState(500UL, "QINGCHENG", 1, 70, 50, 60, map,
            [merged.CardsById["qc_bajian"]], kf, new UltimateSlotModule());

        // Low insight (50) with QingCheng deck -> Tea stall flip_table is LOCKED
        var tea = encounters.EncountersById["enc_01_tea_stall"];
        var flipOpt = tea.Options.First(o => o.Id == "flip_table");
        Assert.False(EncounterResolver.IsOptionUnlocked(flipOpt, state));

        // Cross 60 -> flip_table unlocks! Applying grants +45 silver and -4 insight.
        var stateHigh = new RunState(500UL, "QINGCHENG", 1, 70, 62, 60, map,
            [merged.CardsById["qc_bajian"]], kf, new UltimateSlotModule());
        Assert.True(EncounterResolver.IsOptionUnlocked(flipOpt, stateHigh));
        int silverBefore = stateHigh.Silver;
        EncounterResolver.ApplyOption(flipOpt, stateHigh, merged, kungFus, rng.MapRng);
        Assert.Equal(silverBefore + 45, stateHigh.Silver);
        Assert.Equal(58, stateHigh.Insight);

        // Collapsed shed -> search_clues sets LAOWANG_CLUE_1 and +4 MaxHp
        var shed = encounters.EncountersById["enc_02_collapsed_shed"];
        var searchOpt = shed.Options.First(o => o.Id == "search_clues");
        EncounterResolver.ApplyOption(searchOpt, stateHigh, merged, kungFus, rng.MapRng);
        Assert.Contains("LAOWANG_CLUE_1", stateHigh.StoryFlags);
        Assert.Equal(74, stateHigh.MaxHp);
    }
}
