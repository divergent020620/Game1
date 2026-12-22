using System.Security.Cryptography;
using System.Text;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Simulation;

public sealed record BotBuildReport(
    string BuildName,
    int Runs,
    int Wins,
    int Losses,
    int Timeouts,
    double AverageTurns,
    int CrashCount,
    int InfiniteLoopCount,
    string SummaryHash);

public sealed record BotSuiteReport(
    ulong MasterSeed,
    int TotalRuns,
    int TotalCrashes,
    int TotalInfiniteLoops,
    IReadOnlyList<BotBuildReport> Builds,
    string SuiteSummaryHash);

/// <summary>
/// Deterministic headless combat bot runner for Sprint 3 stress verification.
/// Simulates QingCheng (low/high insight) and Commoner (low/high insight) sample builds
/// across varied enemy formations and computes canonical SHA-256 summary hashes.
/// </summary>
public static class CombatBotRunner
{
    public const int DefaultMaxTurnsPerCombat = 50;
    public const int DefaultMaxPlaysPerTurn = 32;

    private sealed record BuildConfig(
        string Name,
        IReadOnlyList<string> DeckCardIds,
        string MainKungFuId,
        string? SubKungFuId,
        string UltimateCardId,
        int InitialInsight);

    public static BotSuiteReport RunSuite(
        ulong masterSeed,
        int totalRuns,
        CardCatalog mergedCards,
        CardCatalog qingChengCards,
        CardCatalog commonerCards,
        EnemyCatalog enemies,
        KungFuCatalog kungFus,
        int maxTurnsPerCombat = DefaultMaxTurnsPerCombat,
        int maxPlaysPerTurn = DefaultMaxPlaysPerTurn)
    {
        ArgumentNullException.ThrowIfNull(mergedCards);
        ArgumentNullException.ThrowIfNull(qingChengCards);
        ArgumentNullException.ThrowIfNull(commonerCards);
        ArgumentNullException.ThrowIfNull(enemies);
        ArgumentNullException.ThrowIfNull(kungFus);
        if (totalRuns < 1) throw new ArgumentOutOfRangeException(nameof(totalRuns), "totalRuns must be >= 1.");
        if (maxTurnsPerCombat < 1) throw new ArgumentOutOfRangeException(nameof(maxTurnsPerCombat));
        if (maxPlaysPerTurn < 1) throw new ArgumentOutOfRangeException(nameof(maxPlaysPerTurn));

        var qcStarter = qingChengCards.StarterDeckCardIds.Count > 0
            ? qingChengCards.StarterDeckCardIds
            : qingChengCards.CardsById.Keys.Take(12).ToArray();
        var sjStarter = commonerCards.StarterDeckCardIds.Count > 0
            ? commonerCards.StarterDeckCardIds
            : commonerCards.CardsById.Keys.Take(12).ToArray();

        var builds = new[]
        {
            new BuildConfig("qingcheng_low", qcStarter, "kf_zixia", "kf_songtao", "qc_wanjian", 0),
            new BuildConfig("qingcheng_high", qcStarter, "kf_zixia", "kf_songtao", "qc_wanjian", 65),
            new BuildConfig("commoner_low", sjStarter, "kf_suanpan", "kf_jiaofu", "sj_zongqingsuan", 0),
            new BuildConfig("commoner_high", sjStarter, "kf_yanhuo", "kf_suanpan", "sj_zongqingsuan", 65),
        };

        var enemyList = enemies.EnemiesById.Values.OrderBy(e => e.Id, StringComparer.Ordinal).ToArray();
        if (enemyList.Length == 0)
            throw new InvalidOperationException("EnemyCatalog must contain at least one enemy.");

        var formations = new List<EnemyDefinition[]>();
        foreach (var e in enemyList)
        {
            formations.Add([e]);
        }
        if (enemyList.Length >= 2)
        {
            formations.Add([enemyList[0], enemyList[1]]);
        }

        var reports = new List<BotBuildReport>(builds.Length);
        int baseCount = totalRuns / builds.Length;
        int remainder = totalRuns % builds.Length;
        int globalRunIndex = 0;

        using var suiteStream = new MemoryStream();
        using (var suiteWriter = new BinaryWriter(suiteStream, Encoding.UTF8, leaveOpen: true))
        {
            suiteWriter.Write(masterSeed);
            suiteWriter.Write(totalRuns);

            for (int b = 0; b < builds.Length; b++)
            {
                int runsForBuild = baseCount + (b < remainder ? 1 : 0);
                var report = RunBuild(
                    builds[b],
                    masterSeed,
                    runsForBuild,
                    ref globalRunIndex,
                    mergedCards,
                    enemies,
                    kungFus,
                    formations,
                    maxTurnsPerCombat,
                    maxPlaysPerTurn);
                reports.Add(report);

                suiteWriter.Write(report.BuildName);
                suiteWriter.Write(report.Runs);
                suiteWriter.Write(report.Wins);
                suiteWriter.Write(report.Losses);
                suiteWriter.Write(report.Timeouts);
                suiteWriter.Write(report.CrashCount);
                suiteWriter.Write(report.InfiniteLoopCount);
                suiteWriter.Write(report.SummaryHash);
            }
        }

        string suiteHash = Convert.ToHexStringLower(SHA256.HashData(suiteStream.ToArray()));
        return new BotSuiteReport(
            masterSeed,
            totalRuns,
            reports.Sum(r => r.CrashCount),
            reports.Sum(r => r.InfiniteLoopCount),
            reports.AsReadOnly(),
            suiteHash);
    }

