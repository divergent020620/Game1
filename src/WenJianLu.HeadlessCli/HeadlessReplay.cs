using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Map;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Persistence;
using WenJianLu.Core.Run;
using WenJianLu.Core.Simulation;

namespace WenJianLu.HeadlessCli;

/// <summary>Runs a seeded, fully deterministic starter-deck combat against the dummy enemy and prints its trace.</summary>
internal static class HeadlessReplay
{
    public const string DummyEnemyId = "dummy_qingcheng_puppet";
    private const int PlayerMaxHp = 60;
    private const int BaseQiPerTurn = 3;
    private const int CardsPerTurn = 5;

    // Defensive bound so a future data change adding a looping 0-cost draw card cannot hang the replay.
    private const int MaxCardPlaysPerTurn = 64;

    public static int Run(CliOptions options, string dataDirectory)
        => options.Scenario switch
        {
            CliScenario.Sprint2 => RunSprint2(options, dataDirectory),
            CliScenario.Sprint3Bot => RunSprint3Bot(options, dataDirectory),
            CliScenario.Sprint4Run => RunSprint4Run(options, dataDirectory),
            CliScenario.Sprint5Meta => RunSprint5Meta(options, dataDirectory),
            CliScenario.Sprint5BBalance => RunSprint5BBalance(options, dataDirectory),
            _ => RunSprint1(options, dataDirectory),
        };

