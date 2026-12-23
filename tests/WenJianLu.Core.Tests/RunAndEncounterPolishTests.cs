using System.Text.RegularExpressions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Events;
using WenJianLu.Core.Map;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Persistence;
using WenJianLu.Core.Rng;
using WenJianLu.Core.Run;
using Xunit;

namespace WenJianLu.Core.Tests;

public sealed class RunAndEncounterPolishTests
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

    private static RunController CreateController()
    {
        var (_, merged, qc, sj, enemies, kungFus, encounters) = LoadAll();
        return new RunController(merged, qc, sj, enemies, kungFus, encounters);
    }

    private static RunState MakeState(CardCatalog merged, KungFuCatalog kungFus, IEnumerable<string> deckIds, ulong seed = 424242UL)
    {
        var map = InkScrollMapGenerator.GenerateAct1(new RngContext(seed).MapRng, seed);
        var kf = new KungFuManager();
        kf.EquipMain(kungFus.KungfusById["kf_zixia"]);
        var deck = deckIds.Select(id => merged.CardsById[id]).ToArray();
        return new RunState(seed, "QINGCHENG", 1, 70, 0, 60, map, deck, kf, new UltimateSlotModule());
    }

    /// <summary>Returns the first selectable node from which a node of <paramref name="target"/> type is reachable.</summary>
    private static string? PickSelectableToward(RunController controller, MapNodeType target, bool avoidElite)
    {
        foreach (string candidate in controller.GetSelectableNodeIds())
        {
            if (avoidElite && controller.State.Map.GetNode(candidate).NodeType == MapNodeType.Elite) continue;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            queue.Enqueue(candidate);
            visited.Add(candidate);
            while (queue.Count > 0)
            {
                var node = controller.State.Map.GetNode(queue.Dequeue());
                if (node.NodeType == target)
                {
                    return candidate;
                }
                foreach (string next in node.NextNodeIds)
                {
                    if (!visited.Add(next)) continue;
                    var nextNode = controller.State.Map.GetNode(next);
                    if (avoidElite && nextNode.NodeType == MapNodeType.Elite) continue;
                    queue.Enqueue(next);
                }
            }
        }
        return null;
    }

    [Fact]
    public void RewardAndMarketStocks_NeverRepeatCardIds_Across200Seeds_AndFirstRewardKeepsOpenerAndChainer()
    {
        int seedsChecked = 0;
        for (ulong offset = 0; offset < 200; offset++)
        {
            ulong seed = 880000UL + offset;
            string archetype = offset % 2 == 0 ? "QINGCHENG" : "COMMONER";
            var ctrl = CreateController();
            ctrl.StartNewRun(seed, archetype);

            // Row 0 is always a combat; start from a branch that can still reach a Market node.
            string startNode = PickSelectableToward(ctrl, MapNodeType.Market, avoidElite: true)
                ?? PickSelectableToward(ctrl, MapNodeType.Market, avoidElite: false)
                ?? ctrl.GetSelectableNodeIds()[0];
            ctrl.SelectMapNode(startNode);
            Assert.Equal(RunPhase.InCombat, ctrl.State.Phase);
            var outcome = ctrl.RunAutomatedBotCombat();
            Assert.Equal(CombatOutcome.Victory, outcome);
            Assert.Equal(RunPhase.CombatReward, ctrl.State.Phase);

            var rewardIds = ctrl.State.PendingRewardCards.Select(c => c.Id).ToArray();
            Assert.Equal(3, rewardIds.Length);
            Assert.Equal(rewardIds.Length, rewardIds.Distinct(StringComparer.Ordinal).Count());
            Assert.Contains(ctrl.State.PendingRewardCards, c => string.Equals(c.ComboRole, "OPENER", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(ctrl.State.PendingRewardCards, c => string.Equals(c.ComboRole, "CHAINER", StringComparison.OrdinalIgnoreCase));
            ctrl.SkipCardReward();

            // Drive to the first Market node and check its stock is unique too.
            bool sawMarket = false;
            int guard = 0;
            while (!sawMarket && guard++ < 80 && ctrl.State.Phase is not (RunPhase.Victory or RunPhase.Defeat))
            {
                switch (ctrl.State.Phase)
                {
                    case RunPhase.MapNavigation:
                        string next = PickSelectableToward(ctrl, MapNodeType.Market, avoidElite: true)
                            ?? PickSelectableToward(ctrl, MapNodeType.Market, avoidElite: false)
                            ?? ctrl.GetSelectableNodeIds()[0];
                        ctrl.SelectMapNode(next);
                        break;
                    case RunPhase.InCombat:
                        ctrl.RunAutomatedBotCombat();
                        break;
                    case RunPhase.CombatReward:
                        var extraIds = ctrl.State.PendingRewardCards.Select(c => c.Id).ToArray();
                        Assert.Equal(extraIds.Length, extraIds.Distinct(StringComparer.Ordinal).Count());
                        ctrl.SkipCardReward();
                        break;
                    case RunPhase.InEncounter:
                        var enc = ctrl.State.ActiveEncounter!;
                        var option = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, ctrl.State));
                        ctrl.ResolveEncounterOption(option.Id);
                        break;
                    case RunPhase.InInn:
                        ctrl.LeaveInn();
                        break;
                    case RunPhase.InMarket:
                        var marketIds = ctrl.State.MarketCards.Select(c => c.Id).ToArray();
                        Assert.Equal(3, marketIds.Length);
                        Assert.Equal(marketIds.Length, marketIds.Distinct(StringComparer.Ordinal).Count());
                        sawMarket = true;
                        ctrl.LeaveMarket();
                        break;
                }
            }

            Assert.True(sawMarket, $"Seed {seed} ({archetype}) did not reach an Act 1 Market node (phase={ctrl.State.Phase}, hp={ctrl.State.CurrentHp}/{ctrl.State.MaxHp}, node={ctrl.State.CurrentNodeId}).");
            seedsChecked++;
        }

        Assert.Equal(200, seedsChecked);
    }

    [Fact]
    public void BorrowTools_OnFreshMeta_SwapsThreeBasicStrikes_ForcesGatekeeper_AndRoundTripsSnapshot()
    {
        var (starter, merged, qc, sj, enemies, kungFus, encounters) = LoadAll();
        var meta = new MetaSaveData();
        Assert.Equal(0, meta.NarrativeFlags.CompletedRuns);

        var run = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        run.StartNewRunWithMeta(314159UL, meta, starter, archetypeOverride: "QINGCHENG", borrowTools: true);

        Assert.True(run.State.BorrowedToolsActive);
        Assert.True(run.State.ForceOpeningGatekeeper);
        Assert.Single(run.State.Deck, c => c.Id == "sj_qiaomen");
        Assert.Single(run.State.Deck, c => c.Id == "sj_biandan");
        Assert.Single(run.State.Deck, c => c.Id == "sj_lingtou");
        Assert.Single(run.State.Deck, c => c.Id == "base_strike");
        Assert.Equal(10, run.State.Deck.Count);

        // Row 0 first fight must be the gatekeeper and clears the forced flag.
        run.SelectMapNode(run.GetSelectableNodeIds()[0]);
        Assert.Equal(RunPhase.InCombat, run.State.Phase);
        var combatEnemies = run.ActiveCombat!.GetSnapshot().Enemies;
        Assert.Single(combatEnemies);
        Assert.Equal("enemy_02_gatekeeper", combatEnemies[0].Definition.Id);
        Assert.False(run.State.ForceOpeningGatekeeper);

        // Snapshot before any node selection preserves both flags and the hash bit-for-bit.
        var pristineRun = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        pristineRun.StartNewRunWithMeta(314159UL, meta, starter, archetypeOverride: "QINGCHENG", borrowTools: true);
        string hashBefore = pristineRun.ComputeRunHash();
        var snapshot = pristineRun.CaptureNodeSnapshot();
        Assert.True(snapshot.BorrowedToolsActive);
        Assert.True(snapshot.ForceOpeningGatekeeper);

        string json = RunStateSerializer.Serialize(snapshot);
        var restored = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        restored.RestoreFromSnapshot(RunStateSerializer.Deserialize(json));
        Assert.True(restored.State.BorrowedToolsActive);
        Assert.True(restored.State.ForceOpeningGatekeeper);
        Assert.Equal(hashBefore, restored.ComputeRunHash());
        Assert.Equal(pristineRun.State.Deck.Select(c => c.Id), restored.State.Deck.Select(c => c.Id));

        restored.SelectMapNode(restored.GetSelectableNodeIds()[0]);
        Assert.Equal("enemy_02_gatekeeper", restored.ActiveCombat!.GetSnapshot().Enemies[0].Definition.Id);

        // Backward compatibility: an older snapshot JSON without the two new fields loads as false.
        string legacyJson = Regex.Replace(json, "^\\s*\"(borrowedToolsActive|forceOpeningGatekeeper)\":\\s*(true|false),?\\r?\\n", string.Empty, RegexOptions.Multiline);
        var legacy = RunStateSerializer.Deserialize(legacyJson);
        Assert.False(legacy.BorrowedToolsActive);
        Assert.False(legacy.ForceOpeningGatekeeper);
    }

    [Fact]
    public void BorrowTools_DoesNotOverwriteLoadoutCards_AndSkipsGatekeeperForceAfterFirstCompletedRun()
    {
        var (starter, merged, qc, sj, enemies, kungFus, encounters) = LoadAll();
        var meta = new MetaSaveData();
        meta.Codex.UnlockedCardIds.Add("sj_modao");
        meta.ActiveLoadout.ReplacedCardIds.Add("sj_modao");

        var run = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        run.StartNewRunWithMeta(271828UL, meta, starter, archetypeOverride: "QINGCHENG", borrowTools: true);

        Assert.Equal("sj_modao", run.State.Deck[0].Id);
        Assert.DoesNotContain(run.State.Deck, c => c.Id == "base_strike");
        Assert.Contains(run.State.Deck, c => c.Id == "sj_qiaomen");
        Assert.Contains(run.State.Deck, c => c.Id == "sj_biandan");
        Assert.Contains(run.State.Deck, c => c.Id == "sj_lingtou");
        Assert.Equal(10, run.State.Deck.Count);

        // Default borrowTools=false keeps legacy behavior exactly.
        var legacyRun = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        legacyRun.StartNewRunWithMeta(271828UL, new MetaSaveData(), starter, archetypeOverride: "QINGCHENG");
        Assert.False(legacyRun.State.BorrowedToolsActive);
        Assert.False(legacyRun.State.ForceOpeningGatekeeper);
        Assert.Equal(4, legacyRun.State.Deck.Count(c => c.Id == "base_strike"));

        // Completed runs do not force the gatekeeper but still record the borrowed opening.
        var veteranMeta = new MetaSaveData();
        veteranMeta.NarrativeFlags.CompletedRuns = 2;
        var veteranRun = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        veteranRun.StartNewRunWithMeta(161803UL, veteranMeta, starter, archetypeOverride: "QINGCHENG", borrowTools: true);
        Assert.True(veteranRun.State.BorrowedToolsActive);
        Assert.False(veteranRun.State.ForceOpeningGatekeeper);
    }

    [Fact]
    public void CardSynergyAdvisor_GivesHonestRoleAndResourceHints()
    {
        var (_, merged, _, _, _, kungFus, _) = LoadAll();

        // CHAINER without openers in deck.
        var empty = MakeState(merged, kungFus, Array.Empty<string>());
        Assert.Equal("牌库暂无起手牌，需先补起手", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_biandan"], empty));

        // CHAINER with existing openers.
        var withOpeners = MakeState(merged, kungFus, ["sj_qiaomen", "sj_qiaomen"]);
        Assert.Equal("牌库已有 2 张起手可接此招", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_biandan"], withOpeners));

        // Debt consumer without any APPLY_DEBT source in deck takes priority.
        Assert.Equal("当前牌库暂无上欠账手段", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_lingtou"], withOpeners));

        // Debt consumer with a source but no chainer falls through to the FINISHER hint.
        var withDebtSource = MakeState(merged, kungFus, ["sj_modao"]);
        Assert.Equal("尚缺承接牌，暂难触发收势", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_lingtou"], withDebtSource));

        // FINISHER with existing chainer.
        var withChainer = MakeState(merged, kungFus, ["sj_modao", "sj_biandan"]);
        Assert.Equal("已有 1 张承接，可打完整三段", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_lingtou"], withChainer));

        // OPENER without openers in deck; then with openers.
        Assert.Equal("补齐首张起手，开启三段连招", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_qiaomen"], empty));
        Assert.Equal("提升起手上手率，稳固连招", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_qiaomen"], withOpeners));

        // Sword-intent consumer without GAIN_RESOURCE SWORD_INTENT.
        Assert.Equal("当前缺少剑意来源，需搭配蓄意牌", CardSynergyAdvisor.BuildHint(merged.CardsById["qc_guiqiao"], empty));
        var withSwordSource = MakeState(merged, kungFus, ["qc_bajian"]);
        Assert.Equal("尚缺承接牌，暂难触发收势", CardSynergyAdvisor.BuildHint(merged.CardsById["qc_guiqiao"], withSwordSource));

        // Generic APPLY_DEBT skill card.
        Assert.Equal("施加欠账，配合敌方拖欠加息", CardSynergyAdvisor.BuildHint(merged.CardsById["sj_dengzhang"], empty));

        // Every hint across the whole catalog stays short and non-empty.
        var sampleDecks = new[]
        {
            Array.Empty<string>(),
            new[] { "sj_qiaomen", "sj_biandan" },
            new[] { "qc_bajian", "qc_guiqiao" },
        };
        foreach (string[] deckIds in sampleDecks)
        {
            var state = MakeState(merged, kungFus, deckIds);
            foreach (var card in merged.CardsById.Values)
            {
                string hint = CardSynergyAdvisor.BuildHint(card, state);
                Assert.False(string.IsNullOrWhiteSpace(hint), $"Empty hint for {card.Id}");
                Assert.True(hint.Length <= 24, $"Hint for {card.Id} exceeds 24 chars: '{hint}' ({hint.Length}).");
            }
        }
    }

    [Fact]
    public void StoryClueFormatter_HidesRawFlagIds_AndProducesNarrativeForCluesBossesAndEndings()
    {
        var (_, merged, _, _, _, kungFus, _) = LoadAll();
        var state = MakeState(merged, kungFus, ["base_strike"]);

        Assert.Equal("老王铁锤图谱", StoryClueFormatter.FormatFlagName("LAOWANG_CLUE_1"));
        Assert.Equal("墙缝旧欠条", StoryClueFormatter.FormatFlagName("LEDGER_EXTRA_POSTURE_BREAK"));
        string unknown = StoryClueFormatter.FormatFlagName("SOME_FUTURE_FLAG");
        Assert.False(string.IsNullOrWhiteSpace(unknown));
        Assert.DoesNotMatch(new Regex("[A-Za-z_]{4,}"), unknown);

        Assert.Equal(
            "老王铁锤图谱 · 墙缝旧欠条",
            StoryClueFormatter.FormatFlagsSummary(["LAOWANG_CLUE_1", "LEDGER_EXTRA_POSTURE_BREAK"]));
        Assert.Equal(string.Empty, StoryClueFormatter.FormatFlagsSummary(Array.Empty<string>()));
        Assert.Equal(string.Empty, StoryClueFormatter.FormatFlagsSummary(null!));

        var noFlags = new HashSet<string>(StringComparer.Ordinal);
        var withClue = new HashSet<string>(StringComparer.Ordinal) { "LAOWANG_CLUE_1" };

        string gatekeeper = StoryClueFormatter.GetCombatIntroBark("enemy_02_gatekeeper", noFlags, false);
        Assert.Contains("手印", gatekeeper);
        Assert.Contains("老王", gatekeeper);
        Assert.Contains("手印", StoryClueFormatter.GetCombatIntroBark("enemy_02_gatekeeper", noFlags, true));

        string puppetNoClue = StoryClueFormatter.GetCombatIntroBark("enemy_04_wooden_puppet", noFlags, false);
        Assert.False(string.IsNullOrWhiteSpace(puppetNoClue));
        Assert.DoesNotContain("老王", puppetNoClue);
        string puppetClue = StoryClueFormatter.GetCombatIntroBark("enemy_04_wooden_puppet", withClue, false);
        Assert.Contains("老王", puppetClue);
        Assert.Contains("凹痕", puppetClue);

        string qingfengNoClue = StoryClueFormatter.GetCombatIntroBark("boss_08_qingfeng", noFlags, false);
        Assert.Contains("王某的八百文，昨天便划了", qingfengNoClue);
        Assert.DoesNotContain("印台缺口", qingfengNoClue);
        string qingfengClue = StoryClueFormatter.GetCombatIntroBark("boss_08_qingfeng", withClue, false);
        Assert.Contains("王某的八百文，昨天便划了", qingfengClue);
        Assert.Contains("印台缺口", qingfengClue);

        string xuanjizi = StoryClueFormatter.GetCombatIntroBark("boss_09_xuanjizi", noFlags, false);
        Assert.Contains("工名", xuanjizi);
        Assert.Contains("星图", xuanjizi);

        Assert.Equal(string.Empty, StoryClueFormatter.GetCombatIntroBark("enemy_01_sword_boy", noFlags, false));

        // Ending narrative: defeat with clue, defeat without clue, victory with clue.
        state.StoryFlags.Add("LAOWANG_CLUE_1");
        SetPhase(state, RunPhase.Defeat);
        string defeatWithClue = StoryClueFormatter.GetRunEndNarrative(state);
        Assert.Contains("锤子找回来了，半块硬饼还在布里", defeatWithClue);
        Assert.DoesNotMatch(new Regex("[A-Za-z_]{4,}"), defeatWithClue);

        state.StoryFlags.Clear();
        SetPhase(state, RunPhase.Defeat);
        string defeatPlain = StoryClueFormatter.GetRunEndNarrative(state);
        Assert.False(string.IsNullOrWhiteSpace(defeatPlain));
        Assert.DoesNotContain("锤子找回来了", defeatPlain);

        state.StoryFlags.Add("LAOWANG_CLUE_1");
        SetPhase(state, RunPhase.Victory);
        string victory = StoryClueFormatter.GetRunEndNarrative(state);
        Assert.Contains("青城", victory);
        Assert.Contains("盖印凭据", victory);
        Assert.Contains("三两四钱", victory);
        Assert.DoesNotMatch(new Regex("[A-Za-z_]{4,}"), victory);
    }

    [Fact]
    public void Act1EncountersJson_MuteBoyDoesNotSpeak_AndIdsConditionsOutcomesStayIntact()
    {
        string dir = ResolveDataDir();
        string raw = File.ReadAllText(Path.Combine(dir, "encounters_act1.json"));
        var catalog = EncounterDataLoader.LoadFromJson(raw);
        Assert.Equal(6, catalog.EncountersById.Count);

        var tea = catalog.EncountersById["enc_01_tea_stall"];
        Assert.Contains("哑巴道童", tea.NormalText);
        Assert.Contains("木牌", tea.NormalText);
        Assert.DoesNotContain("道童：", tea.NormalText);
        Assert.DoesNotContain("：“", tea.NormalText);
        Assert.NotEqual(tea.NormalText, tea.CorruptedText);
        Assert.Equal(["drink_tea", "plain_water", "flip_table"], tea.Options.Select(o => o.Id).ToArray());
        Assert.Equal(20, tea.Options[0].Outcome.HpDelta);
        Assert.Equal(10, tea.Options[0].Outcome.InsightDelta);
        Assert.Equal("pol_whisper", tea.Options[0].Outcome.InjectCardId);
        Assert.Equal("HAS_COMMONER_OR_INSIGHT_60", tea.Options[2].Condition);
        Assert.Equal(45, tea.Options[2].Outcome.SilverDelta);
        Assert.Equal(-4, tea.Options[2].Outcome.InsightDelta);

        var shed = catalog.EncountersById["enc_02_collapsed_shed"];
        Assert.Equal(InkScrollMapGenerator.LaoWangHammerTag, shed.SpecialTag);
        Assert.Contains("缺口", shed.NormalText);
        Assert.Contains("蓝布袖", shed.NormalText);
        Assert.Equal(["search_clues", "take_tools", "record_ledger"], shed.Options.Select(o => o.Id).ToArray());
        Assert.Equal("LAOWANG_CLUE_1", shed.Options[0].Outcome.AddStoryFlag);
        Assert.Equal(4, shed.Options[0].Outcome.MaxHpDelta);
        Assert.Equal(8, shed.Options[0].Outcome.InsightDelta);
        Assert.Equal(30, shed.Options[2].Outcome.SilverDelta);
        Assert.Equal("HAS_LAOWANG_FLAG_OR_COMMONER", shed.Options[2].Condition);

        var swordsman = catalog.EncountersById["enc_03_wounded_swordsman"];
        Assert.Contains("代价", swordsman.NormalText);
        Assert.Equal(["inherit_ultimate", "demand_fee", "mercy_kill"], swordsman.Options.Select(o => o.Id).ToArray());
        Assert.Equal("enemy_01_sword_boy", swordsman.Options[2].Outcome.TriggerAmbushEnemyId);
        Assert.Equal(70, swordsman.Options[1].Outcome.SilverDelta);

        var wall = catalog.EncountersById["enc_06_wall_iou"];
        Assert.Contains("三两四钱", wall.NormalText);
        Assert.Contains("落款", wall.NormalText);
        Assert.Equal(["compare_iou", "burn_iou"], wall.Options.Select(o => o.Id).ToArray());
        Assert.Equal("LEDGER_EXTRA_POSTURE_BREAK", wall.Options[0].Outcome.AddStoryFlag);
        Assert.Equal(15, wall.Options[0].Outcome.CombatInsightDelta);
        Assert.Equal(10, wall.Options[0].Outcome.InsightDelta);
    }

    private static void SetPhase(RunState state, RunPhase phase)
    {
        var prop = typeof(RunState).GetProperty(nameof(RunState.Phase))!;
        prop.SetValue(state, phase);
    }
}