    private static BotBuildReport RunBuild(
        BuildConfig config,
        ulong masterSeed,
        int runs,
        ref int globalRunIndex,
        CardCatalog mergedCards,
        EnemyCatalog enemyCatalog,
        KungFuCatalog kungFus,
        IReadOnlyList<EnemyDefinition[]> formations,
        int maxTurnsPerCombat,
        int maxPlaysPerTurn)
    {
        var deck = config.DeckCardIds.Select(id => mergedCards.CardsById[id]).ToArray();
        var mainKfDef = kungFus.KungfusById[config.MainKungFuId];
        var subKfDef = config.SubKungFuId is not null ? kungFus.KungfusById[config.SubKungFuId] : null;
        var ultDef = mergedCards.CardsById[config.UltimateCardId];

        int wins = 0;
        int losses = 0;
        int timeouts = 0;
        int crashes = 0;
        int infiniteLoops = 0;
        long totalTurns = 0;

        using var buildStream = new MemoryStream();
        using (var writer = new BinaryWriter(buildStream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(config.Name);
            writer.Write(runs);

            for (int i = 0; i < runs; i++)
            {
                int runIdx = globalRunIndex++;
                ulong runSeed = unchecked(masterSeed + (ulong)(runIdx + 1) * 0x9E3779B97F4A7C15UL);
                var formation = formations[runIdx % formations.Count];

                try
                {
                    var kf = new KungFuManager();
                    kf.EquipMain(mainKfDef);
                    if (subKfDef is not null) kf.EquipSub(subKfDef);

                    var ult = new UltimateSlotModule();
                    ult.Equip(ultDef);

                    var engine = new CombatEngine();
                    var start = engine.StartCombat(
                        runSeed,
                        deck,
                        formation,
                        playerMaxHp: 60,
                        baseQiPerTurn: 3,
                        cardsPerTurn: 5,
                        initialInsight: config.InitialInsight,
                        insightThreshold: 60,
                        cardCatalog: mergedCards,
                        enemyCatalog: enemyCatalog,
                        kungFuManager: kf,
                        ultimateSlot: ult);

                    if (!start.Accepted)
                    {
                        crashes++;
                        writer.Write(-1);
                        continue;
                    }

                    int turns = 0;
                    bool hitLoopGuard = false;
                    while (turns < maxTurnsPerCombat && engine.GetSnapshot().Outcome == CombatOutcome.Ongoing)
                    {
                        int playsThisTurn = 0;
                        while (engine.GetSnapshot().Outcome == CombatOutcome.Ongoing && engine.GetSnapshot().Phase == CombatPhase.PlayerTurn)
                        {
                            if (playsThisTurn >= maxPlaysPerTurn)
                            {
                                hitLoopGuard = true;
                                break;
                            }

                            var snap = engine.GetSnapshot();
                            int? targetIdx = PickTargetEnemyIndex(snap);

                            // 1) Audit ledger if pollution in hand or grudge full
                            if (snap.Player.LedgerGrudge >= 1
                                && (snap.Hand.Any(c => c.Definition.IsPollution) || snap.Player.LedgerGrudge >= snap.Player.LedgerMaxGrudge))
                            {
                                var audit = engine.AuditLedger();
                                if (audit.Accepted)
                                {
                                    playsThisTurn++;
                                    continue;
                                }
                            }

                            // 2) Cast ultimate if ready and affordable
                            if (snap.UltimateSlot is { IsReady: true } ultSnap && snap.Player.CurrentQi >= ultSnap.Cost)
                            {
                                int? ultTarget = ultSnap.RequiresEnemyTarget ? targetIdx : null;
                                if (!ultSnap.RequiresEnemyTarget || ultTarget.HasValue)
                                {
                                    var cast = engine.CastUltimate(ultTarget);
                                    if (cast.Accepted)
                                    {
                                        playsThisTurn++;
                                        continue;
                                    }
                                }
                            }

                            // 3) Pick best playable card from hand
                            var chosen = PickBestCard(engine, snap, targetIdx);
                            if (chosen is null) break;

                            var view = engine.GetEffectiveCardView(chosen);
                            int? cardTarget = view.RequiresEnemyTarget ? targetIdx : null;
                            var play = engine.PlayCard(chosen.InstanceId, cardTarget);
                            if (!play.Accepted) break;

                            playsThisTurn++;
                        }

                        if (hitLoopGuard)
                        {
                            infiniteLoops++;
                            break;
                        }

                        if (engine.GetSnapshot().Outcome != CombatOutcome.Ongoing) break;

                        var endTurn = engine.EndPlayerTurn();
                        if (!endTurn.Accepted)
                        {
                            crashes++;
                            break;
                        }
                        turns++;
                    }

                    var finalSnap = engine.GetSnapshot();
                    totalTurns += finalSnap.TurnNumber;
                    if (finalSnap.Outcome == CombatOutcome.Victory) wins++;
                    else if (finalSnap.Outcome == CombatOutcome.Defeat) losses++;
                    else timeouts++;

                    writer.Write((int)finalSnap.Outcome);
                    writer.Write(finalSnap.TurnNumber);
                    writer.Write(finalSnap.Player.Hp);
                    writer.Write(engine.ComputeStateHash());
                }
                catch
                {
                    crashes++;
                    writer.Write(-99);
                }
            }
        }

        string buildHash = Convert.ToHexStringLower(SHA256.HashData(buildStream.ToArray()));
        double avgTurns = runs > 0 ? (double)totalTurns / runs : 0.0;
        return new BotBuildReport(config.Name, runs, wins, losses, timeouts, avgTurns, crashes, infiniteLoops, buildHash);
    }

    private static int? PickTargetEnemyIndex(CombatSnapshot snap)
    {
        int bestIndex = -1;
        int lowestHp = int.MaxValue;
        for (int i = 0; i < snap.Enemies.Count; i++)
        {
            var e = snap.Enemies[i];
            if (e.Hp > 0 && e.Hp < lowestHp)
            {
                lowestHp = e.Hp;
                bestIndex = i;
            }
        }
        return bestIndex >= 0 ? bestIndex : null;
    }

    private static CardInstanceSnapshot? PickBestCard(CombatEngine engine, CombatSnapshot snap, int? targetIdx)
    {
        CardInstanceSnapshot? best = null;
        int bestScore = int.MinValue;

        foreach (var card in snap.Hand)
        {
            var view = engine.GetEffectiveCardView(card);
            if (view.Unplayable) continue;
            if (view.Cost > snap.Player.CurrentQi) continue;
            if (view.RequiresEnemyTarget && targetIdx is null) continue;

            int score = 0;
            if (string.Equals(view.CardType, "POWER", StringComparison.OrdinalIgnoreCase)) score += 90;
            if (view.ComboHighlightFinisher) score += 85;
            else if (view.ComboHighlightChainer) score += 75;
            else if (view.ComboHighlightOpener) score += 70;
            if (view.Cost == 0) score += 30;
            if (string.Equals(view.CardType, "ATTACK", StringComparison.OrdinalIgnoreCase)) score += 20;
            else if (string.Equals(view.CardType, "PARRY", StringComparison.OrdinalIgnoreCase)) score += 15;
            else if (string.Equals(view.CardType, "SKILL", StringComparison.OrdinalIgnoreCase)) score += 10;

            if (score > bestScore)
            {
                bestScore = score;
                best = card;
            }
        }

        return best;
    }
}