    private static int RunSprint5BBalance(CliOptions options, string dataDirectory)
    {
        var starter = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.CardsFileName));
        var sprint2 = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Sprint2CardsFileName));
        var qc = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.QingChengCardsFileName));
        var sj = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.CommonerCardsFileName));
        var merged = JsonDataLoader.MergeCardCatalogs(starter, sprint2, qc, sj);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Act1EnemiesFileName));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.KungFuFileName));
        var encounters = EncounterDataLoader.LoadFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Act1EncountersFileName));

        int perArchetype = Math.Max(1, options.Runs);
        Console.WriteLine($"[Config] scenario=sprint5b-balance seed={options.Seed} runsPerArchetype={perArchetype}");

        int crashes = 0;
        foreach (string arch in new[] { "QINGCHENG", "COMMONER" })
        {
            int wins = 0;
            int totalNodes = 0;
            int totalInsight = 0;
            int reached60 = 0;
            for (int i = 0; i < perArchetype; i++)
            {
                try
                {
                    var run = new RunController(merged, qc, sj, enemies, kungFus, encounters);
                    run.StartNewRun(options.Seed + (ulong)i, arch, initialInsight: 0);
                    int guard = 0;
                    while (run.State.Phase is not (RunPhase.Victory or RunPhase.Defeat) && guard++ < 80)
                    {
                        switch (run.State.Phase)
                        {
                            case RunPhase.MapNavigation:
                                var sel = run.GetSelectableNodeIds();
                                if (sel.Count == 0) break;
                                run.SelectMapNode(sel[0]);
                                break;
                            case RunPhase.InCombat:
                                run.RunAutomatedBotCombat();
                                break;
                            case RunPhase.CombatReward:
                                run.ClaimRewardSilver();
                                run.ClaimRewardPotion();
                                if (run.State.Deck.Count < 17 && run.State.PendingRewardCards.Count > 0)
                                    run.ChooseCardReward(0);
                                else
                                    run.SkipCardReward();
                                break;
                            case RunPhase.InEncounter:
                                var enc = run.State.ActiveEncounter!;
                                var opt = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, run.State));
                                run.ResolveEncounterOption(opt.Id);
                                break;
                            case RunPhase.InInn:
                                if (run.State.CurrentHp < run.State.MaxHp * 70 / 100) run.InnRest();
                                else run.InnUpgradeCard(0);
                                run.LeaveInn();
                                break;
                            case RunPhase.InMarket:
                                run.LeaveMarket();
                                break;
                        }
                    }

                    if (run.State.Phase == RunPhase.Victory) wins++;
                    totalNodes += run.State.VisitedNodeIds.Count;
                    totalInsight += run.State.Insight;
                    if (run.State.Insight >= 60) reached60++;
                }
                catch
                {
                    crashes++;
                }
            }

            Console.WriteLine($"  [{arch,-9}] runs={perArchetype} wins={wins} ({wins * 100.0 / perArchetype:F1}%) avgNodes={totalNodes / (double)perArchetype:F1} avgInsight={totalInsight / (double)perArchetype:F1} insight>=60={reached60}/{perArchetype}");
        }

        Console.WriteLine($"Crashes: {crashes}");
        return crashes == 0 ? 0 : 1;
    }

    private static int RunSprint5Meta(CliOptions options, string dataDirectory)
    {
        var starter = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.CardsFileName));
        var sprint2 = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Sprint2CardsFileName));
        var qc = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.QingChengCardsFileName));
        var sj = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.CommonerCardsFileName));
        var merged = JsonDataLoader.MergeCardCatalogs(starter, sprint2, qc, sj);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Act1EnemiesFileName));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.KungFuFileName));
        var encounters = EncounterDataLoader.LoadFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Act1EncountersFileName));

        string tempDir = Path.Combine(Path.GetTempPath(), "wenjianlu_cli_s5_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string metaPath = Path.Combine(tempDir, "meta_save.json");
        string runPath = Path.Combine(tempDir, "run_state.json");

        try
        {
            Console.WriteLine($"[Config] scenario=sprint5-meta seed={options.Seed} dataDir={dataDirectory}");

            // 1. Complete a quick Act 1 run and settle in the Temple
            var run1 = new RunController(merged, qc, sj, enemies, kungFus, encounters);
            run1.StartNewRun(options.Seed, "QINGCHENG", initialInsight: 65);
            AdvanceRunNodes(run1, 3);
            var meta = new MetaSaveData();
            var settlement = TempleSettlementService.SettleRun(meta, run1.State);
            Console.WriteLine($"[Settlement] Insight+={settlement.CombatInsightGained} Scrolls+={settlement.MartialScrollsGained} (HighInsightBonus={settlement.HighInsightBonusScrolls}) SeenCards={meta.Codex.SeenCardIds.Count} SeenKungFus={meta.Codex.SeenKungFuIds.Count}");

            // 2. Unlock Meridians 1..2 + unlock seen cards/kungfu + configure loadout
            meta.Currencies.CombatInsight += 400;
            meta.Currencies.MartialScrolls += 60;
            MeridianService.TryUnlockNextTier(meta, MeridianService.IdRen, out _);
            MeridianService.TryUnlockNextTier(meta, MeridianService.IdRen, out _);
            MeridianService.TryUnlockNextTier(meta, MeridianService.IdChong, out _);
            LibraryLoadoutService.TryUnlockCard(meta, merged, "qc_bajian", out _);
            LibraryLoadoutService.TryUnlockKungFu(meta, kungFus, "kf_zixia", out _);
            LibraryLoadoutService.TryUnlockToken(meta, LibraryLoadoutService.TokenQingChengTassel, out _);

            meta.ActiveLoadout = new ActiveLoadoutConfig
            {
                EquippedKungFuId = "kf_zixia",
                ReplacedCardIds = ["qc_bajian"],
                OriginTokenId = LibraryLoadoutService.TokenQingChengTassel,
            };

            // 3. Atomic save + reload meta_save.json
            MetaSaveSerializer.SaveToFile(metaPath, meta);
            var reloadedMeta = MetaSaveSerializer.LoadFromFile(metaPath).Data;
            Console.WriteLine($"[MetaSave] Ren=T{reloadedMeta.GetMeridianTier(MeridianService.IdRen)} Chong=T{reloadedMeta.GetMeridianTier(MeridianService.IdChong)} Insight={reloadedMeta.Currencies.CombatInsight} Scrolls={reloadedMeta.Currencies.MartialScrolls}");

            // 4. Start Run 2 with Meta loadout, save node snapshot mid-run, restore & verify identical hash
            var run2 = new RunController(merged, qc, sj, enemies, kungFus, encounters);
            var built = run2.StartNewRunWithMeta(options.Seed + 1, reloadedMeta, starter, budgetOverride: 12);
            Console.WriteLine($"[Loadout] Deck={built.StartingDeck.Count} MainKungFu={built.MainKungFu.Id} Token={built.OriginTokenId} Points={built.UsedPoints}/{built.MaxPoints} MaxHp={run2.State.MaxHp}");

            AdvanceRunNodes(run2, 1);
            var snapshot = run2.CaptureNodeSnapshot();
            string preHash = run2.ComputeRunHash();
            RunStateSerializer.SaveToFile(runPath, snapshot);
            AdvanceRunNodes(run2, 2);
            string uninterruptedHash = run2.ComputeRunHash();

            var restored = new RunController(merged, qc, sj, enemies, kungFus, encounters);
            restored.RestoreFromSnapshot(RunStateSerializer.LoadFromFile(runPath).Data);
            string postRestoreHash = restored.ComputeRunHash();
            AdvanceRunNodes(restored, 2);
            string continuedHash = restored.ComputeRunHash();

            bool hashMatch = string.Equals(preHash, postRestoreHash, StringComparison.Ordinal)
                && string.Equals(uninterruptedHash, continuedHash, StringComparison.Ordinal);

            Console.WriteLine();
            Console.WriteLine("=== Sprint 5 Meta & Persistence Summary ===");
            Console.WriteLine($"SnapshotPreHash:  {preHash}");
            Console.WriteLine($"SnapshotPostHash: {postRestoreHash}");
            Console.WriteLine($"ContinuedHash:    {continuedHash}");
            Console.WriteLine($"DeterministicMatch: {hashMatch}");
            return hashMatch ? 0 : 1;
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    private static void AdvanceRunNodes(RunController controller, int nodeSteps)
    {
        int completed = 0;
        int guard = 0;
        while (completed < nodeSteps && controller.State.Phase is not (RunPhase.Victory or RunPhase.Defeat) && guard++ < 40)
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
                    if (controller.State.Phase is RunPhase.Victory or RunPhase.Defeat) completed++;
                    break;
                case RunPhase.CombatReward:
                    if (controller.State.PendingRewardCards.Count > 0) controller.ChooseCardReward(0);
                    else controller.SkipCardReward();
                    completed++;
                    break;
                case RunPhase.InEncounter:
                    var enc = controller.State.ActiveEncounter!;
                    var opt = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, controller.State));
                    controller.ResolveEncounterOption(opt.Id);
                    if (controller.State.Phase == RunPhase.MapNavigation) completed++;
                    break;
                case RunPhase.InInn:
                    controller.InnRest();
                    controller.LeaveInn();
                    completed++;
                    break;
                case RunPhase.InMarket:
                    controller.LeaveMarket();
                    completed++;
                    break;
            }
        }
    }

    private static int RunSprint4Run(CliOptions options, string dataDirectory)
    {
        var sprint2 = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Sprint2CardsFileName));
        var qc = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.QingChengCardsFileName));
        var sj = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.CommonerCardsFileName));
        var merged = JsonDataLoader.MergeCardCatalogs(sprint2, qc, sj);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Act1EnemiesFileName));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.KungFuFileName));
        var encounters = EncounterDataLoader.LoadFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Act1EncountersFileName));

        Console.WriteLine($"[Config] scenario=sprint4-run seed={options.Seed} archetype={options.Archetype} dataDir={dataDirectory}");
        var controller = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        controller.StartNewRun(options.Seed, options.Archetype);

        var map = controller.State.Map;
        Console.WriteLine($"[Map] Act={map.Act} Rows={map.RowCount} Nodes={map.Nodes.Count} Boss={map.BossId} MapHash={map.ComputeMapHash()[..16]}");

        int guard = 0;
        while (controller.State.Phase is not (RunPhase.Victory or RunPhase.Defeat) && guard++ < 64)
        {
            switch (controller.State.Phase)
            {
                case RunPhase.MapNavigation:
                    var selectable = controller.GetSelectableNodeIds();
                    if (selectable.Count == 0) break;
                    // Prefer LAOWANG_HAMMER node if immediately selectable, else first node.
                    string pick = selectable.FirstOrDefault(id => map.GetNode(id).SpecialTag == InkScrollMapGenerator.LaoWangHammerTag)
                        ?? selectable[0];
                    var node = map.GetNode(pick);
                    Console.WriteLine($"  [Move] {node.NodeId} row={node.Row} type={node.NodeType} title='{ActMap.GetNodeDisplayTitle(node, controller.State.Insight)}'");
                    controller.SelectMapNode(pick);
                    break;

                case RunPhase.InCombat:
                    var outcome = controller.RunAutomatedBotCombat();
                    Console.WriteLine($"    [Combat] outcome={outcome} HP={controller.State.CurrentHp}/{controller.State.MaxHp} Insight={controller.State.Insight}");
                    break;

                case RunPhase.CombatReward:
                    if (controller.State.PendingRewardCards.Count > 0)
                    {
                        var reward = controller.State.PendingRewardCards[0];
                        Console.WriteLine($"    [Reward] picked '{reward.NormalState.Name}' ({reward.Id}) Silver={controller.State.Silver}");
                        controller.ChooseCardReward(0);
                    }
                    else
                    {
                        controller.SkipCardReward();
                    }
                    break;

                case RunPhase.InEncounter:
                    var enc = controller.State.ActiveEncounter!;
                    var opt = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, controller.State));
                    var res = controller.ResolveEncounterOption(opt.Id);
                    Console.WriteLine($"    [Encounter] {enc.Title} -> {opt.Id}: {res.ResultText}");
                    break;

                case RunPhase.InInn:
                    int healed = controller.InnRest();
                    Console.WriteLine($"    [Inn] Rest healed={healed} HP={controller.State.CurrentHp}/{controller.State.MaxHp}");
                    controller.LeaveInn();
                    break;

                case RunPhase.InMarket:
                    if (controller.State.MarketCards.Count > 0 && controller.State.Silver >= controller.State.MarketCardPrice)
                    {
                        var bought = controller.State.MarketCards[0];
                        controller.BuyMarketCard(0);
                        Console.WriteLine($"    [Market] bought '{bought.NormalState.Name}' Silver={controller.State.Silver}");
                    }
                    controller.LeaveMarket();
                    break;
            }
        }

        Console.WriteLine();
        Console.WriteLine("=== Sprint 4 Run Summary ===");
        Console.WriteLine($"Outcome: {controller.State.Phase}");
        Console.WriteLine($"VisitedNodes: {controller.State.VisitedNodeIds.Count}");
        Console.WriteLine($"HP: {controller.State.CurrentHp}/{controller.State.MaxHp} | Silver: {controller.State.Silver} | Insight: {controller.State.Insight} | Deck: {controller.State.Deck.Count}");
        Console.WriteLine($"StoryFlags: [{string.Join(", ", controller.State.StoryFlags.OrderBy(x => x, StringComparer.Ordinal))}]");
        Console.WriteLine($"RunHash: {controller.ComputeRunHash()}");
        return controller.State.Phase is RunPhase.Victory or RunPhase.Defeat ? 0 : 1;
    }

    private static int RunSprint3Bot(CliOptions options, string dataDirectory)
    {
        var sprint2 = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Sprint2CardsFileName));
        var qc = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.QingChengCardsFileName));
        var sj = JsonDataLoader.LoadCardsFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.CommonerCardsFileName));
        var merged = JsonDataLoader.MergeCardCatalogs(sprint2, qc, sj);
        var enemies = JsonDataLoader.LoadEnemiesFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.Sprint2EnemiesFileName));
        var kungFus = KungFuDataLoader.LoadFromFile(Path.Combine(dataDirectory, DataDirectoryLocator.KungFuFileName));

        Console.WriteLine($"[Config] scenario=sprint3-bot seed={options.Seed} runs={options.Runs} dataDir={dataDirectory}");
        var report = CombatBotRunner.RunSuite(options.Seed, options.Runs, merged, qc, sj, enemies, kungFus);

        foreach (var b in report.Builds)
        {
            double winRate = b.Runs > 0 ? (double)b.Wins * 100.0 / b.Runs : 0.0;
            Console.WriteLine($"  [Build] {b.BuildName,-14} runs={b.Runs} wins={b.Wins} ({winRate:F1}%) losses={b.Losses} timeouts={b.Timeouts} avgTurns={b.AverageTurns:F2} crashes={b.CrashCount} loops={b.InfiniteLoopCount} hash={b.SummaryHash[..16]}");
        }

        Console.WriteLine();
        Console.WriteLine("=== Sprint 3 Bot Summary ===");
        Console.WriteLine($"TotalRuns: {report.TotalRuns}");
        Console.WriteLine($"TotalCrashes: {report.TotalCrashes}");
        Console.WriteLine($"TotalInfiniteLoops: {report.TotalInfiniteLoops}");
        Console.WriteLine($"SuiteSummaryHash: {report.SuiteSummaryHash}");
        return report.TotalCrashes == 0 && report.TotalInfiniteLoops == 0 ? 0 : 1;
    }

    private static int RunSprint1(CliOptions options, string dataDirectory)
    {
        string cardsPath = Path.Combine(dataDirectory, DataDirectoryLocator.CardsFileName);
        string enemiesPath = Path.Combine(dataDirectory, DataDirectoryLocator.EnemiesFileName);

        CardCatalog cardCatalog = JsonDataLoader.LoadCardsFromFile(cardsPath);
        EnemyCatalog enemyCatalog = JsonDataLoader.LoadEnemiesFromFile(enemiesPath);
        IReadOnlyList<CardDefinition> starterDeck = StarterDeckBuilder.BuildStarterDeck(cardCatalog);

        if (!enemyCatalog.EnemiesById.TryGetValue(DummyEnemyId, out EnemyDefinition? dummyDefinition))
        {
            Console.Error.WriteLine($"error: enemy '{DummyEnemyId}' not found in {enemiesPath}.");
            return 1;
        }

        Console.WriteLine($"[Config] seed={options.Seed} turns={options.Turns} dataDir={dataDirectory}");
        Console.WriteLine($"[Config] starterDeck={starterDeck.Count} cards | enemy={dummyDefinition.Id} ({dummyDefinition.NormalName}) HP={dummyDefinition.BaseMaxHp} posture={dummyDefinition.BaseMaxPosture}");

        var engine = new CombatEngine();
        CommandResult startResult = engine.StartCombat(
            options.Seed,
            starterDeck,
            new[] { dummyDefinition },
            PlayerMaxHp,
            BaseQiPerTurn,
            CardsPerTurn);

        if (!startResult.Accepted)
        {
            Console.Error.WriteLine($"error: StartCombat rejected: {startResult.RejectionReason}");
            return 1;
        }

        PrintEvents(startResult.Events);

        int turnsPlayed = 0;
        while (turnsPlayed < options.Turns && engine.GetSnapshot().Outcome == CombatOutcome.Ongoing)
        {
            PrintTurnState(engine.GetSnapshot());

            int playsThisTurn = 0;
            while (engine.GetSnapshot().Outcome == CombatOutcome.Ongoing)
            {
                CardInstanceSnapshot? card = SelectCard(engine.GetSnapshot());
                if (card is null) break;

                if (playsThisTurn >= MaxCardPlaysPerTurn)
                {
                    Console.WriteLine($"  [Guard] reached {MaxCardPlaysPerTurn} card plays this turn; ending turn.");
                    break;
                }

                int? targetEnemyIndex = NeedsSingleEnemyTarget(card) ? 0 : null;
                CommandResult playResult = engine.PlayCard(card.InstanceId, targetEnemyIndex);
                if (!playResult.Accepted)
                {
                    // A rejected play ends the turn's action loop instead of spinning on the same card.
                    Console.WriteLine($"  [Rejected] instance={card.InstanceId} card={card.Definition.Id}: {playResult.RejectionReason}");
                    break;
                }

                playsThisTurn++;
                PrintEvents(playResult.Events);
            }

            if (engine.GetSnapshot().Outcome != CombatOutcome.Ongoing) break;

            CommandResult endTurnResult = engine.EndPlayerTurn();
            if (!endTurnResult.Accepted)
            {
                Console.Error.WriteLine($"error: EndPlayerTurn rejected: {endTurnResult.RejectionReason}");
                return 1;
            }

            turnsPlayed++;
            PrintEvents(endTurnResult.Events);
        }

        PrintSummary(engine, turnsPlayed);
        return 0;
    }

    private const string Sprint2PuppetEnemyId = "enemy_qc_wooden_puppet";
    private const string Sprint2SwordBoyEnemyId = "enemy_qc_sword_boy";
    private const string DemoInsightGlimpseCardId = "demo_insight_glimpse";

    /// <summary>
    /// Deterministic Sprint 2 showcase: 3-stage combo, soft-parry stagger break, crossing Insight 60
    /// (dual-state hand/enemy rewrite), and AuditLedger burning pollution from hand.
    /// Uses a curated deck drawn from cards_sprint2.json plus one CLI-side demo card that can move Insight.
    /// </summary>
    private static int RunSprint2(CliOptions options, string dataDirectory)
    {
        string cardsPath = Path.Combine(dataDirectory, DataDirectoryLocator.Sprint2CardsFileName);
        string enemiesPath = Path.Combine(dataDirectory, DataDirectoryLocator.Sprint2EnemiesFileName);

        CardCatalog loadedCardCatalog = JsonDataLoader.LoadCardsFromFile(cardsPath);
        EnemyCatalog enemyCatalog = JsonDataLoader.LoadEnemiesFromFile(enemiesPath);

        CardDefinition glimpseCard = CreateInsightGlimpseCard();
        var cardsById = new Dictionary<string, CardDefinition>(loadedCardCatalog.CardsById, StringComparer.Ordinal)
        {
            [glimpseCard.Id] = glimpseCard
        };
        var cardCatalog = new CardCatalog(cardsById, loadedCardCatalog.StarterDeckCardIds);

        string[] demoDeckIds =
        [
            "qc_bajian", "qc_yunlong", "qc_guiqiao",
            "qc_tingfeng", "qc_tingfeng", "qc_tingfeng",
            "sj_chaidao", DemoInsightGlimpseCardId
        ];

        var demoDeck = new List<CardDefinition>(demoDeckIds.Length);
        foreach (string cardId in demoDeckIds)
        {
            if (!cardsById.TryGetValue(cardId, out CardDefinition? definition))
            {
                Console.Error.WriteLine($"error: card '{cardId}' not found in {cardsPath}.");
                return 1;
            }
            demoDeck.Add(definition);
        }

        if (!enemyCatalog.EnemiesById.TryGetValue(Sprint2PuppetEnemyId, out EnemyDefinition? puppet) || puppet is null)
        {
            Console.Error.WriteLine($"error: enemy '{Sprint2PuppetEnemyId}' not found in {enemiesPath}.");
            return 1;
        }
        if (!enemyCatalog.EnemiesById.TryGetValue(Sprint2SwordBoyEnemyId, out EnemyDefinition? swordBoy) || swordBoy is null)
        {
            Console.Error.WriteLine($"error: enemy '{Sprint2SwordBoyEnemyId}' not found in {enemiesPath}.");
            return 1;
        }

        const int playerMaxHp = 60;
        const int baseQiPerTurn = 5;
        const int cardsPerTurn = 8;
        const int initialInsight = 58;
        const int insightThreshold = 60;

        Console.WriteLine($"[Config] scenario=sprint2 seed={options.Seed} dataDir={dataDirectory}");
        Console.WriteLine($"[Config] demoDeck={demoDeckIds.Length} cards [{string.Join(", ", demoDeckIds)}] | qi={baseQiPerTurn} cardsPerTurn={cardsPerTurn} playerHp={playerMaxHp}");
        Console.WriteLine($"[Config] enemies=[{puppet.Id} ({puppet.NormalName}) HP={puppet.BaseMaxHp} posture={puppet.BaseMaxPosture}, {swordBoy.Id} ({swordBoy.NormalName}) HP={swordBoy.BaseMaxHp} posture={swordBoy.BaseMaxPosture}]");
        Console.WriteLine($"[Config] initialInsight={initialInsight} threshold={insightThreshold} | demo card '{glimpseCard.Id}' ('{glimpseCard.NormalState.Name}') grants MODIFY_INSIGHT +4 and injects pol_whisper into HAND");

        var engine = new CombatEngine();
        CommandResult startResult = engine.StartCombat(
            options.Seed,
            demoDeck,
            new[] { puppet, swordBoy },
            playerMaxHp,
            baseQiPerTurn,
            cardsPerTurn,
            initialInsight,
            insightThreshold,
            cardCatalog,
            enemyCatalog);

        if (!startResult.Accepted)
        {
            Console.Error.WriteLine($"error: StartCombat rejected: {startResult.RejectionReason}");
            return 1;
        }

        PrintEvents(startResult.Events);
        PrintSprint2State(engine, "Start (Insight 58 画皮态)");

        // ---- Step 1: 三段连招 ----
        Console.WriteLine();
        Console.WriteLine("[Step 1] 三段连招：拔剑式(OPENER, 0费) -> 云龙三折(CHAINER, 1费) -> 归鞘斩(FINISHER, 1费)，目标 Enemy[1] 青城闭关剑童");
        if (!TryPlayCard(engine, "qc_bajian", 1)) return 1;
        if (!TryPlayCard(engine, "qc_yunlong", 1)) return 1;
        if (!TryPlayCard(engine, "qc_guiqiao", 1)) return 1;

        var comboTransitions = engine.AllEvents.OfType<ComboStateChangedEvent>()
            .Select(e => (e.PreviousStage, e.CurrentStage, e.ChainCount, e.TriggeredRole))
            .ToList();
        Console.WriteLine($"  [Verify] 连招状态变化: {string.Join(" | ", comboTransitions.Select(t => $"{t.PreviousStage}->{t.CurrentStage}(chain={t.ChainCount}, role={t.TriggeredRole})"))}");
        if (!comboTransitions.Any(t => t.PreviousStage == ComboStage.Idle && t.CurrentStage == ComboStage.Opened)
            || !comboTransitions.Any(t => t.PreviousStage == ComboStage.Opened && t.CurrentStage == ComboStage.Chained && t.ChainCount == 1)
            || !comboTransitions.Any(t => t.PreviousStage == ComboStage.Chained && t.CurrentStage == ComboStage.Finished))
        {
            Console.Error.WriteLine("error: combo demo did not produce the expected Idle->Opened->Chained->Finished transitions.");
            return 1;
        }
        PrintSprint2State(engine, "After 3-stage combo");

        // ---- Step 2: 柔劲招架 + 门户大开破招 ----
        Console.WriteLine();
        Console.WriteLine("[Step 2] 柔劲招架 x3：青城听风架(SOFT, 每道 +7 架势, 反制 BREAK_POSTURE 2) vs 外门试剑木偶 木臂重拍(HARD 10)");
        for (int copy = 1; copy <= 3; copy++)
        {
            if (!TryPlayCard(engine, "qc_tingfeng", null)) return 1;
        }
        PrintSprint2State(engine, "Before EndPlayerTurn (3 SOFT parry stances mounted)");

        CommandResult endTurnResult = engine.EndPlayerTurn();
        if (!EnsureAccepted("EndPlayerTurn", endTurnResult)) return 1;
        PrintEvents(endTurnResult.Events);

        CombatSnapshot afterTurn = engine.GetSnapshot();
        bool parryTriggered = endTurnResult.Events.OfType<ParryTriggeredEvent>().Any();
        bool staggerTriggered = endTurnResult.Events.OfType<StaggerBreakTriggeredEvent>().Any();
        EnemySnapshot? staggeredPuppet = afterTurn.Enemies.FirstOrDefault(e => e.EnemyId == Sprint2PuppetEnemyId);
        if (!parryTriggered || !staggerTriggered || afterTurn.Player.LedgerGrudge < 1
            || staggeredPuppet is null || !staggeredPuppet.IsStunned || staggeredPuppet.VulnerableTurns < 1)
        {
            Console.Error.WriteLine("error: soft-parry stagger demo did not trigger stun/vulnerable/grudge as expected.");
            return 1;
        }
        Console.WriteLine($"  [Verify] 柔劲招架触发={parryTriggered} | 门户大开破招={staggerTriggered} | 眩晕={staggeredPuppet.IsStunned} 易伤回合={staggeredPuppet.VulnerableTurns} | 账本怨念={afterTurn.Player.LedgerGrudge}/{afterTurn.Player.LedgerMaxGrudge}");

        // ---- Step 3: 跨 60 线双态改写 ----
        Console.WriteLine();
        Console.WriteLine("[Step 3] 跨越窥真 60 线：开局 58，打出演示牌 demo_insight_glimpse(窥见星隙) 使窥真 +4 -> 62，实时改写手牌与敌人双态");
        PrintDualState(engine, engine.GetSnapshot(), "Before crossing 60");
        if (!TryPlayCard(engine, DemoInsightGlimpseCardId, null)) return 1;

        CombatSnapshot afterCrossing = engine.GetSnapshot();
        PrintDualState(engine, afterCrossing, "After crossing 60 (实时改写)");

        EffectiveCardView? awakenedChaidao = afterCrossing.Hand
            .Select(card => engine.GetEffectiveCardView(card))
            .FirstOrDefault(view => view.CardId == "sj_chaidao");
        bool swordBoyRewritten = afterCrossing.Enemies.Any(e => e.EnemyId == Sprint2SwordBoyEnemyId && e.EffectiveName == swordBoy.CorruptedName);
        bool puppetRewritten = afterCrossing.Enemies.Any(e => e.EnemyId == Sprint2PuppetEnemyId && e.EffectiveName == puppet.CorruptedName);
        bool insightTierEvent = engine.AllEvents.OfType<InsightTierChangedEvent>()
            .Any(e => e.IsCorruptedTier && e.NewInsight == afterCrossing.Player.Insight);
        if (!afterCrossing.Player.IsCorruptedTier || !insightTierEvent
            || awakenedChaidao is null || !awakenedChaidao.IsPurifyAwakened
            || !swordBoyRewritten || !puppetRewritten)
        {
            Console.Error.WriteLine("error: insight 60 crossing demo did not rewrite hand/enemy dual states as expected.");
            return 1;
        }
        Console.WriteLine($"  [Verify] 窥真={afterCrossing.Player.Insight}/{afterCrossing.Player.InsightThreshold} 高窥真态={afterCrossing.Player.IsCorruptedTier} | 去魅觉醒='{awakenedChaidao.Name}' | 剑童->'{afterCrossing.Enemies.First(e => e.EnemyId == Sprint2SwordBoyEnemyId).EffectiveName}' | 木偶->'{afterCrossing.Enemies.First(e => e.EnemyId == Sprint2PuppetEnemyId).EffectiveName}'");

        // ---- Step 4: 工钱账本【核对账目】 ----
        Console.WriteLine();
        Console.WriteLine("[Step 4] 工钱账本 【核对账目】AuditLedger(): 消耗 1 怨念，焚毁手牌中的污染牌（呓语），并输出台词");
        CommandResult auditResult = engine.AuditLedger();
        if (!EnsureAccepted("AuditLedger", auditResult)) return 1;
        PrintEvents(auditResult.Events);

        CombatSnapshot final = engine.GetSnapshot();
        LedgerAuditedEvent? audited = auditResult.Events.OfType<LedgerAuditedEvent>().FirstOrDefault();
        bool pollutionBurnedFromHand = final.Hand.All(card => !card.Definition.IsPollution)
            && final.ExhaustPile.Any(card => card.Definition.Id == "pol_whisper");
        if (audited is null || audited.BurnedPollutionCount < 1 || !pollutionBurnedFromHand || !final.Player.LedgerAuditEmpowerActive)
        {
            Console.Error.WriteLine("error: AuditLedger demo did not burn hand pollution / arm audit empower as expected.");
            return 1;
        }
        Console.WriteLine($"  [Bark] {audited.BarkText}");
        Console.WriteLine($"  [Verify] 焚毁污染牌数={audited.BurnedPollutionCount} | 怨念={final.Player.LedgerGrudge}/{final.Player.LedgerMaxGrudge} | 债契清算(下次攻击+{audited.BonusTrueDamage}真伤并破架势/骨甲)={final.Player.LedgerAuditEmpowerActive} | 消耗堆={final.ExhaustPile.Count}");

        PrintSprint2Summary(engine, turnsPlayed: 1);
        return 0;
    }

    private static bool TryPlayCard(CombatEngine engine, string cardId, int? targetEnemyIndex)
    {
        CombatSnapshot snapshot = engine.GetSnapshot();
        CardInstanceSnapshot? card = snapshot.Hand.FirstOrDefault(candidate => candidate.Definition.Id == cardId);
        if (card is null)
        {
            string hand = string.Join(", ", snapshot.Hand.Select(candidate => $"#{candidate.InstanceId}:{candidate.Definition.Id}"));
            Console.Error.WriteLine($"error: card '{cardId}' is not in hand. Current hand: [{hand}]");
            return false;
        }

        Console.WriteLine($"  [Command] PlayCard(instance={card.InstanceId}, card={cardId}, target={(targetEnemyIndex?.ToString() ?? "none")})");
        CommandResult result = engine.PlayCard(card.InstanceId, targetEnemyIndex);
        if (!EnsureAccepted($"PlayCard({cardId})", result)) return false;
        PrintEvents(result.Events);
        return true;
    }

    private static bool EnsureAccepted(string command, CommandResult result)
    {
        if (result.Accepted) return true;
        Console.Error.WriteLine($"error: {command} rejected: {result.RejectionReason}");
        return false;
    }

    private static CardDefinition CreateInsightGlimpseCard()
    {
        var normalState = new CardStateDefinition(
            name: "窥见星隙",
            flavorText: "抬头望见道观檐角裂开一道墨缝，窥真+4并塞入1张呓语。",
            artOverlayId: "art_demo_glimpse",
            cost: 0,
            effects:
            [
                new CardEffectDefinition("MODIFY_INSIGHT", "SELF", 4, 4),
                new CardEffectDefinition("INJECT_CARD", "SELF", 0, 0, cardId: "pol_whisper", zone: "HAND", count: 1)
            ]);

        return new CardDefinition(
            id: DemoInsightGlimpseCardId,
            archetype: "NONE",
            rarity: "BASIC",
            cardType: "SKILL",
            comboRole: "NONE",
            parryStyle: "NONE",
            canSlotAsUltimate: false,
            corruptionBehavior: "NONE",
            normalState: normalState,
            altState: null);
    }

    private static void PrintSprint2State(CombatEngine engine, string label)
    {
        CombatSnapshot snapshot = engine.GetSnapshot();
        PlayerSnapshot player = snapshot.Player;
        Console.WriteLine($"--- State: {label} | Turn {snapshot.TurnNumber} ({snapshot.Phase}) Outcome={snapshot.Outcome} ---");
        Console.WriteLine($"  Player: HP {player.Hp}/{player.MaxHp} | Block(架势) {player.Block} | Qi(真气) {player.CurrentQi}/{player.BaseQiPerTurn} | Insight(窥真) {player.Insight}/{player.InsightThreshold} [{(player.IsCorruptedTier ? "CORRUPTED 高窥真" : "NORMAL 画皮")}] | SwordIntent(剑意) {player.SwordIntent} | InternalInjury(内伤) {player.InternalInjury} | Grudge(怨念) {player.LedgerGrudge}/{player.LedgerMaxGrudge} | AuditEmpower={player.LedgerAuditEmpowerActive}");
        Console.WriteLine($"  Combo(连招): Stage={snapshot.Combo.Stage} ChainCount={snapshot.Combo.ChainCount} CardsPlayedThisTurn={snapshot.Combo.CardsPlayedThisTurn}");
        string parries = player.ActiveParries.Count == 0
            ? "none"
            : string.Join(", ", player.ActiveParries.Select(stance => $"{stance.Style}({stance.SourceCardId})"));
        Console.WriteLine($"  ActiveParries(招架): {parries}");
        for (int index = 0; index < snapshot.Enemies.Count; index++)
        {
            PrintEnemySprint2State(index, snapshot.Enemies[index]);
        }
        Console.WriteLine($"  Deck: draw={snapshot.DrawPile.Count} hand={snapshot.Hand.Count} discard={snapshot.DiscardPile.Count} limbo={snapshot.Limbo.Count} exhaust={snapshot.ExhaustPile.Count}");
    }

    private static void PrintEnemySprint2State(int index, EnemySnapshot enemy)
    {
        EnemyIntentDefinition intent = enemy.CurrentIntent;
        Console.WriteLine($"  Enemy[{index}] {enemy.EnemyId} ({enemy.EffectiveName}): HP {enemy.Hp}/{enemy.MaxHp} | Posture(定力) {enemy.Posture}/{enemy.MaxPosture} (baseMax={enemy.Definition.BaseMaxPosture}) | Block {enemy.Block} | BoneArmor(骨甲) {enemy.BoneArmor} | Stunned={enemy.IsStunned} VulnerableTurns={enemy.VulnerableTurns} | Tier={(enemy.IsCorruptedTier ? "CORRUPTED" : "NORMAL")} | Intent '{intent.Name}'({intent.Style}) dmg={intent.Damage} hits={intent.Hits} block={intent.Block}");
    }

    private static void PrintDualState(CombatEngine engine, CombatSnapshot snapshot, string label)
    {
        Console.WriteLine($"  --- 双态快照 [{label}] | Insight {snapshot.Player.Insight}/{snapshot.Player.InsightThreshold} [{(snapshot.Player.IsCorruptedTier ? "CORRUPTED" : "NORMAL")}] ---");
        Console.WriteLine($"  Hand ({snapshot.Hand.Count}):");
        foreach (CardInstanceSnapshot card in snapshot.Hand)
        {
            EffectiveCardView view = engine.GetEffectiveCardView(card);
            Console.WriteLine($"    #{card.InstanceId} {view.CardId} '{view.Name}' cost={view.Cost} {view.CardType} comboRole={view.ComboRole} parry={view.ParryStyle}{FormatCardFlags(view)}");
        }
        for (int index = 0; index < snapshot.Enemies.Count; index++)
        {
            EnemySnapshot enemy = snapshot.Enemies[index];
            EnemyIntentDefinition intent = enemy.CurrentIntent;
            Console.WriteLine($"    Enemy[{index}] {enemy.EnemyId} '{enemy.EffectiveName}' (normal='{enemy.Definition.NormalName}' / corrupted='{enemy.Definition.CorruptedName}') HP {enemy.Hp}/{enemy.MaxHp} Posture {enemy.Posture}/{enemy.MaxPosture} (baseMax={enemy.Definition.BaseMaxPosture}) Tier={(enemy.IsCorruptedTier ? "CORRUPTED" : "NORMAL")} Stunned={enemy.IsStunned} VulnerableTurns={enemy.VulnerableTurns} BoneArmor={enemy.BoneArmor} Intent '{intent.Name}'({intent.Style}) dmg={intent.Damage} hits={intent.Hits} block={intent.Block}");
        }
    }

    private static string FormatCardFlags(EffectiveCardView view)
    {
        var flags = new List<string>();
        if (view.IsCorrupted) flags.Add("CORRUPT(异变)");
        if (view.IsPurifyAwakened) flags.Add("AWAKEN_PURIFY(去魅觉醒)");
        if (view.IsPollution) flags.Add("POLLUTION");
        if (view.Unplayable) flags.Add("UNPLAYABLE");
        return flags.Count == 0 ? string.Empty : " [" + string.Join(", ", flags) + "]";
    }

    private static void PrintSprint2Summary(CombatEngine engine, int turnsPlayed)
    {
        CombatSnapshot final = engine.GetSnapshot();
        PlayerSnapshot player = final.Player;
        Console.WriteLine();
        Console.WriteLine("=== Summary ===");
        Console.WriteLine("Scenario: sprint2");
        Console.WriteLine($"TurnsPlayed: {turnsPlayed}");
        Console.WriteLine($"TotalEvents: {engine.AllEvents.Count}");
        Console.WriteLine($"FinalTurn: {final.TurnNumber} ({final.Phase})");
        Console.WriteLine($"Outcome: {final.Outcome}");
        Console.WriteLine($"Player: HP {player.Hp}/{player.MaxHp} | Block(架势) {player.Block} | Qi(真气) {player.CurrentQi}/{player.BaseQiPerTurn} | Insight(窥真) {player.Insight}/{player.InsightThreshold} [{(player.IsCorruptedTier ? "CORRUPTED" : "NORMAL")}] | SwordIntent(剑意) {player.SwordIntent} | InternalInjury(内伤) {player.InternalInjury} | Grudge(怨念) {player.LedgerGrudge}/{player.LedgerMaxGrudge} | AuditEmpower={player.LedgerAuditEmpowerActive}");
        Console.WriteLine($"Combo: Stage={final.Combo.Stage} ChainCount={final.Combo.ChainCount} CardsPlayedThisTurn={final.Combo.CardsPlayedThisTurn}");
        for (int index = 0; index < final.Enemies.Count; index++)
        {
            PrintEnemySprint2State(index, final.Enemies[index]);
        }
        Console.WriteLine($"Deck: draw={final.DrawPile.Count} hand={final.Hand.Count} discard={final.DiscardPile.Count} limbo={final.Limbo.Count} exhaust={final.ExhaustPile.Count}");
        Console.WriteLine($"FinalStateHash: {engine.ComputeStateHash()}");
    }

    private static CardInstanceSnapshot? SelectCard(CombatSnapshot snapshot)
    {
        int qi = snapshot.Player.CurrentQi;
        IReadOnlyList<CardInstanceSnapshot> hand = snapshot.Hand;

        // 0-cost draw / skill cards first, in hand order, so qi stays available for attacks.
        foreach (CardInstanceSnapshot card in hand)
        {
            CardStateDefinition state = card.Definition.NormalState;
            if (state.Cost == 0 && (card.Definition.CardType == "SKILL" || state.Effects.Any(effect => effect.Op == "DRAW_CARDS")))
            {
                return card;
            }
        }

        // Otherwise play the first affordable attack or parry in hand order.
        foreach (CardInstanceSnapshot card in hand)
        {
            CardStateDefinition state = card.Definition.NormalState;
            if (state.Cost <= qi && (card.Definition.CardType is "ATTACK" or "PARRY"))
            {
                return card;
            }
        }

        return null;
    }

    private static bool NeedsSingleEnemyTarget(CardInstanceSnapshot card)
        => card.Definition.NormalState.Effects.Any(effect => effect.Target == "SINGLE_ENEMY");

    private static void PrintTurnState(CombatSnapshot snapshot)
    {
        PlayerSnapshot player = snapshot.Player;
        Console.WriteLine($"=== Turn {snapshot.TurnNumber} ({snapshot.Phase}) ===");
        Console.WriteLine($"  Player: HP {player.Hp}/{player.MaxHp} | Block(架势) {player.Block} | Qi {player.CurrentQi}/{player.BaseQiPerTurn}");
        for (int index = 0; index < snapshot.Enemies.Count; index++)
        {
            EnemySnapshot enemy = snapshot.Enemies[index];
            EnemyIntentDefinition intent = enemy.CurrentIntent;
            Console.WriteLine($"  Enemy[{index}] {enemy.EnemyId} ({enemy.Definition.NormalName}): HP {enemy.Hp}/{enemy.MaxHp} | Posture(架势) {enemy.Posture}/{enemy.MaxPosture} | Block {enemy.Block} | Intent {intent.Name}({intent.Style}) dmg={intent.Damage} block={intent.Block}");
        }
        Console.WriteLine($"  Deck: draw={snapshot.DrawPile.Count} discard={snapshot.DiscardPile.Count} limbo={snapshot.Limbo.Count} exhaust={snapshot.ExhaustPile.Count}");
        Console.WriteLine($"  Hand ({snapshot.Hand.Count}):");
        foreach (CardInstanceSnapshot card in snapshot.Hand)
        {
            CardStateDefinition state = card.Definition.NormalState;
            Console.WriteLine($"    #{card.InstanceId} {card.Definition.Id} '{state.Name}' cost={state.Cost} {card.Definition.CardType}");
        }
    }

    private static void PrintEvents(IReadOnlyList<CombatEvent> events)
    {
        foreach (CombatEvent combatEvent in events)
        {
            switch (combatEvent)
            {
                case CombatStartedEvent e:
                    Console.WriteLine($"  [CombatStarted] seq={e.Sequence} turn={e.TurnNumber} seed={e.MasterSeed} playerMaxHp={e.PlayerMaxHp} enemies=[{string.Join(", ", e.EnemyIds)}]");
                    break;
                case TurnStartedEvent e:
                    Console.WriteLine($"  [TurnStarted] seq={e.Sequence} turn={e.TurnNumber} side={e.ActorSide} qi={e.CurrentQi}");
                    break;
                case DeckReshuffledEvent e:
                    Console.WriteLine($"  [Reshuffle] seq={e.Sequence} turn={e.TurnNumber} cards={e.CardCount}");
                    break;
                case CardZoneChangedEvent e:
                    Console.WriteLine($"  [Zone] seq={e.Sequence} turn={e.TurnNumber} instance={e.CardInstanceId} card={e.CardId} {e.FromZone}->{e.ToZone} reason={e.Reason}");
                    break;
                case CardDrawnEvent e:
                    Console.WriteLine($"  [Draw] seq={e.Sequence} turn={e.TurnNumber} instance={e.CardInstanceId} card={e.CardId}{(e.BurnedToDiscard ? " (burned->discard)" : string.Empty)}");
                    break;
                case CardPlayedEvent e:
                    Console.WriteLine($"  [Play] seq={e.Sequence} turn={e.TurnNumber} instance={e.CardInstanceId} card={e.CardId} cost={e.CostPaid} target={(e.TargetEnemyIndex?.ToString() ?? "none")}");
                    break;
                case DamageDealtEvent e:
                    Console.WriteLine($"  [Damage] seq={e.Sequence} turn={e.TurnNumber} {e.SourceId}->{e.TargetId} raw={e.RawAmount} blocked={e.BlockedAmount} hpLoss={e.HpLoss} remainingHp={e.RemainingHp} remainingBlock={e.RemainingBlock}");
                    break;
                case BlockGainedEvent e:
                    Console.WriteLine($"  [Block] seq={e.Sequence} turn={e.TurnNumber} {e.TargetId} +{e.Amount} total={e.TotalBlock}");
                    break;
                case EnemyIntentDeclaredEvent e:
                    Console.WriteLine($"  [Intent] seq={e.Sequence} turn={e.TurnNumber} {e.EnemyId} '{e.IntentName}' style={e.Style} dmg={e.Damage} block={e.Block}");
                    break;
                case TurnEndedEvent e:
                    Console.WriteLine($"  [TurnEnded] seq={e.Sequence} turn={e.TurnNumber} side={e.ActorSide}");
                    break;
                case CombatEndedEvent e:
                    Console.WriteLine($"  [CombatEnded] seq={e.Sequence} turn={e.TurnNumber} outcome={e.Outcome}");
                    break;
                case TriggerDepthCapReachedEvent e:
                    Console.WriteLine($"  [TriggerCap] seq={e.Sequence} turn={e.TurnNumber} depth={e.TriggerDepth}/{e.DepthCap} actions={e.ProcessedActions}/{e.ActionBudget} source={e.SourceAction}");
                    break;
                case ComboStateChangedEvent e:
                    Console.WriteLine($"  [Combo] seq={e.Sequence} turn={e.TurnNumber} {e.PreviousStage}->{e.CurrentStage} chain={e.ChainCount} role={e.TriggeredRole}");
                    break;
                case ResourceChangedEvent e:
                    Console.WriteLine($"  [Resource] seq={e.Sequence} turn={e.TurnNumber} {e.ResourceName} {e.Delta:+#;-#;0} -> {e.NewValue}");
                    break;
                case ParryStanceAppliedEvent e:
                    Console.WriteLine($"  [ParryStance] seq={e.Sequence} turn={e.TurnNumber} style={e.ParryStyle} source={e.SourceCardId}");
                    break;
                case ParryTriggeredEvent e:
                    Console.WriteLine($"  [ParryTriggered] seq={e.Sequence} turn={e.TurnNumber} style={e.ParryStyle} attacker={e.AttackerId} counterDamage={e.CounterDamage} postureBroken={e.PostureBroken}");
                    break;
                case PostureChangedEvent e:
                    Console.WriteLine($"  [Posture] seq={e.Sequence} turn={e.TurnNumber} enemy={e.EnemyId} delta={e.Delta} posture={e.CurrentPosture}/{e.MaxPosture}");
                    break;
                case StaggerBreakTriggeredEvent e:
                    Console.WriteLine($"  [StaggerBreak] seq={e.Sequence} turn={e.TurnNumber} enemy={e.EnemyId} cancelled='{e.CancelledIntentName}' vulnerableTurns={e.VulnerableTurns} (门户大开: stunned+vulnerable)");
                    break;
                case InsightChangedEvent e:
                    Console.WriteLine($"  [Insight] seq={e.Sequence} turn={e.TurnNumber} delta={e.Delta} {e.OldInsight}->{e.NewInsight} threshold={e.Threshold}");
                    break;
                case InsightTierChangedEvent e:
                    Console.WriteLine($"  [InsightTier] seq={e.Sequence} turn={e.TurnNumber} {e.OldInsight}->{e.NewInsight} threshold={e.Threshold} corruptedTier={e.IsCorruptedTier}");
                    break;
                case LedgerGrudgeChangedEvent e:
                    Console.WriteLine($"  [LedgerGrudge] seq={e.Sequence} turn={e.TurnNumber} delta={e.Delta} grudge={e.CurrentGrudge}/{e.MaxGrudge} reason={e.Reason}");
                    break;
                case LedgerAuditedEvent e:
                    Console.WriteLine($"  [LedgerAudited] seq={e.Sequence} turn={e.TurnNumber} grudgeSpent={e.GrudgeSpent} burnedPollution={e.BurnedPollutionCount} bonusTrueDamage={e.BonusTrueDamage} bark=\"{e.BarkText}\"");
                    break;
                case CardInjectedEvent e:
                    Console.WriteLine($"  [Inject] seq={e.Sequence} turn={e.TurnNumber} instance={e.CardInstanceId} card={e.CardId} zone={e.TargetZone}");
                    break;
                case PollutionBurnedEvent e:
                    Console.WriteLine($"  [PollutionBurned] seq={e.Sequence} turn={e.TurnNumber} instance={e.CardInstanceId} card={e.CardId} source={e.SourceReason}");
                    break;
                case StatusAppliedEvent e:
                    Console.WriteLine($"  [Status] seq={e.Sequence} turn={e.TurnNumber} target={e.TargetId} status={e.StatusId} delta={e.Delta} total={e.TotalStacks}");
                    break;
                case EnemySpawnedEvent e:
                    Console.WriteLine($"  [EnemySpawned] seq={e.Sequence} turn={e.TurnNumber} enemy={e.EnemyId} def={e.DefinitionId} maxHp={e.MaxHp} reason={e.Reason}");
                    break;
                default:
                    Console.WriteLine($"  [{combatEvent.EventType}] seq={combatEvent.Sequence} turn={combatEvent.TurnNumber}");
                    break;
            }
        }
    }

    private static void PrintSummary(CombatEngine engine, int turnsPlayed)
    {
        CombatSnapshot final = engine.GetSnapshot();
        PlayerSnapshot player = final.Player;

        Console.WriteLine();
        Console.WriteLine("=== Summary ===");
        Console.WriteLine($"TurnsPlayed: {turnsPlayed}");
        Console.WriteLine($"TotalEvents: {engine.AllEvents.Count}");
        Console.WriteLine($"FinalTurn: {final.TurnNumber} ({final.Phase})");
        Console.WriteLine($"Outcome: {final.Outcome}");
        Console.WriteLine($"Player: HP {player.Hp}/{player.MaxHp} | Block(架势) {player.Block} | Qi {player.CurrentQi}/{player.BaseQiPerTurn}");
        for (int index = 0; index < final.Enemies.Count; index++)
        {
            EnemySnapshot enemy = final.Enemies[index];
            EnemyIntentDefinition intent = enemy.CurrentIntent;
            Console.WriteLine($"Enemy[{index}] {enemy.EnemyId} ({enemy.Definition.NormalName}): HP {enemy.Hp}/{enemy.MaxHp} | Posture(架势) {enemy.Posture}/{enemy.MaxPosture} | Block {enemy.Block} | Intent {intent.Name}({intent.Style}) dmg={intent.Damage} block={intent.Block}");
        }
        Console.WriteLine($"FinalStateHash: {engine.ComputeStateHash()}");
    }
}
