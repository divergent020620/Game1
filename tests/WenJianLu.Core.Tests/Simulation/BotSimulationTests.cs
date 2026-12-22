using WenJianLu.Core.Data;
using WenJianLu.Core.Simulation;
using Xunit;

namespace WenJianLu.Core.Tests.Simulation;

public sealed class BotSimulationTests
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

    [Fact]
    public void ThousandRunDualArchetypeSuite_ZeroCrashesZeroLoops_AndDeterministicHash()
    {
        string dir = DataDir();
        var sprint2 = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_sprint2.json"));
        var qc = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_qingcheng.json"));
        var sj = JsonDataLoader.LoadCardsFromFile(Path.Combine(dir, "cards_commoner.json"));
        var merged = JsonDataLoader.MergeCardCatalogs(sprint2, qc, sj);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dir, "enemies_sprint2.json"));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dir, "kungfu.json"));

        var run1 = CombatBotRunner.RunSuite(202603UL, 1000, merged, qc, sj, enemies, kungFus);
        var run2 = CombatBotRunner.RunSuite(202603UL, 1000, merged, qc, sj, enemies, kungFus);

        Assert.Equal(1000, run1.TotalRuns);
        Assert.Equal(0, run1.TotalCrashes);
        Assert.Equal(0, run1.TotalInfiniteLoops);
        Assert.Equal(4, run1.Builds.Count);
        Assert.Equal(1000, run1.Builds.Sum(b => b.Runs));
        Assert.Equal(run1.SuiteSummaryHash, run2.SuiteSummaryHash);
        Assert.False(string.IsNullOrWhiteSpace(run1.SuiteSummaryHash));
    }
}
