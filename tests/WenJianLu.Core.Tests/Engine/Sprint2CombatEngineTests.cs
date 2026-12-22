using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Engine;

/// <summary>
/// Sprint 2 combat-engine integration and stress tests. Every scenario drives the real
/// <see cref="CombatEngine"/> through its public API against the repository's
/// <c>godot/Data/cards_sprint2.json</c> and <c>godot/Data/enemies_sprint2.json</c> catalogs.
/// </summary>
public sealed class Sprint2CombatEngineTests
{
    private static readonly CardCatalog CardsCatalog = JsonDataLoader.LoadCardsFromFile(Fixture.DataPath("cards_sprint2.json"));
    private static readonly EnemyCatalog EnemiesCatalog = JsonDataLoader.LoadEnemiesFromFile(Fixture.DataPath("enemies_sprint2.json"));

    // ---- 1. Three-stage combo & sword-intent detonation ----

    [Fact]
    public void ThreeStageCombo_SwordIntentExplosion_AndComboHighlights()
    {
        var engine = new CombatEngine();
        var deck = Deck("qc_bajian", "qc_bajian", "qc_yunlong", "qc_yunlong", "qc_guiqiao", "qc_guiqiao");
        var start = engine.StartCombat(20260201, deck, [Enemy("enemy_qc_sword_boy")], cardsPerTurn: 5,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        Assert.Equal(5, engine.GetSnapshot().Hand.Count);
        Assert.Single(engine.GetSnapshot().DrawPile);

        // Idle: only the opener is highlighted.
        var opener = HandCard(engine, "qc_bajian");
        var openerView = engine.GetEffectiveCardView(opener);
        Assert.Equal("拔剑式", openerView.Name);
        Assert.True(openerView.ComboHighlightOpener);
        Assert.False(engine.GetEffectiveCardView(HandCard(engine, "qc_yunlong")).ComboHighlightChainer);
        Assert.False(engine.GetEffectiveCardView(HandCard(engine, "qc_guiqiao")).ComboHighlightFinisher);

        // Opener: 5 damage, first card of turn draws 1 and grants 1 sword intent.
        var r1 = engine.PlayCard(opener.InstanceId, 0);
        Assert.True(r1.Accepted, r1.RejectionReason);
        var afterOpener = engine.GetSnapshot();
        Assert.Equal(1, afterOpener.Player.SwordIntent);
        Assert.Equal(5, afterOpener.Hand.Count); // played 1, drew 1
        Assert.Empty(afterOpener.DrawPile);
        Assert.Equal(ComboStage.Opened, afterOpener.Combo.Stage);
        Assert.Equal(31, afterOpener.Enemies[0].Hp);
        Assert.Single(r1.Events.OfType<CardDrawnEvent>());
        Assert.Contains(r1.Events.OfType<ResourceChangedEvent>(), e => e.ResourceName == "SWORD_INTENT" && e.Delta == 1 && e.NewValue == 1);
        Assert.True(engine.GetEffectiveCardView(HandCard(engine, "qc_yunlong")).ComboHighlightChainer);
        Assert.False(engine.GetEffectiveCardView(HandCard(engine, "qc_guiqiao")).ComboHighlightFinisher);

        // Chainer: 6 x 2 damage + 1 posture break, stage becomes Chained.
        var r2 = engine.PlayCard(HandCard(engine, "qc_yunlong").InstanceId, 0);
        Assert.True(r2.Accepted, r2.RejectionReason);
        var afterChainer = engine.GetSnapshot();
        Assert.Equal(ComboStage.Chained, afterChainer.Combo.Stage);
        Assert.Equal(1, afterChainer.Combo.ChainCount);
        Assert.Equal(2, afterChainer.Player.CurrentQi);
        Assert.Equal(19, afterChainer.Enemies[0].Hp);
        Assert.Equal(3, afterChainer.Enemies[0].Posture);
        Assert.Equal([6, 6], r2.Events.OfType<DamageDealtEvent>().Select(e => e.RawAmount).ToArray());
        Assert.Contains(r2.Events.OfType<PostureChangedEvent>(), e => e.Delta == -1 && e.CurrentPosture == 3 && e.MaxPosture == 4);
        Assert.True(engine.GetEffectiveCardView(HandCard(engine, "qc_yunlong")).ComboHighlightChainer);
        Assert.True(engine.GetEffectiveCardView(HandCard(engine, "qc_guiqiao")).ComboHighlightFinisher);

        // Finisher: 9 base + 3 per sword-intent stack (1) = 12 damage, then 6 block from the finisher conditional.
        var r3 = engine.PlayCard(HandCard(engine, "qc_guiqiao").InstanceId, 0);
        Assert.True(r3.Accepted, r3.RejectionReason);
        var final = engine.GetSnapshot();
        Assert.Equal(ComboStage.Finished, final.Combo.Stage);
        Assert.Equal(0, final.Player.SwordIntent);
        Assert.Equal(6, final.Player.Block);
        Assert.Equal(1, final.Player.CurrentQi);
        Assert.Equal(7, final.Enemies[0].Hp);
        var finisherDamage = Assert.Single(r3.Events.OfType<DamageDealtEvent>());
        Assert.Equal(12, finisherDamage.RawAmount);
        Assert.Equal(12, finisherDamage.HpLoss);
        Assert.Equal(7, finisherDamage.RemainingHp);
        Assert.Contains(r3.Events.OfType<ResourceChangedEvent>(), e => e.ResourceName == "SWORD_INTENT" && e.Delta == -1 && e.NewValue == 0);
        Assert.Equal(6, Assert.Single(r3.Events.OfType<BlockGainedEvent>()).Amount);
        var comboEvents = engine.AllEvents.OfType<ComboStateChangedEvent>().ToArray();
        Assert.Equal([ComboStage.Opened, ComboStage.Chained, ComboStage.Finished], comboEvents.Select(e => e.CurrentStage).ToArray());
        Assert.Equal([ComboRole.Opener, ComboRole.Chainer, ComboRole.Finisher], comboEvents.Select(e => e.TriggeredRole).ToArray());
        Assert.Equal([0, 1, 0], comboEvents.Select(e => e.ChainCount).ToArray());
    }

    // ---- 2. Soft parry vs HARD, stagger break, vulnerable, stun skip & recovery ----

    [Fact]
    public void SoftParryAgainstHardAttack_GainsSwordIntentAndBreaksPosture()
    {
        var engine = new CombatEngine();
        var start = engine.StartCombat(20260202, Deck("qc_tingfeng"), [Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 1,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        var play = engine.PlayCard(HandCard(engine, "qc_tingfeng").InstanceId);
        Assert.True(play.Accepted, play.RejectionReason);
        Assert.Equal(7, engine.GetSnapshot().Player.Block);
        var stance = Assert.Single(engine.GetSnapshot().Player.ActiveParries);
        Assert.Equal(ParryStyle.Soft, stance.Style);
        Assert.Equal("qc_tingfeng", stance.SourceCardId);
        Assert.Contains(play.Events.OfType<ParryStanceAppliedEvent>(), e => e.ParryStyle == ParryStyle.Soft && e.SourceCardId == "qc_tingfeng");

        var end = engine.EndPlayerTurn();
        Assert.True(end.Accepted, end.RejectionReason);
        var parry = Assert.Single(end.Events.OfType<ParryTriggeredEvent>());
        Assert.Equal(ParryStyle.Soft, parry.ParryStyle);
        Assert.Equal("enemy_qc_wooden_puppet", parry.AttackerId);
        Assert.Equal(0, parry.PostureBroken);
        var hit = Assert.Single(end.Events.OfType<DamageDealtEvent>(), e => e.TargetId == "player");
        Assert.Equal(10, hit.RawAmount);
        Assert.Equal(7, hit.BlockedAmount);
        Assert.Equal(3, hit.HpLoss);
        var intent = Assert.Single(end.Events.OfType<ResourceChangedEvent>(), e => e.ResourceName == "SWORD_INTENT");
        Assert.Equal(2, intent.Delta);
        Assert.Equal(2, intent.NewValue);
        var posture = Assert.Single(end.Events.OfType<PostureChangedEvent>());
        Assert.Equal(-2, posture.Delta);
        Assert.Equal(4, posture.CurrentPosture);
        Assert.Equal(6, posture.MaxPosture);

        var snapshot = engine.GetSnapshot();
        Assert.Equal(2, snapshot.TurnNumber);
        Assert.Equal(57, snapshot.Player.Hp);
        Assert.Equal(0, snapshot.Player.Block);
        Assert.Equal(2, snapshot.Player.SwordIntent);
        Assert.Equal(4, snapshot.Enemies[0].Posture);
        Assert.False(snapshot.Enemies[0].IsStunned);
        Assert.Equal(0, snapshot.Player.LedgerGrudge);
        Assert.Empty(end.Events.OfType<StaggerBreakTriggeredEvent>());
        Assert.Empty(snapshot.Player.ActiveParries); // parry listeners reset at the next player turn
    }

    [Fact]
    public void ZeroPostureStagger_FrontInsertsCancelsIntent_VulnerableFiftyPercent_Grudge_StunSkipsAndRecoversFullPosture()
    {
        var engine = new CombatEngine();
        var strikeTen = TestCard("test_strike_10", 0, DealDamage(10));
        var deck = new[]
        {
            CardsCatalog.CardsById["qc_tingfeng"],
            CardsCatalog.CardsById["qc_tingfeng"],
            CardsCatalog.CardsById["qc_tingfeng"],
            strikeTen,
        };
        var start = engine.StartCombat(20260203, deck, [Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 4,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        for (int i = 0; i < 3; i++)
        {
            var card = engine.GetSnapshot().Hand.First(c => c.Definition.Id == "qc_tingfeng");
            var play = engine.PlayCard(card.InstanceId);
            Assert.True(play.Accepted, play.RejectionReason);
        }
        Assert.Equal(21, engine.GetSnapshot().Player.Block);
        Assert.Equal(3, engine.GetSnapshot().Player.ActiveParries.Count);

        var firstEnd = engine.EndPlayerTurn();
        Assert.True(firstEnd.Accepted, firstEnd.RejectionReason);
        var events = firstEnd.Events.ToList();
        Assert.Equal(3, events.OfType<ParryTriggeredEvent>().Count());
        Assert.Equal(3, events.OfType<ResourceChangedEvent>().Count(e => e.ResourceName == "SWORD_INTENT" && e.Delta == 2));
        var postureEvents = events.OfType<PostureChangedEvent>().ToArray();
        Assert.Equal([-2, -2, -2], postureEvents.Select(e => e.Delta).ToArray());
        Assert.Equal([4, 2, 0], postureEvents.Select(e => e.CurrentPosture).ToArray());
        var stagger = Assert.Single(events.OfType<StaggerBreakTriggeredEvent>());
        Assert.Equal("enemy_qc_wooden_puppet", stagger.EnemyId);
        Assert.Equal("木臂重拍", stagger.CancelledIntentName);
        Assert.Equal(1, stagger.VulnerableTurns);
        // Stagger break is front-inserted right after the posture hit that emptied the pool.
        int lastPostureIndex = events.FindLastIndex(e => e is PostureChangedEvent);
        int staggerIndex = events.FindIndex(e => e is StaggerBreakTriggeredEvent);
        Assert.True(staggerIndex > lastPostureIndex);
        var grudge = Assert.Single(events.OfType<LedgerGrudgeChangedEvent>());
        Assert.Equal((1, 1, "StaggerBreak"), (grudge.Delta, grudge.CurrentGrudge, grudge.Reason));
        var playerHit = Assert.Single(events.OfType<DamageDealtEvent>(), e => e.TargetId == "player");
        Assert.Equal((10, 10, 0), (playerHit.RawAmount, playerHit.BlockedAmount, playerHit.HpLoss));

        var stunnedTurn = engine.GetSnapshot();
        Assert.Equal(2, stunnedTurn.TurnNumber);
        Assert.Equal(60, stunnedTurn.Player.Hp);
        Assert.Equal(0, stunnedTurn.Player.Block);
        Assert.Equal(6, stunnedTurn.Player.SwordIntent);
        Assert.Equal(0, stunnedTurn.Enemies[0].Posture);
        Assert.True(stunnedTurn.Enemies[0].IsStunned);
        Assert.Equal(1, stunnedTurn.Enemies[0].VulnerableTurns);
        Assert.Equal("门户大开 · 眩晕", stunnedTurn.Enemies[0].CurrentIntent.Name);
        Assert.Equal(1, stunnedTurn.Player.LedgerGrudge);

        // +50% external damage while vulnerable: 10 -> 15 raw, then the 4 bone armor absorbs.
        var strike = engine.PlayCard(HandCard(engine, "test_strike_10").InstanceId, 0);
        Assert.True(strike.Accepted, strike.RejectionReason);
        var vulnerableHit = Assert.Single(strike.Events.OfType<DamageDealtEvent>());
        Assert.Equal(15, vulnerableHit.RawAmount);
        Assert.Equal(4, vulnerableHit.BlockedAmount);
        Assert.Equal(11, vulnerableHit.HpLoss);
        Assert.Equal(44, vulnerableHit.RemainingHp);

        var secondEnd = engine.EndPlayerTurn();
        Assert.True(secondEnd.Accepted, secondEnd.RejectionReason);
        Assert.DoesNotContain(secondEnd.Events.OfType<DamageDealtEvent>(), e => e.TargetId == "player");
        Assert.Empty(secondEnd.Events.OfType<ParryTriggeredEvent>());
        var recovered = engine.GetSnapshot();
        Assert.Equal(3, recovered.TurnNumber);
        Assert.Equal(60, recovered.Player.Hp); // the stunned enemy skipped its action
        Assert.False(recovered.Enemies[0].IsStunned);
        Assert.Equal(0, recovered.Enemies[0].VulnerableTurns);
        Assert.Equal(6, recovered.Enemies[0].MaxPosture);
        Assert.Equal(6, recovered.Enemies[0].Posture); // full posture restored on waking
        Assert.Equal(1, recovered.Enemies[0].IntentLoopIndex);
        Assert.Equal("叠甲架势", recovered.Enemies[0].CurrentIntent.Name);
    }

    // ---- 3. Hard parry reflects multi-hit FAST ----

    [Fact]
    public void HardParryReflectsMultiHitFastAttack()
    {
        var engine = new CombatEngine();
        var start = engine.StartCombat(20260204, Deck("qc_jianji"), [Enemy("enemy_qc_sword_boy")], cardsPerTurn: 1,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        var play = engine.PlayCard(HandCard(engine, "qc_jianji").InstanceId);
        Assert.True(play.Accepted, play.RejectionReason);
        Assert.Equal(6, engine.GetSnapshot().Player.Block);
        Assert.Equal(ParryStyle.Hard, Assert.Single(engine.GetSnapshot().Player.ActiveParries).Style);

        var end = engine.EndPlayerTurn();
        Assert.True(end.Accepted, end.RejectionReason);
        var parries = end.Events.OfType<ParryTriggeredEvent>().ToArray();
        Assert.Equal(2, parries.Length);
        Assert.All(parries, p =>
        {
            Assert.Equal(ParryStyle.Hard, p.ParryStyle);
            Assert.Equal("enemy_qc_sword_boy", p.AttackerId);
            Assert.Equal(4, p.CounterDamage);
            Assert.Equal(0, p.PostureBroken);
        });
        var reflected = end.Events.OfType<DamageDealtEvent>().Where(e => e.TargetId == "enemy_qc_sword_boy").ToArray();
        Assert.Equal(2, reflected.Length);
        Assert.All(reflected, h =>
        {
            Assert.Equal("player", h.SourceId);
            Assert.Equal(4, h.RawAmount);
            Assert.Equal(0, h.BlockedAmount);
            Assert.Equal(4, h.HpLoss);
        });
        var playerHits = end.Events.OfType<DamageDealtEvent>().Where(e => e.TargetId == "player").ToArray();
        Assert.Equal(2, playerHits.Length);
        Assert.Equal([4, 4], playerHits.Select(h => h.RawAmount).ToArray());
        Assert.Equal([4, 2], playerHits.Select(h => h.BlockedAmount).ToArray());
        Assert.Equal([0, 2], playerHits.Select(h => h.HpLoss).ToArray());
        Assert.Equal(2, end.Events.OfType<ResourceChangedEvent>().Count(e => e.ResourceName == "SWORD_INTENT" && e.Delta == 1));

        var snapshot = engine.GetSnapshot();
        Assert.Equal(28, snapshot.Enemies[0].Hp);
        Assert.Equal(2, snapshot.Player.SwordIntent);
        Assert.Equal(58, snapshot.Player.Hp);
        Assert.Empty(engine.AllEvents.OfType<CardInjectedEvent>()); // low insight: FAST hits inject no whispers
    }

    // ---- 4. Insight 60 bidirectional switching ----

    [Fact]
    public void InsightCrossingSixtyBidirectional_SwitchesCardsAndEnemy_WithoutFalseStagger()
    {
        var engine = new CombatEngine();
        var gaze = TestCard("test_gaze_4", 0, new CardEffectDefinition("MODIFY_INSIGHT", "SELF", 4, 4));
        var calm = TestCard("test_calm_7", 0, new CardEffectDefinition("MODIFY_INSIGHT", "SELF", -7, -7));
        var deck = new[] { gaze, calm, CardsCatalog.CardsById["qc_bajian"], CardsCatalog.CardsById["sj_chaidao"] };
        var start = engine.StartCombat(20260205, deck, [Enemy("enemy_qc_sword_boy")], cardsPerTurn: 4,
            initialInsight: 58, insightThreshold: 60, cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);

        var before = engine.GetSnapshot();
        Assert.False(before.Player.IsCorruptedTier);
        Assert.Equal(58, before.Player.Insight);
        Assert.Equal("青城闭关剑童", before.Enemies[0].EffectiveName);
        Assert.False(before.Enemies[0].IsCorruptedTier);
        Assert.Equal(4, before.Enemies[0].MaxPosture);
        Assert.Equal(4, before.Enemies[0].Posture);
        Assert.Equal("青城快剑", before.Enemies[0].CurrentIntent.Name);
        var bajianBefore = engine.GetEffectiveCardView(HandCard(engine, "qc_bajian"));
        Assert.Equal("拔剑式", bajianBefore.Name);
        Assert.False(bajianBefore.IsCorrupted);
        Assert.False(bajianBefore.IsPurifyAwakened);
        var chaidaoBefore = engine.GetEffectiveCardView(HandCard(engine, "sj_chaidao"));
        Assert.Equal("柴刀劈硬木", chaidaoBefore.Name);
        Assert.False(chaidaoBefore.IsPurifyAwakened);

        // 58 -> 62: upward crossing.
        var up = engine.PlayCard(HandCard(engine, "test_gaze_4").InstanceId);
        Assert.True(up.Accepted, up.RejectionReason);
        var tierUp = Assert.Single(up.Events.OfType<InsightTierChangedEvent>());
        Assert.Equal((58, 62, 60, true), (tierUp.OldInsight, tierUp.NewInsight, tierUp.Threshold, tierUp.IsCorruptedTier));
        var above = engine.GetSnapshot();
        Assert.Equal(62, above.Player.Insight);
        Assert.True(above.Player.IsCorruptedTier);
        Assert.Equal("剑骨寄生体", above.Enemies[0].EffectiveName);
        Assert.True(above.Enemies[0].IsCorruptedTier);
        Assert.Equal(4, above.Enemies[0].BaseMaxPosture);
        Assert.Equal(3, above.Enemies[0].MaxPosture);
        Assert.Equal(3, above.Enemies[0].Posture); // clamped 4 -> 3, never treated as a break
        Assert.Equal("骨剑连刺", above.Enemies[0].CurrentIntent.Name);
        Assert.False(above.Enemies[0].IsStunned);
        Assert.Equal(0, above.Enemies[0].VulnerableTurns);
        Assert.Equal(0, above.Player.LedgerGrudge);
        Assert.Empty(engine.AllEvents.OfType<StaggerBreakTriggeredEvent>());
        Assert.Empty(up.Events.OfType<PostureChangedEvent>());
        Assert.Empty(up.Events.OfType<LedgerGrudgeChangedEvent>());
        var bajianAbove = engine.GetEffectiveCardView(HandCard(engine, "qc_bajian"));
        Assert.Equal("剥皮引", bajianAbove.Name);
        Assert.True(bajianAbove.IsCorrupted);
        Assert.False(bajianAbove.IsPurifyAwakened);
        var chaidaoAbove = engine.GetEffectiveCardView(HandCard(engine, "sj_chaidao"));
        Assert.Equal("【去魅】顺纹解牛刀", chaidaoAbove.Name);
        Assert.True(chaidaoAbove.IsPurifyAwakened);
        Assert.False(chaidaoAbove.IsCorrupted);

        // 62 -> 55: downward crossing restores the painted state everywhere.
        var down = engine.PlayCard(HandCard(engine, "test_calm_7").InstanceId);
        Assert.True(down.Accepted, down.RejectionReason);
        var tierDown = Assert.Single(down.Events.OfType<InsightTierChangedEvent>());
        Assert.Equal((62, 55, 60, false), (tierDown.OldInsight, tierDown.NewInsight, tierDown.Threshold, tierDown.IsCorruptedTier));
        var below = engine.GetSnapshot();
        Assert.Equal(55, below.Player.Insight);
        Assert.False(below.Player.IsCorruptedTier);
        Assert.Equal("青城闭关剑童", below.Enemies[0].EffectiveName);
        Assert.False(below.Enemies[0].IsCorruptedTier);
        Assert.Equal(4, below.Enemies[0].MaxPosture);
        Assert.Equal(3, below.Enemies[0].Posture); // stays at the previously clamped value, raised max allows refill later
        Assert.Equal("青城快剑", below.Enemies[0].CurrentIntent.Name);
        Assert.False(below.Enemies[0].IsStunned);
        Assert.Empty(engine.AllEvents.OfType<StaggerBreakTriggeredEvent>());
        var bajianBack = engine.GetEffectiveCardView(HandCard(engine, "qc_bajian"));
        Assert.Equal("拔剑式", bajianBack.Name);
        Assert.False(bajianBack.IsCorrupted);
        var chaidaoBack = engine.GetEffectiveCardView(HandCard(engine, "sj_chaidao"));
        Assert.Equal("柴刀劈硬木", chaidaoBack.Name);
        Assert.False(chaidaoBack.IsPurifyAwakened);
    }

    // ---- 5. Market purify awakened cleaver & wage-ledger counterplay ----

    [Fact]
    public void PurifiedCleaverAtHighInsight_IgnoresBlockAndBoneArmor_AndBurnsWhisper()
    {
        var engine = new CombatEngine();
        var start = engine.StartCombat(20260206, Deck("sj_chaidao", "pol_whisper"), [Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 2,
            initialInsight: 60, insightThreshold: 60, cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);

        // Turn 1: whisper leaks 3 piercing (60 -> 57), puppet HARD 10 lands (57 -> 47).
        Assert.True(engine.EndPlayerTurn().Accepted);
        // Turn 2: whisper leaks 3 piercing (47 -> 44), puppet raises 8 block.
        Assert.True(engine.EndPlayerTurn().Accepted);
        var turn3 = engine.GetSnapshot();
        Assert.Equal(3, turn3.TurnNumber);
        Assert.Equal(44, turn3.Player.Hp);
        Assert.Equal(8, turn3.Enemies[0].Block);
        Assert.Equal(4, turn3.Enemies[0].BoneArmor);
        Assert.Equal(55, turn3.Enemies[0].Hp);
        Assert.Equal(6, turn3.Enemies[0].Posture);
        Assert.Contains(turn3.Hand, c => c.Definition.Id == "pol_whisper");

        var chaidao = HandCard(engine, "sj_chaidao");
        var view = engine.GetEffectiveCardView(chaidao);
        Assert.Equal("【去魅】顺纹解牛刀", view.Name);
        Assert.True(view.IsPurifyAwakened);
        Assert.Equal(1, view.Cost);

        var result = engine.PlayCard(chaidao.InstanceId, 0);
        Assert.True(result.Accepted, result.RejectionReason);
        var hit = Assert.Single(result.Events.OfType<DamageDealtEvent>());
        Assert.Equal(9, hit.RawAmount);
        Assert.Equal(0, hit.BlockedAmount); // neither the 8 block nor the 4 bone armor absorbed anything
        Assert.Equal(9, hit.HpLoss);
        Assert.Equal(46, hit.RemainingHp);
        Assert.Equal(8, hit.RemainingBlock);
        var burned = Assert.Single(result.Events.OfType<PollutionBurnedEvent>());
        Assert.Equal("pol_whisper", burned.CardId);
        Assert.Equal("BurnPollution", burned.SourceReason);
        Assert.Contains(result.Events.OfType<PostureChangedEvent>(), e => e.Delta == -2 && e.CurrentPosture == 4);

        var after = engine.GetSnapshot();
        Assert.Equal(46, after.Enemies[0].Hp);
        Assert.Equal(8, after.Enemies[0].Block);
        Assert.Equal(4, after.Enemies[0].BoneArmor);
        Assert.Equal(4, after.Enemies[0].Posture);
        Assert.DoesNotContain(after.Hand, c => c.Definition.Id == "pol_whisper");
        Assert.Contains(after.ExhaustPile, c => c.Definition.Id == "pol_whisper");
    }

    [Fact]
    public void AuditLedger_WithZeroGrudge_IsRejectedWithoutSideEffects()
    {
        var engine = new CombatEngine();
        var deck = Deck("pol_whisper", "pol_madness", "pol_egg", "qc_bajian");
        var start = engine.StartCombat(20260207, deck, [Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 4,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        var snapshot = engine.GetSnapshot();
        Assert.Equal(0, snapshot.Player.LedgerGrudge);
        Assert.False(snapshot.Player.LedgerAuditEmpowerActive);

        AssertRejectedUnchanged(engine, engine.AuditLedger);

        var after = engine.GetSnapshot();
        Assert.Equal(4, after.Hand.Count);
        Assert.Empty(after.ExhaustPile);
        Assert.False(after.Player.LedgerAuditEmpowerActive);
        Assert.Equal(0, after.Player.LedgerGrudge);
        Assert.Empty(engine.AllEvents.OfType<LedgerAuditedEvent>());
        Assert.Empty(engine.AllEvents.OfType<PollutionBurnedEvent>());
    }

    [Fact]
    public void AuditLedger_AfterKill_BurnsAllHandPollution_AndArmsEmpower()
    {
        var engine = new CombatEngine();
        var heavy = TestCard("test_heavy_50", 0, DealDamage(50));
        var deck = new[]
        {
            heavy,
            CardsCatalog.CardsById["pol_whisper"],
            CardsCatalog.CardsById["pol_madness"],
            CardsCatalog.CardsById["pol_egg"],
        };
        var start = engine.StartCombat(20260208, deck, [Enemy("minion_worm_servant"), Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 4,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);

        var kill = engine.PlayCard(HandCard(engine, "test_heavy_50").InstanceId, 0);
        Assert.True(kill.Accepted, kill.RejectionReason);
        var killGrudge = Assert.Single(kill.Events.OfType<LedgerGrudgeChangedEvent>());
        Assert.Equal((1, 1, "EnemyKilled"), (killGrudge.Delta, killGrudge.CurrentGrudge, killGrudge.Reason));
        Assert.Equal(1, engine.GetSnapshot().Player.LedgerGrudge);

        var audit = engine.AuditLedger();
        Assert.True(audit.Accepted, audit.RejectionReason);
        var spent = Assert.Single(audit.Events.OfType<LedgerGrudgeChangedEvent>());
        Assert.Equal((-1, 0, "AuditLedger"), (spent.Delta, spent.CurrentGrudge, spent.Reason));
        var audited = Assert.Single(audit.Events.OfType<LedgerAuditedEvent>());
        Assert.Equal(1, audited.GrudgeSpent);
        Assert.Equal(3, audited.BurnedPollutionCount);
        Assert.Equal(6, audited.BonusTrueDamage);
        Assert.Equal(WageLedgerModule.DefaultAuditBark, audited.BarkText);
        var burned = audit.Events.OfType<PollutionBurnedEvent>().ToArray();
        Assert.Equal(3, burned.Length);
        Assert.Equal(["pol_egg", "pol_madness", "pol_whisper"], burned.Select(e => e.CardId).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.All(burned, e => Assert.Equal("AuditLedger", e.SourceReason));

        var after = engine.GetSnapshot();
        Assert.Equal(0, after.Player.LedgerGrudge);
        Assert.True(after.Player.LedgerAuditEmpowerActive);
        Assert.Empty(after.Hand);
        Assert.Equal(3, after.ExhaustPile.Count);
        Assert.Equal(burned.Select(e => e.CardInstanceId).Order(), after.ExhaustPile.Select(c => c.InstanceId).Order());
        Assert.Equal(CombatOutcome.Ongoing, after.Outcome);
    }

    [Fact]
    public void AuditEmpower_NextAttackIgnoresBlockAndArmor_AddsSixTrueDamage_AndIsConsumed()
    {
        var engine = new CombatEngine();
        var heavy = TestCard("test_heavy_50", 0, DealDamage(50));
        var deck = new[] { heavy, CardsCatalog.CardsById["qc_bajian"] };
        var start = engine.StartCombat(20260209, deck, [Enemy("minion_worm_servant"), Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 2,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        Assert.True(engine.PlayCard(HandCard(engine, "test_heavy_50").InstanceId, 0).Accepted);
        Assert.Equal(1, engine.GetSnapshot().Player.LedgerGrudge);
        var audit = engine.AuditLedger();
        Assert.True(audit.Accepted, audit.RejectionReason);
        Assert.True(engine.GetSnapshot().Player.LedgerAuditEmpowerActive);

        // Enemy phase 1: puppet HARD 10 (60 -> 50). Enemy phase 2: puppet gains 8 block and deals no damage.
        Assert.True(engine.EndPlayerTurn().Accepted);
        Assert.Equal(50, engine.GetSnapshot().Player.Hp);
        Assert.True(engine.EndPlayerTurn().Accepted);
        var turn3 = engine.GetSnapshot();
        Assert.Equal(3, turn3.TurnNumber);
        Assert.Equal(8, turn3.Enemies[1].Block);
        Assert.Equal(4, turn3.Enemies[1].BoneArmor);
        Assert.Equal(55, turn3.Enemies[1].Hp);
        Assert.True(turn3.Player.LedgerAuditEmpowerActive);

        var strike = engine.PlayCard(HandCard(engine, "qc_bajian").InstanceId, 1);
        Assert.True(strike.Accepted, strike.RejectionReason);
        var hits = strike.Events.OfType<DamageDealtEvent>().Where(e => e.TargetId == "enemy_qc_wooden_puppet").ToArray();
        Assert.Equal(2, hits.Length);
        Assert.Equal((5, 0, 5), (hits[0].RawAmount, hits[0].BlockedAmount, hits[0].HpLoss));
        Assert.Equal(8, hits[0].RemainingBlock);
        Assert.Equal((6, 0, 6), (hits[1].RawAmount, hits[1].BlockedAmount, hits[1].HpLoss)); // +6 true damage pulse
        var afterEmpower = engine.GetSnapshot();
        Assert.False(afterEmpower.Player.LedgerAuditEmpowerActive);
        Assert.Equal(44, afterEmpower.Enemies[1].Hp);
        Assert.Equal(8, afterEmpower.Enemies[1].Block);
        Assert.Equal(4, afterEmpower.Enemies[1].BoneArmor);

        // One-shot: the next attack is absorbed by block then bone armor with no bonus pulse.
        var second = engine.PlayCard(HandCard(engine, "test_heavy_50").InstanceId, 1);
        Assert.True(second.Accepted, second.RejectionReason);
        var secondHit = Assert.Single(second.Events.OfType<DamageDealtEvent>());
        Assert.Equal((50, 12, 38, 6), (secondHit.RawAmount, secondHit.BlockedAmount, secondHit.HpLoss, secondHit.RemainingHp));
    }

    // ---- 6. Pollution cards ----

    [Fact]
    public void PollutionCards_DirectPlayIsRejectedWithoutSideEffects()
    {
        var engine = new CombatEngine();
        var deck = Deck("pol_whisper", "pol_madness", "pol_egg");
        var start = engine.StartCombat(20260210, deck, [Enemy("enemy_qc_sword_boy")], cardsPerTurn: 3,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        var snapshot = engine.GetSnapshot();
        Assert.Equal(3, snapshot.Hand.Count);
        foreach (var card in snapshot.Hand)
        {
            var view = engine.GetEffectiveCardView(card);
            Assert.True(view.IsPollution);
            Assert.True(view.Unplayable);
            int instanceId = card.InstanceId;
            AssertRejectedUnchanged(engine, () => engine.PlayCard(instanceId));
            AssertRejectedUnchanged(engine, () => engine.PlayCard(instanceId, 0));
        }
    }

    [Fact]
    public void WhisperAtEndOfTurn_DealsPiercingDamageIgnoringBlock()
    {
        var engine = new CombatEngine();
        var guard = TestCard("test_guard_10", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 10, 10));
        var start = engine.StartCombat(20260211, new[] { CardsCatalog.CardsById["pol_whisper"], guard },
            [Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 2, cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        Assert.True(engine.PlayCard(HandCard(engine, "test_guard_10").InstanceId).Accepted);
        Assert.Equal(10, engine.GetSnapshot().Player.Block);

        var end = engine.EndPlayerTurn();
        Assert.True(end.Accepted, end.RejectionReason);
        var whisperHit = Assert.Single(end.Events.OfType<DamageDealtEvent>(), e => e.SourceId == "pol_whisper");
        Assert.Equal("player", whisperHit.TargetId);
        Assert.Equal((3, 0, 3, 57, 10), (whisperHit.RawAmount, whisperHit.BlockedAmount, whisperHit.HpLoss, whisperHit.RemainingHp, whisperHit.RemainingBlock));
        var enemyHit = Assert.Single(end.Events.OfType<DamageDealtEvent>(), e => e.TargetId == "player" && e.SourceId != "pol_whisper");
        Assert.Equal((10, 10, 0), (enemyHit.RawAmount, enemyHit.BlockedAmount, enemyHit.HpLoss));

        var after = engine.GetSnapshot();
        Assert.Equal(2, after.TurnNumber);
        Assert.Equal(57, after.Player.Hp);
        Assert.Equal(0, after.Player.Block); // block still resets at the next player turn
    }

    [Fact]
    public void LethalWhisperDamage_EndsCombatImmediately_AndTruncatesEggHatch()
    {
        var engine = new CombatEngine();
        var guard = TestCard("test_guard_10", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 10, 10));
        var pain = TestCard("test_pain_1", 0, new CardEffectDefinition("LOSE_HP", "SELF", 1, 1));
        var deck = new[]
        {
            CardsCatalog.CardsById["pol_egg"],
            CardsCatalog.CardsById["pol_whisper"],
            CardsCatalog.CardsById["pol_whisper"],
            guard,
            pain,
        };
        var start = engine.StartCombat(20260212, deck, [Enemy("enemy_qc_sword_boy")], playerMaxHp: 20, cardsPerTurn: 5,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);

        // Turn 1: two whispers deal 6 piercing (20 -> 14); sword boy FAST 4x2 deals 8 (14 -> 6); egg counter 0 -> 1.
        Assert.True(engine.EndPlayerTurn().Accepted);
        var turn2 = engine.GetSnapshot();
        Assert.Equal(2, turn2.TurnNumber);
        Assert.Equal(6, turn2.Player.Hp);
        var egg = Assert.Single(turn2.Hand, c => c.Definition.Id == "pol_egg");
        Assert.Equal(1, egg.RuntimeCounter);
        Assert.Equal(2, turn2.Hand.Count(c => c.Definition.Id == "pol_whisper"));

        // Turn 2: reach 5 HP behind 10 block; the egg would tick to its 2nd held turn at end of turn.
        Assert.True(engine.PlayCard(HandCard(engine, "test_guard_10").InstanceId).Accepted);
        Assert.True(engine.PlayCard(HandCard(engine, "test_pain_1").InstanceId).Accepted);
        var beforeEnd = engine.GetSnapshot();
        Assert.Equal(5, beforeEnd.Player.Hp);
        Assert.Equal(10, beforeEnd.Player.Block);

        var end = engine.EndPlayerTurn();
        Assert.True(end.Accepted, end.RejectionReason);
        var whisperHits = end.Events.OfType<DamageDealtEvent>().ToArray();
        Assert.Equal(2, whisperHits.Length);
        Assert.All(whisperHits, h =>
        {
            Assert.Equal("pol_whisper", h.SourceId);
            Assert.Equal(0, h.BlockedAmount);
        });
        Assert.Equal((3, 3, 2), (whisperHits[0].RawAmount, whisperHits[0].HpLoss, whisperHits[0].RemainingHp));
        Assert.Equal((3, 2, 0), (whisperHits[1].RawAmount, whisperHits[1].HpLoss, whisperHits[1].RemainingHp));
        var ended = Assert.IsType<CombatEndedEvent>(end.Events.Last());
        Assert.Equal(CombatOutcome.Defeat, ended.Outcome);
        Assert.Empty(end.Events.OfType<EnemySpawnedEvent>());
        Assert.Empty(end.Events.OfType<TurnEndedEvent>());
        Assert.DoesNotContain(end.Events.OfType<CardZoneChangedEvent>(), e => e.FromZone == CardZone.Hand);

        var after = engine.GetSnapshot();
        Assert.Equal(CombatOutcome.Defeat, after.Outcome);
        Assert.Equal(CombatPhase.Ended, after.Phase);
        Assert.Equal(2, after.TurnNumber);
        Assert.Equal(0, after.Player.Hp);
        Assert.Equal(10, after.Player.Block);
        Assert.Single(after.Enemies);
        var eggAfter = Assert.Single(after.Hand, c => c.Definition.Id == "pol_egg");
        Assert.Equal(1, eggAfter.RuntimeCounter); // egg loop never ran
        Assert.DoesNotContain(after.ExhaustPile, c => c.Definition.Id == "pol_egg");
    }

    [Fact]
    public void EggHatchesAfterTwoTurns_IntoWormServantWithSpawnEvent()
    {
        var engine = new CombatEngine();
        var start = engine.StartCombat(20260213, Deck("pol_egg"), [Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 1,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);

        // Turn 1: egg counter 0 -> 1, retained in hand; puppet HARD 10 (60 -> 50).
        Assert.True(engine.EndPlayerTurn().Accepted);
        var turn2 = engine.GetSnapshot();
        Assert.Equal(2, turn2.TurnNumber);
        Assert.Equal(1, Assert.Single(turn2.Hand, c => c.Definition.Id == "pol_egg").RuntimeCounter);
        Assert.Equal(50, turn2.Player.Hp);
        Assert.Single(turn2.Enemies);

        // Turn 2: egg counter 1 -> 2 -> hatch into a 15-HP worm servant.
        var end = engine.EndPlayerTurn();
        Assert.True(end.Accepted, end.RejectionReason);
        var spawned = Assert.Single(end.Events.OfType<EnemySpawnedEvent>());
        Assert.Equal(("minion_worm_servant", "minion_worm_servant", 15, "EggHatch"), (spawned.EnemyId, spawned.DefinitionId, spawned.MaxHp, spawned.Reason));
        var eggMove = Assert.Single(end.Events.OfType<CardZoneChangedEvent>(), e => e.CardId == "pol_egg" && e.ToZone == CardZone.ExhaustPile);
        Assert.Equal((CardZone.Hand, "EggHatch"), (eggMove.FromZone, eggMove.Reason));
        Assert.Contains(end.Events.OfType<EnemyIntentDeclaredEvent>(), e => e.EnemyId == "minion_worm_servant" && e.IntentName == "啃噬" && e.Style == "FAST");

        var after = engine.GetSnapshot();
        Assert.Equal(3, after.TurnNumber);
        Assert.Equal(2, after.Enemies.Count);
        var worm = Assert.Single(after.Enemies, e => e.EnemyId == "minion_worm_servant");
        Assert.Equal((15, 15, 2, "虫侍"), (worm.Hp, worm.MaxHp, worm.Posture, worm.EffectiveName));
        Assert.Empty(after.Hand);
        Assert.Contains(after.ExhaustPile, c => c.Definition.Id == "pol_egg");
        Assert.Equal(46, after.Player.Hp); // turn 2 enemy phase: puppet raises block; the hatched worm bites for 4
    }

    [Fact]
    public void MadnessIsRetainedInHandAtEndOfTurn_UntilBurnedByAuditLedger()
    {
        var engine = new CombatEngine();
        var heavy = TestCard("test_heavy_50", 0, DealDamage(50));
        var deck = new[] { heavy, CardsCatalog.CardsById["pol_madness"] };
        var start = engine.StartCombat(20260214, deck, [Enemy("minion_worm_servant"), Enemy("enemy_qc_wooden_puppet")], cardsPerTurn: 2,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        Assert.True(engine.PlayCard(HandCard(engine, "test_heavy_50").InstanceId, 0).Accepted);
        int madnessId = HandCard(engine, "pol_madness").InstanceId;

        var end = engine.EndPlayerTurn();
        Assert.True(end.Accepted, end.RejectionReason);
        var turn2 = engine.GetSnapshot();
        Assert.Equal(2, turn2.TurnNumber);
        Assert.Contains(turn2.Hand, c => c.InstanceId == madnessId && c.Definition.Id == "pol_madness");
        Assert.DoesNotContain(turn2.DiscardPile, c => c.InstanceId == madnessId);
        Assert.DoesNotContain(turn2.ExhaustPile, c => c.InstanceId == madnessId);
        Assert.DoesNotContain(end.Events.OfType<CardZoneChangedEvent>(), e => e.CardInstanceId == madnessId && e.Reason == "EndTurn");
        Assert.Equal(50, turn2.Player.Hp); // puppet struck for 10; retained madness caused no end-of-turn damage

        var audit = engine.AuditLedger();
        Assert.True(audit.Accepted, audit.RejectionReason);
        var burned = Assert.Single(audit.Events.OfType<PollutionBurnedEvent>());
        Assert.Equal((madnessId, "pol_madness", "AuditLedger"), (burned.CardInstanceId, burned.CardId, burned.SourceReason));
        var after = engine.GetSnapshot();
        Assert.DoesNotContain(after.Hand, c => c.InstanceId == madnessId);
        Assert.Contains(after.ExhaustPile, c => c.InstanceId == madnessId);
    }

    // ---- 7. Priority & dual-state validation ----

    [Fact]
    public void KillingLastEnemyWhilePostureWouldZero_PrioritizesDeathGrudgeAndVictory_WithoutStagger()
    {
        var engine = new CombatEngine();
        var start = engine.StartCombat(20260215, Deck("qc_yunlong"), [Enemy("minion_worm_servant")], cardsPerTurn: 1,
            initialInsight: 60, insightThreshold: 60, cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        var view = engine.GetEffectiveCardView(HandCard(engine, "qc_yunlong"));
        Assert.Equal("逆骨三错", view.Name);
        Assert.True(view.IsCorrupted);

        // 逆骨三错 unchained: 8 x 2 (kills the 15-HP worm) then BREAK_POSTURE 2 (would zero its 2 posture).
        var result = engine.PlayCard(HandCard(engine, "qc_yunlong").InstanceId, 0);
        Assert.True(result.Accepted, result.RejectionReason);
        var events = result.Events.ToList();
        int grudgeIndex = events.FindIndex(e => e is LedgerGrudgeChangedEvent g && g.Reason == "EnemyKilled");
        int endedIndex = events.FindIndex(e => e is CombatEndedEvent c && c.Outcome == CombatOutcome.Victory);
        Assert.True(grudgeIndex >= 0);
        Assert.True(endedIndex > grudgeIndex);
        Assert.Empty(events.OfType<StaggerBreakTriggeredEvent>());
        Assert.Empty(events.OfType<PostureChangedEvent>());
        Assert.DoesNotContain(events.OfType<LedgerGrudgeChangedEvent>(), e => e.Reason == "StaggerBreak");

        var snapshot = engine.GetSnapshot();
        Assert.Equal(CombatOutcome.Victory, snapshot.Outcome);
        Assert.Equal(CombatPhase.Ended, snapshot.Phase);
        Assert.Equal(0, snapshot.Enemies[0].Hp);
        Assert.Equal(2, snapshot.Enemies[0].Posture); // the queued break never ran on the dead enemy
        Assert.False(snapshot.Enemies[0].IsStunned);
        Assert.Equal(1, snapshot.Player.LedgerGrudge);
    }

    [Fact]
    public void StartCombat_RejectsInvalidAltStates()
    {
        var negativeCostAlt = new CardDefinition("bad_alt_cost", "NONE", "COMMON", "ATTACK", "NONE", "NONE", false, "CORRUPT",
            new CardStateDefinition("ok", "", "", 0, [DealDamage(5)]),
            new CardStateDefinition("alt", "", "", -1, [DealDamage(9)]));
        var unknownOpAlt = new CardDefinition("bad_alt_op", "NONE", "COMMON", "ATTACK", "NONE", "NONE", false, "CORRUPT",
            new CardStateDefinition("ok", "", "", 0, [DealDamage(5)]),
            new CardStateDefinition("alt", "", "", 0, [new CardEffectDefinition("UNKNOWN_ALT_OP", "SINGLE_ENEMY", 5, 5)]));
        var negativeBaseAlt = new CardDefinition("bad_alt_base", "NONE", "COMMON", "ATTACK", "NONE", "NONE", false, "CORRUPT",
            new CardStateDefinition("ok", "", "", 0, [DealDamage(5)]),
            new CardStateDefinition("alt", "", "", 0, [DealDamage(-3)]));

        foreach (var bad in new[] { negativeCostAlt, unknownOpAlt, negativeBaseAlt })
        {
            var engine = new CombatEngine();
            var result = engine.StartCombat(1, [bad], [Enemy("enemy_qc_sword_boy")],
                cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
            Assert.False(result.Accepted);
            Assert.Equal("Invalid card or enemy definition.", result.RejectionReason);
            Assert.Empty(result.Events);
            Assert.Empty(engine.AllEvents);
            Assert.Throws<InvalidOperationException>(() => engine.GetSnapshot());
        }
    }

    [Fact]
    public void PlayCard_AtHighInsight_ValidatesAltStateCostAndTarget()
    {
        // Normal face: cost 0, self-only block. Alt face: cost 2, single-enemy attack.
        var dual = new CardDefinition("test_dual", "NONE", "COMMON", "ATTACK", "NONE", "NONE", false, "CORRUPT",
            new CardStateDefinition("画皮式", "", "", 0, [new CardEffectDefinition("GAIN_BLOCK", "SELF", 5, 5)]),
            new CardStateDefinition("异化式", "", "", 2, [DealDamage(9)]));

        var low = new CombatEngine();
        Assert.True(low.StartCombat(20260216, [dual], [Enemy("enemy_qc_sword_boy")], cardsPerTurn: 1, initialInsight: 0,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog).Accepted);
        var lowView = low.GetEffectiveCardView(HandCard(low, "test_dual"));
        Assert.Equal((0, false, false), (lowView.Cost, lowView.RequiresEnemyTarget, lowView.IsCorrupted));
        var lowPlay = low.PlayCard(HandCard(low, "test_dual").InstanceId);
        Assert.True(lowPlay.Accepted, lowPlay.RejectionReason);
        Assert.Equal(0, Assert.Single(lowPlay.Events.OfType<CardPlayedEvent>()).CostPaid);
        Assert.Equal(5, low.GetSnapshot().Player.Block);
        Assert.Equal(3, low.GetSnapshot().Player.CurrentQi);
        Assert.Equal(36, low.GetSnapshot().Enemies[0].Hp);

        var high = new CombatEngine();
        Assert.True(high.StartCombat(20260216, [dual], [Enemy("enemy_qc_sword_boy")], cardsPerTurn: 1, initialInsight: 60,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog).Accepted);
        var highView = high.GetEffectiveCardView(HandCard(high, "test_dual"));
        Assert.Equal((2, true, true), (highView.Cost, highView.RequiresEnemyTarget, highView.IsCorrupted));
        int highId = HandCard(high, "test_dual").InstanceId;
        var missingTarget = high.PlayCard(highId);
        Assert.False(missingTarget.Accepted);
        Assert.Equal("A living enemy target is required.", missingTarget.RejectionReason);
        AssertRejectedUnchanged(high, () => high.PlayCard(highId));
        AssertRejectedUnchanged(high, () => high.PlayCard(highId, -1));
        AssertRejectedUnchanged(high, () => high.PlayCard(highId, 1));
        var highPlay = high.PlayCard(highId, 0);
        Assert.True(highPlay.Accepted, highPlay.RejectionReason);
        Assert.Equal(2, Assert.Single(highPlay.Events.OfType<CardPlayedEvent>()).CostPaid);
        Assert.Equal(1, high.GetSnapshot().Player.CurrentQi);
        Assert.Equal(0, high.GetSnapshot().Player.Block);
        Assert.Equal(27, high.GetSnapshot().Enemies[0].Hp);

        var poor = new CombatEngine();
        Assert.True(poor.StartCombat(20260216, [dual], [Enemy("enemy_qc_sword_boy")], baseQiPerTurn: 1, cardsPerTurn: 1,
            initialInsight: 60, cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog).Accepted);
        int poorId = HandCard(poor, "test_dual").InstanceId;
        var insufficient = poor.PlayCard(poorId, 0);
        Assert.False(insufficient.Accepted);
        Assert.Equal("Insufficient qi.", insufficient.RejectionReason);
        Assert.Empty(insufficient.Events);
        AssertRejectedUnchanged(poor, () => poor.PlayCard(poorId, 0));
    }

    // ---- 8. Deterministic double-run reproducibility ----

    [Fact]
    public void DeterministicDoubleRun_ComplexSprint2Sequence_MatchesEventsAndHashes()
    {
        var first = RunComplexSequence(20260228);
        var second = RunComplexSequence(20260228);

        Assert.Equal(first.Hashes, second.Hashes);
        Assert.Equal(first.Hash, second.Hash);
        Assert.Matches("^[0-9a-f]{64}$", first.Hash);
        Assert.Equal(first.Events, second.Events);

        var events = first.Events;
        var sequences = events.Select(e => e.Sequence).ToArray();
        Assert.Equal(sequences.OrderBy(s => s).ToArray(), sequences);
        Assert.Equal(sequences.Length, sequences.Distinct().Count());

        var tierEvents = events.OfType<InsightTierChangedEvent>().ToArray();
        Assert.True(tierEvents.Length >= 2);
        Assert.Equal((62, 55, false), (tierEvents[0].OldInsight, tierEvents[0].NewInsight, tierEvents[0].IsCorruptedTier));
        Assert.Equal((55, 67, true), (tierEvents[1].OldInsight, tierEvents[1].NewInsight, tierEvents[1].IsCorruptedTier));
        Assert.Contains(events.OfType<ComboStateChangedEvent>(), e => e.CurrentStage == ComboStage.Opened && e.TriggeredRole == ComboRole.Opener);
        Assert.Contains(events.OfType<ComboStateChangedEvent>(), e => e.CurrentStage == ComboStage.Chained && e.TriggeredRole == ComboRole.Chainer);
        Assert.Contains(events.OfType<ComboStateChangedEvent>(), e => e.CurrentStage == ComboStage.Finished && e.TriggeredRole == ComboRole.Finisher);
        Assert.Contains(events.OfType<StaggerBreakTriggeredEvent>(), e => e.EnemyId == "enemy_qc_wooden_puppet#2" && e.CancelledIntentName == "缝合重锤");
        Assert.Contains(events.OfType<CardInjectedEvent>(), e => e.CardId == "pol_whisper" && e.TargetZone == CardZone.DiscardPile);
        Assert.Contains(events.OfType<PollutionBurnedEvent>(), e => e.CardId == "pol_whisper" && e.SourceReason == "BurnPollution");
        Assert.Contains(events.OfType<LedgerAuditedEvent>(), e => e.GrudgeSpent == 1 && e.BurnedPollutionCount == 1);
        Assert.Contains(events.OfType<PollutionBurnedEvent>(), e => e.CardId == "pol_madness" && e.SourceReason == "AuditLedger");
    }

    private static (string[] Hashes, string Hash, List<CombatEvent> Events) RunComplexSequence(ulong seed)
    {
        var flux = new CardDefinition("test_flux_7_12", "NONE", "COMMON", "SKILL", "NONE", "NONE", false, "NONE",
            new CardStateDefinition("flux", "", "", 0,
            [
                new CardEffectDefinition("MODIFY_INSIGHT", "SELF", -7, -7),
                new CardEffectDefinition("MODIFY_INSIGHT", "SELF", 12, 12),
            ]), null);
        // Instance ids are assigned 1..10 in deck order and all 10 cards are drawn into the opening hand.
        var deck = new[]
        {
            CardsCatalog.CardsById["qc_bajian"],     // 1
            CardsCatalog.CardsById["qc_yunlong"],    // 2
            CardsCatalog.CardsById["qc_guiqiao"],    // 3
            CardsCatalog.CardsById["qc_yunlong"],    // 4
            CardsCatalog.CardsById["sj_chaidao"],    // 5
            CardsCatalog.CardsById["sj_chaidao"],    // 6
            flux,                                    // 7
            CardsCatalog.CardsById["pol_whisper"],   // 8
            CardsCatalog.CardsById["pol_madness"],   // 9
            CardsCatalog.CardsById["qc_bajian"],     // 10
        };
        var engine = new CombatEngine();
        var start = engine.StartCombat(seed, deck,
            [Enemy("enemy_qc_wooden_puppet"), Enemy("enemy_qc_wooden_puppet")],
            baseQiPerTurn: 6, cardsPerTurn: 10, initialInsight: 60, insightThreshold: 60,
            cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
        Assert.True(start.Accepted, start.RejectionReason);
        var hashes = new List<string>();

        // Scripted turn 1: full combo on puppet #0, posture stagger on puppet #1, 60-line down/up crossing,
        // ledger audit burning pollution, then an empowered strike on puppet #0.
        AssertAccepted(engine.PlayCard(1, 0)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.PlayCard(2, 0)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.PlayCard(3, 0)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.PlayCard(4, 1)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.PlayCard(5, 1)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.PlayCard(6, 1)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.PlayCard(7)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.AuditLedger()); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.PlayCard(10, 0)); hashes.Add(engine.ComputeStateHash());
        AssertAccepted(engine.EndPlayerTurn()); hashes.Add(engine.ComputeStateHash());

        // Deterministic greedy tail for turns 2..4 so the event stream also covers reshuffles and enemy recovery.
        for (int turn = 0; turn < 3 && engine.GetSnapshot().Outcome == CombatOutcome.Ongoing; turn++)
        {
            int plays = 0;
            while (engine.GetSnapshot().Outcome == CombatOutcome.Ongoing && plays < 20)
            {
                var snapshot = engine.GetSnapshot();
                int? target = FirstLivingEnemyIndex(snapshot);
                CardInstanceSnapshot? next = null;
                EffectiveCardView? nextView = null;
                foreach (var card in snapshot.Hand)
                {
                    var view = engine.GetEffectiveCardView(card);
                    if (view.Unplayable || view.Cost > snapshot.Player.CurrentQi) continue;
                    if (view.RequiresEnemyTarget && target is null) continue;
                    next = card;
                    nextView = view;
                    break;
                }
                if (next is null || nextView is null) break;
                AssertAccepted(engine.PlayCard(next.InstanceId, nextView.RequiresEnemyTarget ? target : null));
                hashes.Add(engine.ComputeStateHash());
                plays++;
            }
            if (engine.GetSnapshot().Outcome != CombatOutcome.Ongoing) break;
            if (engine.GetSnapshot().Player.LedgerGrudge >= 1)
            {
                AssertAccepted(engine.AuditLedger());
                hashes.Add(engine.ComputeStateHash());
            }
            AssertAccepted(engine.EndPlayerTurn());
            hashes.Add(engine.ComputeStateHash());
        }

        return (hashes.ToArray(), engine.ComputeStateHash(), engine.AllEvents.ToArray().ToList());
    }

    // ---- 9. 10,000 random legal Sprint 2 bot actions invariant stress ----

    [Fact]
    public void TenThousandRandomLegalSprint2BotActions_PreserveInvariants()
    {
        var rng = new Random(20260901);
        var flux = new CardDefinition("bot_flux", "NONE", "COMMON", "SKILL", "NONE", "NONE", false, "NONE",
            new CardStateDefinition("flux", "", "", 0,
            [
                new CardEffectDefinition("MODIFY_INSIGHT", "SELF", -7, -7),
                new CardEffectDefinition("MODIFY_INSIGHT", "SELF", 12, 12),
            ]), null);
        var baseDeck = StarterDeckBuilder.BuildStarterDeck(CardsCatalog);
        var chaosDeck = baseDeck.Concat(new[]
        {
            flux,
            CardsCatalog.CardsById["pol_whisper"],
            CardsCatalog.CardsById["pol_madness"],
            CardsCatalog.CardsById["pol_egg"],
        }).ToArray();
        var enemySets = new IReadOnlyList<EnemyDefinition>[]
        {
            [Enemy("enemy_qc_sword_boy")],
            [Enemy("enemy_qc_wooden_puppet")],
            [Enemy("enemy_qc_sword_boy"), Enemy("enemy_qc_wooden_puppet")],
            [Enemy("enemy_qc_sword_boy"), Enemy("enemy_qc_sword_boy")],
        };

        CombatEngine? engine = null;
        int games = 0;
        int chaosGames = 0;
        int totalInjected = 0;
        int totalTierChanges = 0;
        int totalAudits = 0;
        long lastSequence = 0;
        int expectedTotalCards = 0;

        for (int step = 0; step < 10000; step++)
        {
            if (engine is null || engine.GetSnapshot().Outcome != CombatOutcome.Ongoing)
            {
                int gameIndex = ++games;
                bool chaos = gameIndex % 3 == 0;
                var deck = chaos ? chaosDeck : baseDeck;
                var enemies = enemySets[gameIndex % enemySets.Length];
                int initialInsight = chaos ? (gameIndex % 2 == 0 ? 60 : 62) : (gameIndex % 2 == 0 ? 0 : 40);
                engine = new CombatEngine();
                var start = engine.StartCombat((ulong)gameIndex, deck, enemies, initialInsight: initialInsight,
                    insightThreshold: 60, cardCatalog: CardsCatalog, enemyCatalog: EnemiesCatalog);
                Assert.True(start.Accepted, start.RejectionReason);
                if (chaos) chaosGames++;
                expectedTotalCards = deck.Count;
                lastSequence = AssertStrictlyIncreasingSequences(engine.AllEvents, 0);
                AssertZoneInvariants(engine.GetSnapshot(), expectedTotalCards);
            }

            var snapshot = engine.GetSnapshot();
            var legalCards = new List<(CardInstanceSnapshot Card, int? Target)>();
            foreach (var card in snapshot.Hand)
            {
                var view = engine.GetEffectiveCardView(card);
                if (view.Unplayable || view.Cost > snapshot.Player.CurrentQi) continue;
                if (view.RequiresEnemyTarget)
                {
                    var living = LivingEnemyIndices(snapshot);
                    if (living.Length == 0) continue;
                    legalCards.Add((card, living[rng.Next(living.Length)]));
                }
                else
                {
                    legalCards.Add((card, null));
                }
            }

            CommandResult result;
            if (legalCards.Count > 0 && rng.Next(4) != 0)
            {
                var choice = legalCards[rng.Next(legalCards.Count)];
                result = engine.PlayCard(choice.Card.InstanceId, choice.Target);
            }
            else if (snapshot.Player.LedgerGrudge >= 1 && rng.Next(2) == 0)
            {
                result = engine.AuditLedger();
            }
            else
            {
                result = engine.EndPlayerTurn();
            }
            Assert.True(result.Accepted, result.RejectionReason);

            int injected = result.Events.OfType<CardInjectedEvent>().Count();
            totalInjected += injected;
            expectedTotalCards += injected;
            totalTierChanges += result.Events.OfType<InsightTierChangedEvent>().Count();
            totalAudits += result.Events.OfType<LedgerAuditedEvent>().Count();
            lastSequence = AssertStrictlyIncreasingSequences(result.Events, lastSequence);

            var after = engine.GetSnapshot();
            AssertZoneInvariants(after, expectedTotalCards);
            Assert.True(after.Player.Hp >= 0);
            Assert.True(after.Player.Hp <= after.Player.MaxHp);
            Assert.All(after.Enemies, e =>
            {
                Assert.True(e.Hp >= 0);
                Assert.True(e.Hp <= e.MaxHp);
                Assert.True(e.Posture >= 0);
            });
        }

        Assert.True(games > 10, $"expected many games, got {games}");
        Assert.True(chaosGames > 0, "chaos games (insight crossing + pollution injection) must be exercised");
        Assert.True(totalTierChanges > 0, "60-line tier changes must be exercised");
        Assert.True(totalInjected > 0, "pollution injection must be exercised");
        Assert.True(totalAudits > 0, "AuditLedger must be exercised");
    }

    // ---- Helpers ----

    private static EnemyDefinition Enemy(string id) => EnemiesCatalog.EnemiesById[id];

    private static IReadOnlyList<CardDefinition> Deck(params string[] ids)
        => ids.Select(id => CardsCatalog.CardsById[id]).ToArray();

    private static CardDefinition TestCard(string id, int cost, params CardEffectDefinition[] effects)
        => new(id, "NONE", "COMMON", "ATTACK", "NONE", "NONE", false, "NONE",
            new CardStateDefinition(id, "", "", cost, effects), null);

    private static CardEffectDefinition DealDamage(int amount, string target = "SINGLE_ENEMY", int hits = 1,
        bool ignoreBlock = false, bool ignoreBoneArmor = false)
        => new("DEAL_DAMAGE", target, amount, amount, hits: hits, ignoreBlock: ignoreBlock, ignoreBoneArmor: ignoreBoneArmor);

    private static CardInstanceSnapshot HandCard(CombatEngine engine, string cardId, int index = 0)
        => engine.GetSnapshot().Hand.Where(c => c.Definition.Id == cardId).ElementAt(index);

    private static void AssertAccepted(CommandResult result)
        => Assert.True(result.Accepted, result.RejectionReason);

    private static void AssertRejectedUnchanged(CombatEngine engine, Func<CommandResult> command)
    {
        string hash = engine.ComputeStateHash();
        int count = engine.AllEvents.Count;
        var result = command();
        Assert.False(result.Accepted);
        Assert.NotNull(result.RejectionReason);
        Assert.Empty(result.Events);
        Assert.Equal(hash, engine.ComputeStateHash());
        Assert.Equal(count, engine.AllEvents.Count);
    }

    private static void AssertZoneInvariants(CombatSnapshot state, int expectedTotal)
    {
        var cards = state.DrawPile.Concat(state.Hand).Concat(state.Limbo).Concat(state.DiscardPile).Concat(state.ExhaustPile).ToArray();
        Assert.Equal(expectedTotal, cards.Length);
        Assert.Equal(cards.Length, cards.Select(c => c.InstanceId).Distinct().Count());
        Assert.All(cards, c => Assert.True(c.InstanceId > 0));
    }

    private static long AssertStrictlyIncreasingSequences(IEnumerable<CombatEvent> events, long previous)
    {
        foreach (var combatEvent in events)
        {
            Assert.True(combatEvent.Sequence > previous, $"Event sequence {combatEvent.Sequence} must be greater than {previous}.");
            previous = combatEvent.Sequence;
        }
        return previous;
    }

    private static int? FirstLivingEnemyIndex(CombatSnapshot snapshot)
    {
        for (int i = 0; i < snapshot.Enemies.Count; i++)
        {
            if (snapshot.Enemies[i].Hp > 0) return i;
        }
        return null;
    }

    private static int[] LivingEnemyIndices(CombatSnapshot snapshot)
    {
        var indices = new List<int>();
        for (int i = 0; i < snapshot.Enemies.Count; i++)
        {
            if (snapshot.Enemies[i].Hp > 0) indices.Add(i);
        }
        return indices.ToArray();
    }
}
