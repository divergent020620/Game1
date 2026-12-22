using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using Xunit;

namespace WenJianLu.Core.Tests.Domain;

public sealed class InsightAndLedgerTests
{
    private static CardStateDefinition State(string name, int cost = 1) =>
        new(name, $"{name} flavor", $"art_{name}", cost, Array.Empty<CardEffectDefinition>());

    private static CardDefinition Card(string id, string corruptionBehavior, bool hasAlt = true) =>
        new(
            id,
            "QINGCHENG",
            "COMMON",
            "ATTACK",
            "NONE",
            "NONE",
            false,
            corruptionBehavior,
            State($"{id}_normal"),
            hasAlt ? State($"{id}_alt") : null);

    private static EnemyIntentDefinition Intent(string name, string style, int damage = 0, int block = 0, int hits = 1) =>
        new(name, style, damage, block, hits);

    private static EnemyDefinition Enemy(int baseMaxPosture = 4, int? corruptedMaxPosture = 3, bool withCorruptedIntents = true) =>
        new(
            "enemy_qc_sword_boy",
            1,
            "NORMAL",
            36,
            baseMaxPosture,
            "青城闭关剑童",
            "剑骨寄生体",
            new[]
            {
                new EnemyLoopActionDefinition(
                    0,
                    Intent("青城快剑", "FAST", 4, 0, 2),
                    withCorruptedIntents ? Intent("骨剑连刺", "FAST", 4, 0, 2) : null),
                new EnemyLoopActionDefinition(
                    1,
                    Intent("横剑架势", "BUFF", 0, 6),
                    withCorruptedIntents ? Intent("骨刺撑架", "BUFF", 0, 6) : null),
            },
            corruptedMaxPosture);

    // ---- InsightService: defaults and tier crossing ----

    [Fact]
    public void Defaults_StartBelowThresholdAtZeroInsight()
    {
        var insight = new InsightService();

        Assert.Equal(0, insight.CurrentInsight);
        Assert.Equal(60, insight.Threshold);
        Assert.Equal(60, InsightService.DefaultThreshold);
        Assert.False(insight.PermanentPurifyAwakened);
        Assert.False(insight.IsCorruptedTier);
    }

    [Fact]
    public void ModifyInsight_59To61_CrossesLineForwardAndReportsTierChange()
    {
        var insight = new InsightService(initialInsight: 59);

        var result = insight.ModifyInsight(2);

        Assert.Equal(59, result.OldInsight);
        Assert.Equal(61, result.NewInsight);
        Assert.Equal(2, result.AppliedDelta);
        Assert.True(result.TierChanged);
        Assert.True(result.IsCorruptedTier);
        Assert.Equal(61, insight.CurrentInsight);
        Assert.True(insight.IsCorruptedTier);
    }

    [Fact]
    public void ModifyInsight_62To55_CrossesBackAndReportsTierChange()
    {
        var insight = new InsightService(initialInsight: 62);

        var result = insight.ModifyInsight(-7);

        Assert.Equal(62, result.OldInsight);
        Assert.Equal(55, result.NewInsight);
        Assert.Equal(-7, result.AppliedDelta);
        Assert.True(result.TierChanged);
        Assert.False(result.IsCorruptedTier);
        Assert.False(insight.IsCorruptedTier);

        var stayBelow = insight.ModifyInsight(-1);
        Assert.False(stayBelow.TierChanged);
        Assert.False(stayBelow.IsCorruptedTier);
        Assert.Equal(54, insight.CurrentInsight);
    }

    [Fact]
    public void ModifyInsight_StayingOnSameSideOfThreshold_DoesNotReportTierChange()
    {
        var insight = new InsightService(initialInsight: 30);

        var result = insight.ModifyInsight(10);

        Assert.False(result.TierChanged);
        Assert.False(result.IsCorruptedTier);
        Assert.Equal(40, insight.CurrentInsight);

        var atLine = insight.ModifyInsight(20);
        Assert.Equal(60, atLine.NewInsight);
        Assert.True(atLine.TierChanged);
        Assert.True(atLine.IsCorruptedTier);
        Assert.True(insight.IsCorruptedTier);
    }

