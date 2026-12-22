using WenJianLu.Core.Actions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Tests.Actions;
using Xunit;

namespace WenJianLu.Core.Tests.Engine;

public sealed class CombatBoundaryTests
{
    [Fact]
    public void DrawEffectCannotReshuffleItsOwnResolvingCard()
    {
        var engine = new CombatEngine();
        var draw = Fixture.Card("draw", 0, new CardEffectDefinition("DRAW_CARDS", "SELF", 2, 2));
        var guard = Fixture.Card("guard", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1));
        engine.StartCombat(1, [draw, guard], [Fixture.Enemy()]);
        var guardCard = engine.GetSnapshot().Hand.Single(c => c.Definition.Id == "guard");
        engine.PlayCard(guardCard.InstanceId);
        int drawingId = engine.GetSnapshot().Hand.Single().InstanceId;
        using var observed = engine.EventBus.Subscribe<DeckReshuffledEvent>(_ =>
        {
            Assert.Equal(drawingId, Assert.Single(engine.GetSnapshot().Limbo).InstanceId);
            Assert.DoesNotContain(engine.GetSnapshot().DrawPile, c => c.InstanceId == drawingId);
        });
        var result = engine.PlayCard(drawingId);
        Assert.Single(result.Events.OfType<DeckReshuffledEvent>());
        Assert.Equal(guardCard.InstanceId, Assert.Single(engine.GetSnapshot().Hand).InstanceId);
        Assert.Equal(drawingId, Assert.Single(engine.GetSnapshot().DiscardPile).InstanceId);
    }

    [Fact]
    public void FrontDerivedReactionRunsBeforeRemainingRootEffect()
    {
        var engine = new CombatEngine();
        var card = Fixture.Card("two", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1), new CardEffectDefinition("GAIN_BLOCK", "SELF", 3, 3));
        engine.StartCombat(1, [card], [Fixture.Enemy()]);
        using var listener = engine.EventBus.Subscribe<BlockGainedEvent>(e =>
        {
            if (e.Amount == 1) Assert.True(engine.EnqueueDerivedAction(new ActionQueueAndResolverTests.ActionStep(c => c.GainBlock("player", 2)), atFront: true));
        });
        var result = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId);
        Assert.Equal(new[] { 1, 2, 3 }, result.Events.OfType<BlockGainedEvent>().Select(e => e.Amount));
    }

    [Fact]
    public void PlayerBlockAbsorbsEnemyDamageAndResetsAtNextPlayerTurn()
    {
        var engine = new CombatEngine();
        engine.StartCombat(1, [Fixture.Card("guard", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 4, 4))], [Fixture.Enemy(damage: 6)]);
        engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId);
        var result = engine.EndPlayerTurn();
        var hit = Assert.Single(result.Events.OfType<DamageDealtEvent>());
        Assert.Equal(4, hit.BlockedAmount);
        Assert.Equal(2, hit.HpLoss);
        Assert.Equal(58, engine.GetSnapshot().Player.Hp);
        Assert.Equal(0, engine.GetSnapshot().Player.Block);
    }

    [Fact]
    public void EnemyBlockExpiresAtEnemyTurnStartAndIntentLoops()
    {
        var engine = new CombatEngine();
        engine.StartCombat(1, [], [Fixture.Dummy()]);
        engine.EndPlayerTurn();
        Assert.Equal("蓄势", engine.GetSnapshot().Enemies[0].CurrentIntent.Name);
        engine.EndPlayerTurn();
        Assert.Equal(5, engine.GetSnapshot().Enemies[0].Block);
        Assert.Equal(2, engine.GetSnapshot().Enemies[0].IntentLoopIndex);
        engine.EndPlayerTurn();
        Assert.Equal(0, engine.GetSnapshot().Enemies[0].Block);
        Assert.Equal(0, engine.GetSnapshot().Enemies[0].IntentLoopIndex);
        Assert.Equal("轻拍", engine.GetSnapshot().Enemies[0].CurrentIntent.Name);
        Assert.Equal(46, engine.GetSnapshot().Player.Hp);
    }

    [Fact]
    public void EnemyPhaseRejectsReentrantPlayAndCapturedContextExpires()
    {
        CombatActionContext? captured = null;
        var engine = new CombatEngine();
        engine.StartCombat(1, [Fixture.Card("guard", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1))], [Fixture.Enemy()]);
        using var derived = engine.EventBus.Subscribe<CardPlayedEvent>(_ => engine.EnqueueDerivedAction(new ActionQueueAndResolverTests.ActionStep(c => captured = c)));
        engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId);
        Assert.NotNull(captured);
        string hash = engine.ComputeStateHash();
        Assert.Throws<InvalidOperationException>(() => captured.GainBlock("player", 100));
        Assert.Equal(hash, engine.ComputeStateHash());
        using var enemyTurn = engine.EventBus.Subscribe<TurnStartedEvent>(e =>
        {
            if (e.ActorSide != CombatSide.Enemy) return;
            Assert.Equal(CombatPhase.EnemyTurn, engine.GetSnapshot().Phase);
            Assert.False(engine.PlayCard(1, 0).Accepted);
        });
        engine.EndPlayerTurn();
    }

    [Fact]
    public void FuseBudgetResetsBetweenCommands()
    {
        var engine = new CombatEngine(maxActionsPerResolution: 1);
        engine.StartCombat(1, [Fixture.Card("guard", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1))], [Fixture.Enemy()]);
        using var loop = engine.EventBus.Subscribe<BlockGainedEvent>(_ => engine.EnqueueDerivedAction(new ActionQueueAndResolverTests.ActionStep(c => c.GainBlock("player", 1))));
        var first = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId);
        Assert.Single(first.Events.OfType<TriggerDepthCapReachedEvent>());
        engine.EndPlayerTurn();
        var second = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId);
        Assert.Single(second.Events.OfType<BlockGainedEvent>());
        Assert.Single(second.Events.OfType<TriggerDepthCapReachedEvent>());
    }
}
