using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Domain;

public sealed class ComboTrackerTests
{
    private static CardDefinition Card(string comboRole = "NONE", string cardType = "ATTACK") =>
        new(
            $"card_{comboRole.ToLowerInvariant()}_{cardType.ToLowerInvariant()}",
            "NONE",
            "BASIC",
            cardType,
            comboRole,
            "NONE",
            false,
            "NONE",
            new CardStateDefinition("name", "", "", 1, Array.Empty<CardEffectDefinition>()),
            null);

    private static readonly CardDefinition Opener = Card("OPENER", "ATTACK");
    private static readonly CardDefinition Chainer = Card("CHAINER", "ATTACK");
    private static readonly CardDefinition Finisher = Card("FINISHER", "ATTACK");
    private static readonly CardDefinition NormalAttack = Card("NONE", "ATTACK");
    private static readonly CardDefinition NormalParry = Card("NONE", "PARRY");

    private static (ComboStage Previous, ComboStage New) Play(ComboTracker tracker, CardDefinition card)
    {
        var context = tracker.EvaluateForPlay(card);
        return tracker.AdvanceAfterPlay(card, context);
    }

    [Fact]
    public void FullThreeStageChain_FlowsIdleToOpenedToChainedToFinished()
    {
        var tracker = new ComboTracker();

        var openerCtx = tracker.EvaluateForPlay(Opener);
        Assert.True(openerCtx.IsFirstCardOfTurn);
        Assert.Equal(ComboRole.Opener, openerCtx.CardRole);
        Assert.True(openerCtx.OpenerTriggered);
        Assert.False(openerCtx.ChainerTriggered);
        Assert.False(openerCtx.FinisherTriggered);
        Assert.Equal(ComboStage.Idle, openerCtx.StageBefore);

        var openerTransition = tracker.AdvanceAfterPlay(Opener, openerCtx);
        Assert.Equal((ComboStage.Idle, ComboStage.Opened), openerTransition);
        Assert.Equal(ComboStage.Opened, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
        Assert.Equal(1, tracker.CardsPlayedThisTurn);

        var chainerCtx = tracker.EvaluateForPlay(Chainer);
        Assert.False(chainerCtx.IsFirstCardOfTurn);
        Assert.True(chainerCtx.ChainerTriggered);
        Assert.False(chainerCtx.FinisherTriggered);
        Assert.Equal(ComboStage.Opened, chainerCtx.StageBefore);

        var chainerTransition = tracker.AdvanceAfterPlay(Chainer, chainerCtx);
        Assert.Equal((ComboStage.Opened, ComboStage.Chained), chainerTransition);
        Assert.Equal(ComboStage.Chained, tracker.Stage);
        Assert.Equal(1, tracker.ChainCount);

        var finisherCtx = tracker.EvaluateForPlay(Finisher);
        Assert.False(finisherCtx.IsFirstCardOfTurn);
        Assert.True(finisherCtx.FinisherTriggered);
        Assert.Equal(ComboStage.Chained, finisherCtx.StageBefore);

        var finisherTransition = tracker.AdvanceAfterPlay(Finisher, finisherCtx);
        Assert.Equal((ComboStage.Chained, ComboStage.Finished), finisherTransition);
        Assert.Equal(ComboStage.Finished, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
        Assert.Equal(3, tracker.CardsPlayedThisTurn);
    }

    [Fact]
    public void ConsecutiveChainers_IncrementChainCountEachTime()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);

        Assert.Equal((ComboStage.Opened, ComboStage.Chained), Play(tracker, Chainer));
        Assert.Equal(1, tracker.ChainCount);

        Assert.Equal((ComboStage.Chained, ComboStage.Chained), Play(tracker, Chainer));
        Assert.Equal(2, tracker.ChainCount);

        Assert.Equal((ComboStage.Chained, ComboStage.Chained), Play(tracker, Chainer));
        Assert.Equal(3, tracker.ChainCount);

        var finisherCtx = tracker.EvaluateForPlay(Finisher);
        Assert.True(finisherCtx.FinisherTriggered);

        Assert.Equal((ComboStage.Chained, ComboStage.Finished), Play(tracker, Finisher));
        Assert.Equal(0, tracker.ChainCount);
    }

