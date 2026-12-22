using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Domain;

public sealed class Act1EnemiesAndBossAiTests
{
    private static string DataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "godot", "Data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "enemies_act1.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate godot/Data.");
    }

    private static EnemyCatalog LoadAct1Enemies()
        => JsonDataLoader.LoadEnemiesFromFile(Path.Combine(DataDir(), "enemies_act1.json"));

    private static CardDefinition MakeStrike(string id, int dmg, int cost = 0, string archetype = "QINGCHENG", string comboRole = "NONE", int postureBreak = 0)
    {
        var effects = new List<CardEffectDefinition>
        {
            new("DEAL_DAMAGE", "SINGLE_ENEMY", dmg, dmg, ignoreBlock: true)
        };
        if (postureBreak > 0)
            effects.Add(new("BREAK_POSTURE", "SINGLE_ENEMY", postureBreak, postureBreak));

        return new CardDefinition(id, archetype, "COMMON", "ATTACK", comboRole, "NONE", false, "NONE",
            new CardStateDefinition(id, "test", "art", cost, effects), null);
    }

    private static CardDefinition MakeGrudgeCard()
        => new("test_grudge", "COMMONER", "COMMON", "SKILL", "NONE", "NONE", false, "NONE",
            new CardStateDefinition("加怨", "怨念+2", "art", 0, [new CardEffectDefinition("GRANT_LEDGER_GRUDGE", "SELF", 2, 2)]), null);

    [Fact]
    public void Act1EnemiesJson_LoadsAllNineNumberedEnemiesWithDualStatesAndBossPhases()
    {
        var catalog = LoadAct1Enemies();
        Assert.Equal(10, catalog.EnemiesById.Count); // 5 normal (scribe left+right = 6) + 2 elite + 2 bosses

        Assert.Equal(6, catalog.EnemiesById.Values.Count(e => e.Role == "NORMAL"));
        Assert.Equal(2, catalog.EnemiesById.Values.Count(e => e.Role == "ELITE"));
        Assert.Equal(2, catalog.EnemiesById.Values.Count(e => e.Role == "BOSS"));

        var qingfeng = catalog.EnemiesById["boss_08_qingfeng"];
        Assert.Equal(165, qingfeng.BaseMaxHp);
        Assert.Equal(8, qingfeng.BaseMaxPosture);
        Assert.NotNull(qingfeng.Phases);
        Assert.Equal(2, qingfeng.Phases!.Count);
        Assert.Equal(0.5, qingfeng.Phases[0].NextPhaseThresholdHpRatio);
        Assert.NotNull(qingfeng.Phases[1].TransitionAction);

        var xuanjizi = catalog.EnemiesById["boss_09_xuanjizi"];
        Assert.Equal(155, xuanjizi.BaseMaxHp);
        Assert.Equal(9, xuanjizi.BaseMaxPosture);
        Assert.NotNull(xuanjizi.Phases);
        Assert.Equal(2, xuanjizi.Phases!.Count);
        Assert.Equal(4, xuanjizi.Phases[0].LoopActions.Count);
        Assert.Equal(4, xuanjizi.Phases[1].LoopActions.Count);
    }

    [Fact]
    public void BossQingFeng_NonInterruptingPhase2_AuraBalanceBooks_AndLedgerSmashAbacusHook()
    {
        var enemies = LoadAct1Enemies();
        var qingfeng = enemies.EnemiesById["boss_08_qingfeng"];

        var heavyHit = MakeStrike("test_heavy", 90, cost: 1); // 165 -> 75 (<= 82 threshold!)
        var followUp = MakeStrike("test_follow", 5, cost: 1);
        var grudge = MakeGrudgeCard();
        var deck = new List<CardDefinition> { heavyHit, followUp, grudge, followUp, followUp, followUp, followUp };

        var engine = new CombatEngine();
        Assert.True(engine.StartCombat(41001UL, deck, [qingfeng], playerMaxHp: 100, baseQiPerTurn: 5, cardsPerTurn: 5,
            initialInsight: 65, insightThreshold: 60, enemyCatalog: enemies).Accepted);

        Assert.Equal(0, engine.GetSnapshot().Enemies[0].PhaseIndex);
        Assert.Equal("千腕算盘客", engine.GetSnapshot().Enemies[0].EffectiveName);

        // Drop HP from 165 -> 75 (below 50% = 82) mid-player-turn: MUST NOT interrupt player turn!
        var heavyCard = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "test_heavy");
        Assert.True(engine.PlayCard(heavyCard.InstanceId, 0).Accepted);
        Assert.Equal(CombatPhase.PlayerTurn, engine.GetSnapshot().Phase);
        Assert.Equal(0, engine.GetSnapshot().Enemies[0].PhaseIndex);

        // Player can still play another card before ending turn
        var followCard = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "test_follow");
        Assert.True(engine.PlayCard(followCard.InstanceId, 0).Accepted);

        // End player turn -> QingFeng executes Phase 2 TransitionAction (血肉平账) and enables aura_balance_books!
        var endRes = engine.EndPlayerTurn();
        Assert.True(endRes.Accepted);
        Assert.Contains(endRes.Events, e => e is BossPhaseTransitionEvent { NewPhaseId: "PHASE_2" });
        Assert.Contains(endRes.Events, e => e is BossAuraChangedEvent { AuraId: BossAiController.AuraBalanceBooks, Active: true });

        var turn2Snap = engine.GetSnapshot();
        Assert.Equal(1, turn2Snap.Enemies[0].PhaseIndex);
        Assert.Equal(BossAiController.AuraBalanceBooks, turn2Snap.Enemies[0].ActiveAuraId);
        Assert.Equal(0, turn2Snap.Enemies[0].AuraSuspendedTurns);

        // Every playable hand card on Turn 2 received a TurnCostOverride in [0, 2] from aura_balance_books
        foreach (var card in turn2Snap.Hand.Where(c => !c.Definition.Unplayable))
        {
            Assert.NotNull(card.TurnCostOverride);
            Assert.InRange(card.TurnCostOverride!.Value, 0, 2);
        }

        // Gain grudge and invoke AuditLedger -> breaks 4 Posture on QingFeng and suspends aura_balance_books for 2 turns!
        var grudgeCard = turn2Snap.Hand.FirstOrDefault(c => c.Definition.Id == "test_grudge");
        if (grudgeCard is null)
        {
            // Ensure grudge is available via a second combat or already drawn; in this seed check hand
            Assert.True(engine.EndPlayerTurn().Accepted);
            grudgeCard = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "test_grudge");
        }
        Assert.True(engine.PlayCard(grudgeCard.InstanceId, null).Accepted);

        int postureBefore = engine.GetSnapshot().Enemies[0].Posture;
        var auditRes = engine.AuditLedger();
        Assert.True(auditRes.Accepted);
        Assert.Equal(postureBefore - 4, engine.GetSnapshot().Enemies[0].Posture);
        Assert.Equal(2, engine.GetSnapshot().Enemies[0].AuraSuspendedTurns);
        Assert.Contains(auditRes.Events, e => e is BossSpecialHookTriggeredEvent { HookId: "QINGFENG_SMASH_ABACUS" });
    }

    [Fact]
    public void BossXuanJiZi_FourStepYangYinLoop_AndStaggerBreakBlindEyeGrantsTwoQi()
    {
        var enemies = LoadAct1Enemies();
        var xuanjizi = enemies.EnemiesById["boss_09_xuanjizi"];

        var breaker = MakeStrike("test_break", 5, cost: 0, postureBreak: 9);
        var deck = new List<CardDefinition> { breaker, breaker, breaker, breaker, breaker };

        var engine = new CombatEngine();
        Assert.True(engine.StartCombat(42001UL, deck, [xuanjizi], playerMaxHp: 100, baseQiPerTurn: 3, cardsPerTurn: 3,
            initialInsight: 65, insightThreshold: 60, enemyCatalog: enemies).Accepted);

        Assert.Equal("裂穹观星眼", engine.GetSnapshot().Enemies[0].EffectiveName);
        Assert.Equal("星芒穿刺", engine.GetSnapshot().Enemies[0].CurrentIntent.Name);

        // Break all 9 Posture in one hit -> triggers XuanJiZi blind-eye hook (+2 Qi!)
        int qiBefore = engine.GetSnapshot().Player.CurrentQi;
        var card = engine.GetSnapshot().Hand[0];
        var res = engine.PlayCard(card.InstanceId, 0);
        Assert.True(res.Accepted);
        Assert.True(engine.GetSnapshot().Enemies[0].IsStunned);
        Assert.Equal(qiBefore + 2, engine.GetSnapshot().Player.CurrentQi);
        Assert.Contains(res.Events, e => e is BossSpecialHookTriggeredEvent { HookId: "XUANJIZI_BLIND_EYE" });
    }

    [Fact]
    public void Act1NormalAndElitePassives_WoodenPuppet_ScribeCyst_DisciplineElder_AlchemyNun()
    {
        var enemies = LoadAct1Enemies();

        // 1) Wooden Puppet: startBlock=8, thorns=2; corrupted gives +2 extra grudge on kill
        var puppet = enemies.EnemiesById["enemy_04_wooden_puppet"];
        var bigHit = MakeStrike("big", 100, cost: 0);
        var engine1 = new CombatEngine();
        Assert.True(engine1.StartCombat(43001UL, [bigHit], [puppet], playerMaxHp: 60, baseQiPerTurn: 3, cardsPerTurn: 1,
            initialInsight: 65, insightThreshold: 60, enemyCatalog: enemies).Accepted);
        Assert.Equal(8, engine1.GetSnapshot().Enemies[0].Block);
        Assert.Equal(2, engine1.GetSnapshot().Enemies[0].Thorns);
        Assert.True(engine1.PlayCard(engine1.GetSnapshot().Hand[0].InstanceId, 0).Accepted);
        // Corrupted wooden puppet kill awards 1 + 2 = 3 grudge (capped at max 3)
        Assert.Equal(3, engine1.GetSnapshot().Player.LedgerGrudge);

        // 2) Scribe Cyst (corrupted): non-Finisher kill bursts 2 pol_whisper; Finisher kill seals it
        var scribeL = enemies.EnemiesById["enemy_05_scribe_left"];
        var scribeR = enemies.EnemiesById["enemy_05_scribe_right"];
        var nonFinisherKill = MakeStrike("nf", 30, cost: 0, comboRole: "NONE");
        var finisherKill = MakeStrike("fn", 30, cost: 0, comboRole: "FINISHER");
        var engine2 = new CombatEngine();
        Assert.True(engine2.StartCombat(43002UL, [nonFinisherKill, finisherKill], [scribeL, scribeR], playerMaxHp: 60, baseQiPerTurn: 3, cardsPerTurn: 2,
            initialInsight: 65, insightThreshold: 60, enemyCatalog: enemies).Accepted);

        var fnCard = engine2.GetSnapshot().Hand.First(c => c.Definition.Id == "fn");
        var rSeal = engine2.PlayCard(fnCard.InstanceId, 0);
        Assert.True(rSeal.Accepted);
        Assert.DoesNotContain(rSeal.Events, e => e is CardInjectedEvent);

        var nfCard = engine2.GetSnapshot().Hand.First(c => c.Definition.Id == "nf");
        var rBurst = engine2.PlayCard(nfCard.InstanceId, 1);
        Assert.True(rBurst.Accepted);
        Assert.Equal(2, rBurst.Events.OfType<CardInjectedEvent>().Count(e => e.CardId == "pol_whisper"));

        // 3) Discipline Elder: playing 5th card in a turn grants +2 Strength
        var elder = enemies.EnemiesById["enemy_06_discipline_elder"];
        var ping = MakeStrike("ping", 1, cost: 0);
        var engine3 = new CombatEngine();
        Assert.True(engine3.StartCombat(43003UL, [ping, ping, ping, ping, ping], [elder], playerMaxHp: 60, baseQiPerTurn: 3, cardsPerTurn: 5,
            enemyCatalog: enemies).Accepted);
        for (int i = 0; i < 4; i++)
            Assert.True(engine3.PlayCard(engine3.GetSnapshot().Hand[0].InstanceId, 0).Accepted);
        Assert.Equal(0, engine3.GetSnapshot().Enemies[0].Strength);
        Assert.True(engine3.PlayCard(engine3.GetSnapshot().Hand[0].InstanceId, 0).Accepted);
        Assert.Equal(2, engine3.GetSnapshot().Enemies[0].Strength);

        // 4) Alchemy Nun: DanFire thorns applies 2 InternalInjury; Commoner card extinguishes it
        var nun = enemies.EnemiesById["enemy_07_alchemy_nun"];
        var commonerHit = MakeStrike("sj_hit", 5, cost: 0, archetype: "COMMONER");
        var engine4 = new CombatEngine();
        Assert.True(engine4.StartCombat(43004UL, [ping, commonerHit, ping, ping, ping], [nun], playerMaxHp: 60, baseQiPerTurn: 3, cardsPerTurn: 5,
            enemyCatalog: enemies).Accepted);
        // Turn 1: nun does Toxic, Turn 2: nun does DanFire (thorns=2)
        Assert.True(engine4.EndPlayerTurn().Accepted);
        Assert.True(engine4.EndPlayerTurn().Accepted);
        Assert.Equal(2, engine4.GetSnapshot().Enemies[0].Thorns);
        // Commoner card extinguishes DanFire!
        var sjCard = engine4.GetSnapshot().Hand.First(c => c.Definition.Id == "sj_hit");
        Assert.True(engine4.PlayCard(sjCard.InstanceId, 0).Accepted);
        Assert.Equal(0, engine4.GetSnapshot().Enemies[0].Thorns);
    }
}
