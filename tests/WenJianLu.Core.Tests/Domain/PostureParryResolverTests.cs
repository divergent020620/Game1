using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Domain;

public sealed class PostureParryResolverTests
{
    private static CardEffectDefinition ReflectEffect(int baseDamage, int upgradedDamage) =>
        new("DEAL_DAMAGE", "ATTACKER", baseDamage, upgradedDamage);

    private static CardEffectDefinition GainSwordIntentEffect() =>
        new("GAIN_RESOURCE", "SELF", 1, 1, resource: "SWORD_INTENT");

    // ---- Parsing ----

    [Theory]
    [InlineData("SOFT", ParryStyle.Soft)]
    [InlineData("soft", ParryStyle.Soft)]
    [InlineData("  Hard  ", ParryStyle.Hard)]
    [InlineData("HARD", ParryStyle.Hard)]
    [InlineData("NONE", ParryStyle.None)]
    [InlineData("", ParryStyle.None)]
    [InlineData(null, ParryStyle.None)]
    [InlineData("garbage", ParryStyle.None)]
    public void ParseParryStyle_MapsKnownStylesAndFallsBackToNone(string? raw, ParryStyle expected)
    {
        Assert.Equal(expected, PostureParryResolver.ParseParryStyle(raw));
    }

    [Theory]
    [InlineData("HARD", IntentStyle.Hard)]
    [InlineData("fast", IntentStyle.Fast)]
    [InlineData(" Toxic ", IntentStyle.Toxic)]
    [InlineData("BUFF", IntentStyle.Buff)]
    [InlineData(null, IntentStyle.Buff)]
    [InlineData("", IntentStyle.Buff)]
    [InlineData("UNKNOWN", IntentStyle.Buff)]
    public void ParseIntentStyle_MapsKnownStylesAndFallsBackToBuff(string? raw, IntentStyle expected)
    {
        Assert.Equal(expected, PostureParryResolver.ParseIntentStyle(raw));
    }

    // ---- Soft vs HARD ----