    [Fact]
    public void ModifyInsight_ReachingExactlyThreshold_CountsAsCorruptedTier()
    {
        var insight = new InsightService(initialInsight: 59);

        var result = insight.ModifyInsight(1);

        Assert.Equal(60, result.NewInsight);
        Assert.True(result.TierChanged);
        Assert.True(result.IsCorruptedTier);
    }

    [Fact]
    public void ModifyInsight_ClampsAtZeroAndReportsActualAppliedDelta()
    {
        var insight = new InsightService(initialInsight: 2);

        var result = insight.ModifyInsight(-5);

        Assert.Equal(2, result.OldInsight);
        Assert.Equal(0, result.NewInsight);
        Assert.Equal(-2, result.AppliedDelta);
        Assert.False(result.TierChanged);
        Assert.Equal(0, insight.CurrentInsight);

        var alreadyZero = insight.ModifyInsight(-10);
        Assert.Equal(0, alreadyZero.NewInsight);
        Assert.Equal(0, alreadyZero.AppliedDelta);
        Assert.False(alreadyZero.TierChanged);
    }

    [Fact]
    public void Constructor_ClampsNegativeInitialInsightAndRejectsNonPositiveThreshold()
    {
        var clamped = new InsightService(initialInsight: -20);
        Assert.Equal(0, clamped.CurrentInsight);

        Assert.Throws<ArgumentOutOfRangeException>(() => new InsightService(threshold: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InsightService(threshold: -5));
    }

    [Fact]
    public void CustomThreshold_OverridesDefaultSixtyLine()
    {
        var insight = new InsightService(initialInsight: 49, threshold: 50);

        var up = insight.ModifyInsight(1);
        Assert.True(up.TierChanged);
        Assert.True(up.IsCorruptedTier);
        Assert.Equal(50, up.NewInsight);

        var down = insight.ModifyInsight(-1);
        Assert.True(down.TierChanged);
        Assert.False(down.IsCorruptedTier);
    }

    // ---- InsightService: dual-state card resolution ----

    [Fact]
    public void CorruptCard_ReturnsNormalBelowLineAndAltAtOrAboveLine()
    {
        var insight = new InsightService(initialInsight: 59);
        var card = Card("qc_bajian", "CORRUPT");

        Assert.Same(card.NormalState, insight.GetEffectiveCardState(card));
        Assert.False(insight.IsCardCorrupted(card));
        Assert.False(insight.IsCardPurifyAwakened(card));

        insight.ModifyInsight(1);

        Assert.Same(card.AltState, insight.GetEffectiveCardState(card));
        Assert.True(insight.IsCardCorrupted(card));
        Assert.False(insight.IsCardPurifyAwakened(card));
    }

    [Fact]
    public void CorruptCard_WithoutAltState_FallsBackToNormalEvenAtHighInsight()
    {
        var insight = new InsightService(initialInsight: 70);
        var card = Card("no_alt_corrupt", "CORRUPT", hasAlt: false);

        Assert.Same(card.NormalState, insight.GetEffectiveCardState(card));
        Assert.False(insight.IsCardCorrupted(card));
    }

    [Fact]
    public void AwakenPurifyCard_ReturnsNormalBelowLineAndAltAtHighInsight()
    {
        var insight = new InsightService(initialInsight: 59);
        var card = Card("sj_chaidao", "AWAKEN_PURIFY");

        Assert.Same(card.NormalState, insight.GetEffectiveCardState(card));
        Assert.False(insight.IsCardPurifyAwakened(card));
        Assert.False(insight.IsCardCorrupted(card));

        insight.ModifyInsight(2);

        Assert.Same(card.AltState, insight.GetEffectiveCardState(card));
        Assert.True(insight.IsCardPurifyAwakened(card));
        Assert.False(insight.IsCardCorrupted(card));
    }

    [Fact]
    public void AwakenPurifyCard_StaysAwakenedBelowLineWhenPermanentPurifyAwakenedIsSet()
    {
        var insight = new InsightService(initialInsight: 10);
        var card = Card("sj_chaidao", "AWAKEN_PURIFY");

        Assert.Same(card.NormalState, insight.GetEffectiveCardState(card));

        insight.PermanentPurifyAwakened = true;

        Assert.Same(card.AltState, insight.GetEffectiveCardState(card));
        Assert.True(insight.IsCardPurifyAwakened(card));

        // Dropping below the line afterwards still keeps the permanent awakening.
        insight.PermanentPurifyAwakened = true;
        insight.ModifyInsight(65);
        insight.ModifyInsight(-60);
        Assert.Equal(15, insight.CurrentInsight);
        Assert.Same(card.AltState, insight.GetEffectiveCardState(card));
        Assert.True(insight.IsCardPurifyAwakened(card));
    }

    [Fact]
    public void PermanentPurifyAwakened_DoesNotAffectCorruptCardsAtLowInsight()
    {
        var insight = new InsightService(initialInsight: 10)
        {
            PermanentPurifyAwakened = true,
        };
        var card = Card("qc_bajian", "CORRUPT");

        Assert.Same(card.NormalState, insight.GetEffectiveCardState(card));
        Assert.False(insight.IsCardCorrupted(card));
        Assert.False(insight.IsCardPurifyAwakened(card));
    }

    [Fact]
    public void AwakenPurifyCard_WithoutAltState_NeverAwakens()
    {
        var insight = new InsightService(initialInsight: 90)
        {
            PermanentPurifyAwakened = true,
        };
        var card = Card("no_alt_purify", "AWAKEN_PURIFY", hasAlt: false);

        Assert.Same(card.NormalState, insight.GetEffectiveCardState(card));
        Assert.False(insight.IsCardPurifyAwakened(card));
    }

    [Fact]
    public void NoneBehaviorCard_KeepsNormalStateAtHighInsight()
    {
        var insight = new InsightService(initialInsight: 70);
        var card = Card("neutral_card", "NONE");

        Assert.Same(card.NormalState, insight.GetEffectiveCardState(card));
        Assert.False(insight.IsCardCorrupted(card));
        Assert.False(insight.IsCardPurifyAwakened(card));
    }

    [Fact]
    public void CorruptionBehaviorParsing_IsCaseInsensitiveAndTrimmed()
    {
        var insight = new InsightService(initialInsight: 60);
        var corrupt = Card("lower", " corrupt ");
        var purify = Card("lower_purify", " awaken_purify ");

        Assert.Same(corrupt.AltState, insight.GetEffectiveCardState(corrupt));
        Assert.True(insight.IsCardCorrupted(corrupt));
        Assert.Same(purify.AltState, insight.GetEffectiveCardState(purify));
        Assert.True(insight.IsCardPurifyAwakened(purify));
    }

    [Fact]
    public void GetEffectiveCardState_NullCard_Throws()
    {
        var insight = new InsightService();

        Assert.Throws<ArgumentNullException>(() => insight.GetEffectiveCardState(null!));
        Assert.Throws<ArgumentNullException>(() => insight.IsCardCorrupted(null!));
        Assert.Throws<ArgumentNullException>(() => insight.IsCardPurifyAwakened(null!));
    }

    // ---- InsightService: enemy dual-state resolution ----

    [Fact]
    public void Enemy_LowInsight_UsesNormalNameBasePostureAndNormalIntent()
    {
        var insight = new InsightService(initialInsight: 0);
        var enemy = Enemy(baseMaxPosture: 4, corruptedMaxPosture: 3);
        var action = enemy.LoopActions[0];

        Assert.Equal("青城闭关剑童", insight.GetEffectiveEnemyName(enemy));
        Assert.Equal(4, insight.GetEffectiveEnemyMaxPosture(enemy));
        Assert.Same(action.Normal, insight.GetEffectiveEnemyIntent(action));
        Assert.Equal("青城快剑", insight.GetEffectiveEnemyIntent(action).Name);
    }

    [Fact]
    public void Enemy_HighInsight_SwitchesToCorruptedNamePostureAndIntent()
    {
        var insight = new InsightService(initialInsight: 60);
        var enemy = Enemy(baseMaxPosture: 4, corruptedMaxPosture: 3);
        var action = enemy.LoopActions[0];

        Assert.Equal("剑骨寄生体", insight.GetEffectiveEnemyName(enemy));
        Assert.Equal(3, insight.GetEffectiveEnemyMaxPosture(enemy));
        Assert.Same(action.Corrupted, insight.GetEffectiveEnemyIntent(action));
        Assert.Equal("骨剑连刺", insight.GetEffectiveEnemyIntent(action).Name);
    }

    [Fact]
    public void Enemy_TierCrossingBackAndForth_RestoresNormalForm()
    {
        var insight = new InsightService(initialInsight: 58);
        var enemy = Enemy(baseMaxPosture: 4, corruptedMaxPosture: 3);

        insight.ModifyInsight(2);
        Assert.Equal("剑骨寄生体", insight.GetEffectiveEnemyName(enemy));
        Assert.Equal(3, insight.GetEffectiveEnemyMaxPosture(enemy));

        insight.ModifyInsight(-5);
        Assert.Equal("青城闭关剑童", insight.GetEffectiveEnemyName(enemy));
        Assert.Equal(4, insight.GetEffectiveEnemyMaxPosture(enemy));
    }

    [Fact]
    public void Enemy_WithoutCorruptedMaxPosture_KeepsBasePostureAtHighInsight()
    {
        var insight = new InsightService(initialInsight: 80);
        var enemy = Enemy(baseMaxPosture: 5, corruptedMaxPosture: null);

        Assert.Equal(5, insight.GetEffectiveEnemyMaxPosture(enemy));
    }

    [Fact]
    public void Enemy_CorruptedMaxPostureBelowOne_IsClampedToOne()
    {
        var insight = new InsightService(initialInsight: 80);

        Assert.Equal(1, insight.GetEffectiveEnemyMaxPosture(Enemy(baseMaxPosture: 4, corruptedMaxPosture: 0)));
        Assert.Equal(1, insight.GetEffectiveEnemyMaxPosture(Enemy(baseMaxPosture: 4, corruptedMaxPosture: -2)));
        Assert.Equal(2, insight.GetEffectiveEnemyMaxPosture(Enemy(baseMaxPosture: 4, corruptedMaxPosture: 2)));
    }

    [Fact]
    public void Enemy_ActionWithoutCorruptedIntent_FallsBackToNormalAtHighInsight()
    {
        var insight = new InsightService(initialInsight: 80);
        var enemy = Enemy(withCorruptedIntents: false);
        var action = enemy.LoopActions[0];

        Assert.Same(action.Normal, insight.GetEffectiveEnemyIntent(action));
    }

    [Fact]
    public void GetEffectiveEnemyIntent_NullAction_Throws()
    {
        var insight = new InsightService();

        Assert.Throws<ArgumentNullException>(() => insight.GetEffectiveEnemyIntent(null!));
        Assert.Throws<ArgumentNullException>(() => insight.GetEffectiveEnemyName(null!));
        Assert.Throws<ArgumentNullException>(() => insight.GetEffectiveEnemyMaxPosture(null!));
    }

    // ---- WageLedgerModule ----

    [Fact]
    public void Ledger_Defaults_ZeroGrudgeMaxThreeCostOneBonusSixAndExactBark()
    {
        var ledger = new WageLedgerModule();

        Assert.Equal(0, ledger.Grudge);
        Assert.Equal(3, ledger.MaxGrudge);
        Assert.Equal(1, ledger.AuditCost);
        Assert.Equal(6, ledger.AuditBonusTrueDamage);
        Assert.False(ledger.AuditEmpowerActive);
        Assert.False(ledger.CanAudit);
        Assert.Equal(3, WageLedgerModule.DefaultMaxGrudge);
        Assert.Equal(1, WageLedgerModule.DefaultAuditCost);
        Assert.Equal(6, WageLedgerModule.DefaultAuditBonusTrueDamage);
        Assert.Equal("少跟我念经，三月十五劈柴四十担，一共八百文！", WageLedgerModule.DefaultAuditBark);
    }

    [Fact]
    public void AddGrudge_AccumulatesAndClampsToMaxGrudgeReturningAppliedDelta()
    {
        var ledger = new WageLedgerModule();

        Assert.Equal(1, ledger.AddGrudge(1));
        Assert.Equal(1, ledger.Grudge);

        Assert.Equal(1, ledger.AddGrudge(1));
        Assert.Equal(2, ledger.Grudge);

        // Only one point fits under the cap of 3.
        Assert.Equal(1, ledger.AddGrudge(5));
        Assert.Equal(3, ledger.Grudge);

        Assert.Equal(0, ledger.AddGrudge(1));
        Assert.Equal(3, ledger.Grudge);
    }

    [Fact]
    public void AddGrudge_NonPositiveAmount_IsIgnored()
    {
        var ledger = new WageLedgerModule();
        ledger.AddGrudge(2);

        Assert.Equal(0, ledger.AddGrudge(0));
        Assert.Equal(2, ledger.Grudge);

        Assert.Equal(0, ledger.AddGrudge(-2));
        Assert.Equal(2, ledger.Grudge);
    }

    [Fact]
    public void TrySpendForAudit_WithZeroGrudge_ReturnsFalseWithoutSideEffects()
    {
        var ledger = new WageLedgerModule();

        var spent = ledger.TrySpendForAudit(out var spentGrudge);

        Assert.False(spent);
        Assert.Equal(0, spentGrudge);
        Assert.Equal(0, ledger.Grudge);
        Assert.False(ledger.AuditEmpowerActive);
        Assert.False(ledger.CanAudit);
    }

    [Fact]
    public void TrySpendForAudit_WithGrudge_SpendsCostAndArmsAuditEmpower()
    {
        var ledger = new WageLedgerModule();
        ledger.AddGrudge(1);
        Assert.True(ledger.CanAudit);

        var spent = ledger.TrySpendForAudit(out var spentGrudge);

        Assert.True(spent);
        Assert.Equal(1, spentGrudge);
        Assert.Equal(0, ledger.Grudge);
        Assert.True(ledger.AuditEmpowerActive);
        Assert.False(ledger.CanAudit);
    }

    [Fact]
    public void TryConsumeAuditEmpower_ReturnsBonusOnceThenClears()
    {
        var ledger = new WageLedgerModule();
        ledger.AddGrudge(1);
        Assert.True(ledger.TrySpendForAudit(out _));

        var first = ledger.TryConsumeAuditEmpower(out var firstBonus);
        Assert.True(first);
        Assert.Equal(6, firstBonus);
        Assert.False(ledger.AuditEmpowerActive);

        var second = ledger.TryConsumeAuditEmpower(out var secondBonus);
        Assert.False(second);
        Assert.Equal(0, secondBonus);
    }

    [Fact]
    public void TryConsumeAuditEmpower_WhenNotArmed_ReturnsFalseAndZero()
    {
        var ledger = new WageLedgerModule();

        var consumed = ledger.TryConsumeAuditEmpower(out var bonus);

        Assert.False(consumed);
        Assert.Equal(0, bonus);
    }

    [Fact]
    public void FailedAudit_DoesNotClearAlreadyArmedEmpowerOrRemainingGrudge()
    {
        var ledger = new WageLedgerModule();
        ledger.AddGrudge(1);
        Assert.True(ledger.TrySpendForAudit(out _));

        // Grudge is now 0, so a second audit is rejected but the armed empower must survive.
        Assert.False(ledger.TrySpendForAudit(out var spentGrudge));
        Assert.Equal(0, spentGrudge);
        Assert.True(ledger.AuditEmpowerActive);

        Assert.True(ledger.TryConsumeAuditEmpower(out var bonus));
        Assert.Equal(6, bonus);
    }

    [Fact]
    public void CustomConfiguration_AppliesCustomCapCostAndBonus()
    {
        var ledger = new WageLedgerModule(maxGrudge: 5, auditCost: 2, auditBonusTrueDamage: 10);

        Assert.Equal(5, ledger.AddGrudge(7));
        Assert.Equal(5, ledger.Grudge);
        Assert.True(ledger.CanAudit);

        Assert.True(ledger.TrySpendForAudit(out var spentGrudge));
        Assert.Equal(2, spentGrudge);
        Assert.Equal(3, ledger.Grudge);

        Assert.True(ledger.TryConsumeAuditEmpower(out var bonus));
        Assert.Equal(10, bonus);
        Assert.False(ledger.AuditEmpowerActive);
    }

    [Fact]
    public void Constructor_RejectsInvalidConfiguration()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WageLedgerModule(maxGrudge: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WageLedgerModule(auditCost: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WageLedgerModule(auditBonusTrueDamage: -1));
    }
}