    [Fact]
    public void ChainerFromIdle_DoesNotTrigger_AndRemainsIdle()
    {
        var tracker = new ComboTracker();

        var ctx = tracker.EvaluateForPlay(Chainer);
        Assert.Equal(ComboRole.Chainer, ctx.CardRole);
        Assert.False(ctx.ChainerTriggered);
        Assert.False(ctx.FinisherTriggered);
        Assert.Equal(ComboStage.Idle, ctx.StageBefore);

        var transition = tracker.AdvanceAfterPlay(Chainer, ctx);
        Assert.Equal((ComboStage.Idle, ComboStage.Idle), transition);
        Assert.Equal(ComboStage.Idle, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
        Assert.Equal(1, tracker.CardsPlayedThisTurn);
    }

    [Fact]
    public void FinisherFromIdle_DoesNotTrigger_AndEntersFinishedWithZeroChain()
    {
        var tracker = new ComboTracker();

        var ctx = tracker.EvaluateForPlay(Finisher);
        Assert.Equal(ComboRole.Finisher, ctx.CardRole);
        Assert.False(ctx.FinisherTriggered);

        var transition = tracker.AdvanceAfterPlay(Finisher, ctx);
        Assert.Equal((ComboStage.Idle, ComboStage.Finished), transition);
        Assert.Equal(ComboStage.Finished, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
    }

    [Fact]
    public void ChainerFromFinished_DoesNotTrigger_AndReturnsToIdle()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        Play(tracker, Finisher);
        Assert.Equal(ComboStage.Finished, tracker.Stage);

        var ctx = tracker.EvaluateForPlay(Chainer);
        Assert.False(ctx.ChainerTriggered);

        var transition = tracker.AdvanceAfterPlay(Chainer, ctx);
        Assert.Equal((ComboStage.Finished, ComboStage.Idle), transition);
        Assert.Equal(ComboStage.Idle, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
    }

    [Fact]
    public void OpenerFromFinished_StartsNewChain()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        Play(tracker, Finisher);

        var transition = Play(tracker, Opener);
        Assert.Equal((ComboStage.Finished, ComboStage.Opened), transition);
        Assert.Equal(ComboStage.Opened, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
    }

    [Fact]
    public void NormalAttack_InterruptsChain_FromOpenedAndChained()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        Assert.Equal(1, tracker.ChainCount);

        var ctx = tracker.EvaluateForPlay(NormalAttack);
        Assert.Equal(ComboRole.None, ctx.CardRole);
        Assert.False(ctx.OpenerTriggered);
        Assert.False(ctx.ChainerTriggered);
        Assert.False(ctx.FinisherTriggered);

        var transition = tracker.AdvanceAfterPlay(NormalAttack, ctx);
        Assert.Equal((ComboStage.Chained, ComboStage.Idle), transition);
        Assert.Equal(ComboStage.Idle, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);

        // Chain is broken: a following chainer no longer triggers.
        Assert.False(tracker.EvaluateForPlay(Chainer).ChainerTriggered);
    }

    [Fact]
    public void NormalParry_WithoutModifier_InterruptsChain()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);

        var transition = Play(tracker, NormalParry);
        Assert.Equal((ComboStage.Chained, ComboStage.Idle), transition);
        Assert.Equal(ComboStage.Idle, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
        Assert.False(tracker.EvaluateForPlay(Chainer).ChainerTriggered);
    }

    [Fact]
    public void KeepChainOnDefend_PreservesStageAndChainCountForParry()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        tracker.EnableKeepChainOnDefend();

