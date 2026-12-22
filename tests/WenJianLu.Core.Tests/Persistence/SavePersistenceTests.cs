using WenJianLu.Core.Data;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Persistence;
using WenJianLu.Core.Run;
using Xunit;

namespace WenJianLu.Core.Tests.Persistence;

public sealed class SavePersistenceTests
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
    public void MetaSave_AtomicRoundTrip_CorruptPrimaryFallsBackToBak_AndRefusesFutureVersion()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "wenjianlu_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string metaPath = Path.Combine(tempDir, "meta_save.json");

        try
        {
            var meta1 = new MetaSaveData();
            meta1.Currencies.CombatInsight = 120;
            meta1.Currencies.MartialScrolls = 25;
            Assert.True(MeridianService.TryUnlockNextTier(meta1, MeridianService.IdRen, out _));
            MetaSaveSerializer.SaveToFile(metaPath, meta1);

            // Second save creates .bak containing meta1
            var meta2 = new MetaSaveData();
            meta2.Currencies.CombatInsight = 300;
            meta2.Currencies.MartialScrolls = 40;
            Assert.True(MeridianService.TryUnlockNextTier(meta2, MeridianService.IdRen, out _));
            Assert.True(MeridianService.TryUnlockNextTier(meta2, MeridianService.IdChong, out _));
            MetaSaveSerializer.SaveToFile(metaPath, meta2);

            Assert.True(File.Exists(metaPath));
            Assert.True(File.Exists(AtomicJsonStorage.GetBackupPath(metaPath)));

            // Normal load returns meta2
            var loaded = MetaSaveSerializer.LoadFromFile(metaPath);
            Assert.False(loaded.RecoveredFromBackup);
            Assert.Equal(1, loaded.Data.GetMeridianTier(MeridianService.IdChong));
            Assert.Equal(220, loaded.Data.Currencies.CombatInsight);

            // Corrupt primary file -> must recover from .bak (meta1)
            File.WriteAllText(metaPath, "{ \"saveVersion\": 1, \"currencies\": TRUNCATED");
            var recovered = MetaSaveSerializer.LoadFromFile(metaPath);
            Assert.True(recovered.RecoveredFromBackup);
            Assert.Equal(1, recovered.Data.GetMeridianTier(MeridianService.IdRen));
            Assert.Equal(0, recovered.Data.GetMeridianTier(MeridianService.IdChong));
            Assert.Equal(90, recovered.Data.Currencies.CombatInsight);

            // Future saveVersion = 99 must throw SaveVersionTooNewException (never swallow)
            File.WriteAllText(metaPath, "{ \"saveVersion\": 99 }");
            var ex = Assert.Throws<SaveVersionTooNewException>(() => MetaSaveSerializer.LoadFromFile(metaPath));
            Assert.Equal(99, ex.FoundVersion);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void RunState_NodeSnapshotSaveAndRestore_ProducesBitIdenticalContinuedRunHash()
    {
        var (starter, merged, qc, sj, enemies, kungFus, encounters) = LoadAll();
        string tempDir = Path.Combine(Path.GetTempPath(), "wenjianlu_run_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string runPath = Path.Combine(tempDir, "run_state.json");

        try
        {
            var meta = new MetaSaveData();
            meta.Currencies.CombatInsight = 1000;
            Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdRen, out _));
            Assert.True(MeridianService.TryUnlockNextTier(meta, MeridianService.IdRen, out _));

            // Run A: uninterrupted 4-node progression
            var runA = new RunController(merged, qc, sj, enemies, kungFus, encounters);
            runA.StartNewRunWithMeta(20260501UL, meta, starter, archetypeOverride: "QINGCHENG");
            AdvanceNodes(runA, 2);

            // Capture snapshot at node boundary after 2 nodes
            var snapshot = runA.CaptureNodeSnapshot();
            string midHashA = runA.ComputeRunHash();
            RunStateSerializer.SaveToFile(runPath, snapshot);

            // Continue Run A for 2 more nodes
            AdvanceNodes(runA, 2);
            string finalHashA = runA.ComputeRunHash();

            // Run B: fresh RunController restored from disk snapshot
            var loadedSnap = RunStateSerializer.LoadFromFile(runPath);
            Assert.False(loadedSnap.RecoveredFromBackup);

            var runB = new RunController(merged, qc, sj, enemies, kungFus, encounters);
            runB.RestoreFromSnapshot(loadedSnap.Data);
            Assert.Equal(midHashA, runB.ComputeRunHash());

            // Continue Run B for 2 more nodes -> MUST match Run A bit-for-bit
            AdvanceNodes(runB, 2);
            string finalHashB = runB.ComputeRunHash();
            Assert.Equal(finalHashA, finalHashB);

            // Also verify future saveVersion rejection on run_state.json
            File.WriteAllText(runPath, "{ \"saveVersion\": 99 }");
            Assert.Throws<SaveVersionTooNewException>(() => RunStateSerializer.LoadFromFile(runPath));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    private static void AdvanceNodes(RunController controller, int nodeSteps)
    {
        int completedNodes = 0;
        int guard = 0;
        while (completedNodes < nodeSteps && controller.State.Phase is not (RunPhase.Victory or RunPhase.Defeat) && guard++ < 40)
        {
            switch (controller.State.Phase)
            {
                case RunPhase.MapNavigation:
                    var selectable = controller.GetSelectableNodeIds();
                    if (selectable.Count == 0) return;
                    controller.SelectMapNode(selectable[0]);
                    break;
                case RunPhase.InCombat:
                    controller.RunAutomatedBotCombat();
                    if (controller.State.Phase is RunPhase.Victory or RunPhase.Defeat) completedNodes++;
                    break;
                case RunPhase.CombatReward:
                    if (controller.State.PendingRewardCards.Count > 0) controller.ChooseCardReward(0);
                    else controller.SkipCardReward();
                    completedNodes++;
                    break;
                case RunPhase.InEncounter:
                    var enc = controller.State.ActiveEncounter!;
                    var opt = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, controller.State));
                    controller.ResolveEncounterOption(opt.Id);
                    if (controller.State.Phase == RunPhase.MapNavigation) completedNodes++;
                    break;
                case RunPhase.InInn:
                    controller.InnRest();
                    controller.LeaveInn();
                    completedNodes++;
                    break;
                case RunPhase.InMarket:
                    controller.LeaveMarket();
                    completedNodes++;
                    break;
            }
        }
    }
}