    [Fact]
    public void SoftStance_MatchesOnlyHardIntent()
    {
        var resolver = new PostureParryResolver();
        var counters = new[] { GainSwordIntentEffect(), ReflectEffect(0, 0) };
        resolver.RegisterParry(ParryStyle.Soft, "qc_tingfengjia", 0, counters);

        var hardPlans = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 10);
        Assert.Single(hardPlans);
        Assert.Equal(ParryStyle.Soft, hardPlans[0].Stance.Style);
        Assert.Equal("qc_tingfengjia", hardPlans[0].Stance.SourceCardId);
        Assert.Equal(0, hardPlans[0].ReflectedDamage);
        Assert.Equal(counters, hardPlans[0].CounterEffects);
        Assert.False(hardPlans[0].Stance.ConsumeOnTrigger);

        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 10));
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Toxic, 10));
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Buff, 10));
    }

    [Fact]
    public void SoftStance_WithSixtyPercentReflect_ReflectsTruncatedPercentage()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Soft, "qc_gujie_nizhe", 60, Array.Empty<CardEffectDefinition>());

        // 10 * 60 / 100 = 6
        Assert.Equal(6, resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 10)[0].ReflectedDamage);
        // 25 * 60 / 100 = 15
        Assert.Equal(15, resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 25)[0].ReflectedDamage);
        // 7 * 60 / 100 = 4 (integer truncation)
        Assert.Equal(4, resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 7)[0].ReflectedDamage);
        // 1 * 60 / 100 = 0
        Assert.Equal(0, resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 1)[0].ReflectedDamage);
    }

    [Fact]
    public void NegativeRawHitDamage_TreatedAsZeroReflection()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Soft, "qc_gujie_nizhe", 60, null);

        var plans = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, -30);

        Assert.Single(plans);
        Assert.Equal(0, plans[0].ReflectedDamage);
    }

    [Fact]
    public void SoftStance_TriggersOnEveryHardHitWithinSameTurn()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Soft, "qc_tingfengjia", 0, null);

        Assert.Single(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 8));
        Assert.Single(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 12));
        Assert.Single(resolver.ActiveStances);
    }

    // ---- Hard vs FAST ----

    [Fact]
    public void HardStance_MatchesOnlyFastIntent()
    {
        var resolver = new PostureParryResolver();
        var counters = new[] { ReflectEffect(4, 6), GainSwordIntentEffect() };
        resolver.RegisterParry(ParryStyle.Hard, "qc_jianji", 0, counters);

        var fastPlans = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 4);
        Assert.Single(fastPlans);
        Assert.Equal(ParryStyle.Hard, fastPlans[0].Stance.Style);
        Assert.Equal("qc_jianji", fastPlans[0].Stance.SourceCardId);
        Assert.Equal(0, fastPlans[0].ReflectedDamage);
        Assert.Equal(counters, fastPlans[0].CounterEffects);

        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 4));
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Toxic, 4));
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Buff, 4));
    }

    [Fact]
    public void HardStance_TwoHitFastIntent_TriggersTwiceReflectingEachHit()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Hard, "qc_jianji", 100, new[] { ReflectEffect(4, 6), GainSwordIntentEffect() });

        // Enemy intent 4×2: the engine calls Evaluate once per hit and collects both plans.
        var firstHit = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 4);
        var secondHit = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 4);
        var plans = firstHit.Concat(secondHit).ToList();

        Assert.Equal(2, plans.Count);
        Assert.All(plans, plan =>
        {
            Assert.Equal("qc_jianji", plan.Stance.SourceCardId);
            Assert.Equal(4, plan.ReflectedDamage);
            Assert.Equal(2, plan.CounterEffects.Count);
        });

        // Turn-scoped listener stays mounted for further hits until ResetTurn.
        Assert.Single(resolver.ActiveStances);
        Assert.Single(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 4));
    }

    // ---- Toxic / Buff never trigger ----

    [Fact]
    public void ToxicAndBuff_NeverTriggerAnyStance()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Soft, "soft_card", 50, null);
        resolver.RegisterParry(ParryStyle.Hard, "hard_card", 50, null);

        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Toxic, 9));
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Buff, 9));
        Assert.Equal(2, resolver.ActiveStances.Count);
    }

    // ---- Multiple stances and registration order ----

    [Fact]
    public void MultipleStances_ReturnPlansInRegistrationOrderForMatchingStyleOnly()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Soft, "soft_a", 50, null);
        resolver.RegisterParry(ParryStyle.Hard, "hard_c", 25, null);
        resolver.RegisterParry(ParryStyle.Soft, "soft_b", 60, null);

        var hardPlans = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 10);
        Assert.Equal(2, hardPlans.Count);
        Assert.Equal("soft_a", hardPlans[0].Stance.SourceCardId);
        Assert.Equal(5, hardPlans[0].ReflectedDamage);
        Assert.Equal("soft_b", hardPlans[1].Stance.SourceCardId);
        Assert.Equal(6, hardPlans[1].ReflectedDamage);

        var fastPlans = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 10);
        Assert.Single(fastPlans);
        Assert.Equal("hard_c", fastPlans[0].Stance.SourceCardId);
        Assert.Equal(2, fastPlans[0].ReflectedDamage);
    }

    [Fact]
    public void RegisterParry_CopiesCounterEffectsDefensively()
    {
        var resolver = new PostureParryResolver();
        var mutable = new List<CardEffectDefinition> { ReflectEffect(4, 6) };
        resolver.RegisterParry(ParryStyle.Hard, "qc_jianji", 0, mutable);

        mutable.Clear();

        var plans = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 4);
        Assert.Single(plans[0].CounterEffects);
        Assert.Equal("DEAL_DAMAGE", plans[0].CounterEffects[0].Op);
    }

    // ---- ResetTurn ----

    [Fact]
    public void ResetTurn_ClearsAllActiveStances()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Soft, "qc_tingfengjia", 0, null);
        resolver.RegisterParry(ParryStyle.Hard, "qc_jianji", 0, null);
        Assert.Equal(2, resolver.ActiveStances.Count);

        resolver.ResetTurn();

        Assert.Empty(resolver.ActiveStances);
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 10));
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 10));

        // New turn can mount fresh listeners.
        resolver.RegisterParry(ParryStyle.Hard, "qc_jianji", 0, null);
        Assert.Single(resolver.ActiveStances);
        Assert.Single(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 4));
    }

    // ---- Registration guards ----

    [Fact]
    public void RegisterParry_NoneStyle_IsIgnored()
    {
        var resolver = new PostureParryResolver();

        resolver.RegisterParry(ParryStyle.None, "some_card", 50, null);

        Assert.Empty(resolver.ActiveStances);
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 10));
        Assert.Empty(resolver.EvaluateOnEnemyAttackHit(IntentStyle.Fast, 10));
    }

    [Fact]
    public void RegisterParry_NullCounterEffects_BecomesEmptyList()
    {
        var resolver = new PostureParryResolver();

        resolver.RegisterParry(ParryStyle.Soft, "qc_tingfengjia", 0, null);

        Assert.NotNull(resolver.ActiveStances[0].CounterEffects);
        Assert.Empty(resolver.ActiveStances[0].CounterEffects);
    }

    [Fact]
    public void RegisterParry_RejectsEmptySourceIdAndNegativeReflectPercent()
    {
        var resolver = new PostureParryResolver();

        Assert.Throws<ArgumentNullException>(() => resolver.RegisterParry(ParryStyle.Soft, null!, 0, null));
        Assert.Throws<ArgumentException>(() => resolver.RegisterParry(ParryStyle.Soft, "  ", 0, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => resolver.RegisterParry(ParryStyle.Soft, "soft_card", -1, null));
        Assert.Empty(resolver.ActiveStances);
    }

    [Fact]
    public void ConsumeOnTrigger_RemovesStanceAfterFirstMatch()
    {
        var resolver = new PostureParryResolver();
        resolver.RegisterParry(ParryStyle.Soft, "once_only", 50, null, consumeOnTrigger: true);
        resolver.RegisterParry(ParryStyle.Soft, "turn_long", 50, null);

        var first = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 10);
        Assert.Equal(2, first.Count);
        Assert.Single(resolver.ActiveStances);
        Assert.Equal("turn_long", resolver.ActiveStances[0].SourceCardId);

        var second = resolver.EvaluateOnEnemyAttackHit(IntentStyle.Hard, 10);
        Assert.Single(second);
        Assert.Equal("turn_long", second[0].Stance.SourceCardId);
    }

    // ---- ApplyPostureDamage ----

    [Fact]
    public void ApplyPostureDamage_ReducingLivingUnstunnedEnemyToZero_TriggersStaggerBreak()
    {
        var (newPosture, appliedDelta, shouldTrigger) = PostureParryResolver.ApplyPostureDamage(
            currentPosture: 1, amount: 1, isStunned: false, isAlive: true);

        Assert.Equal(0, newPosture);
        Assert.Equal(-1, appliedDelta);
        Assert.True(shouldTrigger);
    }

    [Fact]
    public void ApplyPostureDamage_PartialReduction_DoesNotTriggerStaggerBreak()
    {
        var (newPosture, appliedDelta, shouldTrigger) = PostureParryResolver.ApplyPostureDamage(
            currentPosture: 3, amount: 1, isStunned: false, isAlive: true);

        Assert.Equal(2, newPosture);
        Assert.Equal(-1, appliedDelta);
        Assert.False(shouldTrigger);
    }

    [Fact]
    public void ApplyPostureDamage_Overkill_ClampsAtZeroAndReportsActualDelta()
    {
        var (newPosture, appliedDelta, shouldTrigger) = PostureParryResolver.ApplyPostureDamage(
            currentPosture: 3, amount: 5, isStunned: false, isAlive: true);

        Assert.Equal(0, newPosture);
        Assert.Equal(-3, appliedDelta);
        Assert.True(shouldTrigger);
    }

    [Fact]
    public void ApplyPostureDamage_AlreadyStunnedEnemy_DoesNotRetriggerStaggerBreak()
    {
        var (newPosture, appliedDelta, shouldTrigger) = PostureParryResolver.ApplyPostureDamage(
            currentPosture: 1, amount: 1, isStunned: true, isAlive: true);

        Assert.Equal(0, newPosture);
        Assert.Equal(-1, appliedDelta);
        Assert.False(shouldTrigger);
    }

    [Fact]
    public void ApplyPostureDamage_DeadEnemy_DoesNotTriggerStaggerBreak()
    {
        var (newPosture, appliedDelta, shouldTrigger) = PostureParryResolver.ApplyPostureDamage(
            currentPosture: 1, amount: 1, isStunned: false, isAlive: false);

        Assert.Equal(0, newPosture);
        Assert.Equal(-1, appliedDelta);
        Assert.False(shouldTrigger);
    }

    [Fact]
    public void ApplyPostureDamage_EnemyAlreadyAtZeroPosture_DoesNotRetriggerStaggerBreak()
    {
        var (newPosture, appliedDelta, shouldTrigger) = PostureParryResolver.ApplyPostureDamage(
            currentPosture: 0, amount: 2, isStunned: false, isAlive: true);

        Assert.Equal(0, newPosture);
        Assert.Equal(0, appliedDelta);
        Assert.False(shouldTrigger);
    }

    [Fact]
    public void ApplyPostureDamage_ZeroOrNegativeAmount_IsNoOp()
    {
        var zero = PostureParryResolver.ApplyPostureDamage(2, 0, isStunned: false, isAlive: true);
        Assert.Equal((2, 0, false), zero);

        var negative = PostureParryResolver.ApplyPostureDamage(2, -3, isStunned: false, isAlive: true);
        Assert.Equal((2, 0, false), negative);
    }
}