        var parryTransition = Play(tracker, NormalParry);
        Assert.Equal((ComboStage.Chained, ComboStage.Chained), parryTransition);
        Assert.Equal(ComboStage.Chained, tracker.Stage);
        Assert.Equal(1, tracker.ChainCount);

        // Chain still accepts a finisher after the preserved parry.
        Assert.True(tracker.EvaluateForPlay(Finisher).FinisherTriggered);

        // Non-PARRY cards still interrupt the chain despite the modifier.
        var attackTransition = Play(tracker, NormalAttack);
        Assert.Equal((ComboStage.Chained, ComboStage.Idle), attackTransition);
        Assert.Equal(ComboStage.Idle, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
    }

    [Fact]
    public void KeepChainOnDefend_PreservesOpenedStageForParry()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        tracker.EnableKeepChainOnDefend();

        var transition = Play(tracker, NormalParry);
        Assert.Equal((ComboStage.Opened, ComboStage.Opened), transition);
        Assert.Equal(ComboStage.Opened, tracker.Stage);
        Assert.True(tracker.EvaluateForPlay(Chainer).ChainerTriggered);
    }

    [Fact]
    public void KeepChainOnDefend_MatchesCardTypeCaseInsensitively()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        tracker.EnableKeepChainOnDefend();

        var lowerParry = Card("NONE", "parry");
        var transition = Play(tracker, lowerParry);

        Assert.Equal((ComboStage.Opened, ComboStage.Opened), transition);
        Assert.Equal(ComboStage.Opened, tracker.Stage);
    }

    [Fact]
    public void PreserveFirstFinisher_KeepsChainForFirstFinisher_SecondFinisherEntersFinished()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        Play(tracker, Chainer);
        Assert.Equal(2, tracker.ChainCount);
        tracker.EnablePreserveFirstFinisher();

        var firstCtx = tracker.EvaluateForPlay(Finisher);
        Assert.True(firstCtx.FinisherTriggered);

        var firstTransition = tracker.AdvanceAfterPlay(Finisher, firstCtx);
        Assert.Equal((ComboStage.Chained, ComboStage.Chained), firstTransition);
        Assert.Equal(ComboStage.Chained, tracker.Stage);
        Assert.Equal(2, tracker.ChainCount);
        Assert.True(tracker.FirstFinisherPreservedThisTurn);

        var secondCtx = tracker.EvaluateForPlay(Finisher);
        Assert.True(secondCtx.FinisherTriggered);

        var secondTransition = tracker.AdvanceAfterPlay(Finisher, secondCtx);
        Assert.Equal((ComboStage.Chained, ComboStage.Finished), secondTransition);
        Assert.Equal(ComboStage.Finished, tracker.Stage);
        Assert.Equal(0, tracker.ChainCount);
        Assert.True(tracker.FirstFinisherPreservedThisTurn);
    }

    [Fact]
    public void PreserveFirstFinisher_ChainerBetweenFinishers_StillPreservesOnlyOnce()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        tracker.EnablePreserveFirstFinisher();

        Play(tracker, Finisher);
        Assert.Equal(ComboStage.Chained, tracker.Stage);
        Assert.Equal(1, tracker.ChainCount);

        Play(tracker, Chainer);
        Assert.Equal(ComboStage.Chained, tracker.Stage);
        Assert.Equal(2, tracker.ChainCount);

        var secondFinisher = Play(tracker, Finisher);
        Assert.Equal((ComboStage.Chained, ComboStage.Finished), secondFinisher);
        Assert.Equal(0, tracker.ChainCount);
    }

    [Fact]
    public void PreserveFirstFinisher_FinisherFromIdle_DoesNotConsumePreservation()
    {
        var tracker = new ComboTracker();
        tracker.EnablePreserveFirstFinisher();

        var untriggered = Play(tracker, Finisher);
        Assert.Equal((ComboStage.Idle, ComboStage.Finished), untriggered);
        Assert.False(tracker.FirstFinisherPreservedThisTurn);

        Play(tracker, Opener);
        Play(tracker, Chainer);
        var preserved = Play(tracker, Finisher);
        Assert.Equal((ComboStage.Chained, ComboStage.Chained), preserved);
        Assert.True(tracker.FirstFinisherPreservedThisTurn);
    }

    [Fact]
    public void ResetTurn_ClearsStageCountsAndAllModifiers()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        Play(tracker, Chainer);
        tracker.EnableKeepChainOnDefend();
        tracker.EnablePreserveFirstFinisher();
        Play(tracker, Finisher);

        tracker.ResetTurn();

        var snapshot = tracker.GetSnapshot();
        Assert.Equal(ComboStage.Idle, snapshot.Stage);
        Assert.Equal(0, snapshot.ChainCount);
        Assert.Equal(0, snapshot.CardsPlayedThisTurn);
        Assert.False(snapshot.KeepChainOnDefend);
        Assert.False(snapshot.PreserveFirstFinisher);
        Assert.False(snapshot.FirstFinisherPreservedThisTurn);

        // Modifiers no longer active after reset.
        Assert.True(tracker.EvaluateForPlay(Opener).IsFirstCardOfTurn);
        Assert.Equal((ComboStage.Idle, ComboStage.Opened), Play(tracker, Opener));
        var parryTransition = Play(tracker, NormalParry);
        Assert.Equal((ComboStage.Opened, ComboStage.Idle), parryTransition);
        Assert.Equal(ComboStage.Idle, tracker.Stage);
    }

    [Fact]
    public void EvaluateForPlay_DoesNotMutateState_AndTracksFirstCardOfTurn()
    {
        var tracker = new ComboTracker();
        var before = tracker.GetSnapshot();

        var first = tracker.EvaluateForPlay(Opener);
        Assert.True(first.IsFirstCardOfTurn);
        Assert.Equal(before, tracker.GetSnapshot());

        Play(tracker, Opener);
        var second = tracker.EvaluateForPlay(Chainer);
        Assert.False(second.IsFirstCardOfTurn);
        Assert.Equal(1, tracker.CardsPlayedThisTurn);

        // Calling Evaluate repeatedly is side-effect free.
        var third = tracker.EvaluateForPlay(Chainer);
        Assert.Equal(second, third);
        Assert.Equal(1, tracker.CardsPlayedThisTurn);
        Assert.Equal(ComboStage.Opened, tracker.Stage);
    }

    [Fact]
    public void GetSnapshot_ReflectsCurrentState()
    {
        var tracker = new ComboTracker();
        Play(tracker, Opener);
        Play(tracker, Chainer);
        tracker.EnableKeepChainOnDefend();
        tracker.EnablePreserveFirstFinisher();

        var snapshot = tracker.GetSnapshot();

        Assert.Equal(ComboStage.Chained, snapshot.Stage);
        Assert.Equal(1, snapshot.ChainCount);
        Assert.Equal(2, snapshot.CardsPlayedThisTurn);
        Assert.True(snapshot.KeepChainOnDefend);
        Assert.True(snapshot.PreserveFirstFinisher);
        Assert.False(snapshot.FirstFinisherPreservedThisTurn);
    }

    [Theory]
    [InlineData("OPENER", ComboRole.Opener)]
    [InlineData("opener", ComboRole.Opener)]
    [InlineData("Opener", ComboRole.Opener)]
    [InlineData("CHAINER", ComboRole.Chainer)]
    [InlineData("chainer", ComboRole.Chainer)]
    [InlineData("FINISHER", ComboRole.Finisher)]
    [InlineData("finisher", ComboRole.Finisher)]
    [InlineData("NONE", ComboRole.None)]
    [InlineData("none", ComboRole.None)]
    [InlineData("", ComboRole.None)]
    [InlineData("UNKNOWN", ComboRole.None)]
    public void ParseComboRole_MapsCaseInsensitively_WithNoneFallback(string raw, ComboRole expected)
    {
        Assert.Equal(expected, ComboTracker.ParseComboRole(raw));
    }
}
