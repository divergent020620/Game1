using WenJianLu.Core.Actions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Actions;

public sealed class ActionQueueAndResolverTests
{
    public sealed class ActionStep(Action<CombatActionContext> execute) : ICombatAction
    {
        public void Execute(CombatActionContext context) => execute(context);
    }

    [Fact]
    public void QueuePreservesFifoAndFrontInsertionOrder()
    {
        var queue = new ActionQueue(_ => { }, () => 1, () => 1);
        var a = new ActionStep(_ => { });
        var b = new ActionStep(_ => { });
        var c = new ActionStep(_ => { });
        queue.BeginResolution();
        queue.EnqueueTail(new(a, 0, "a"));
        queue.EnqueueTail(new(b, 0, "b"));
        queue.EnqueueFront(new(c, 1, "c"));
        Assert.True(queue.TryDequeue(out var first));
        Assert.Same(c, first!.Action);
        Assert.True(queue.TryDequeue(out var second));
        Assert.Same(a, second!.Action);
        Assert.True(queue.TryDequeue(out var third));
        Assert.Same(b, third!.Action);
        Assert.False(queue.TryDequeue(out _));
    }

    [Fact]
    public void ClearDerivedActionsKeepsRootActionsInOrder()
    {
        var queue = new ActionQueue(_ => { }, () => 1, () => 1);
        queue.EnqueueTail(new(new ActionStep(_ => { }), 1, "derived"));
        queue.EnqueueTail(new(new ActionStep(_ => { }), 0, "root"));
        queue.ClearDerivedActions();
        Assert.True(queue.TryDequeue(out var root));
        Assert.Equal("root", root!.SourceAction);
        Assert.False(queue.TryDequeue(out _));
    }

    [Theory]
    [InlineData(2, 100, 3, 0)]
    [InlineData(16, 2, 1, 2)]
    public void QueueRejectsOverLimitAndClearsDerivedActions(int depthCap, int budget, int attemptedDepth, int process)
    {
        var events = new List<CombatEvent>();
        var queue = new ActionQueue(events.Add, () => 1, () => 1, depthCap, budget);
        queue.BeginResolution();
        for (int i = 0; i < process; i++)
        {
            queue.EnqueueTail(new(new ActionStep(_ => { }), 0, "root"));
            Assert.True(queue.TryDequeue(out _));
        }
        if (process == 0) queue.EnqueueTail(new(new ActionStep(_ => { }), 1, "remaining"));
        Assert.False(queue.EnqueueFront(new(new ActionStep(_ => { }), attemptedDepth, "rejected")));
        Assert.Equal(0, queue.Count);
        Assert.Single(events.OfType<TriggerDepthCapReachedEvent>());
    }

    [Theory]
    [InlineData(2, 128, 3)]
    [InlineData(16, 3, 3)]
    [InlineData(16, 128, 17)]
    [InlineData(200, 128, 128)]
    public void EngineCapsListenerRecursionWithoutPublishingWarning(int depthCap, int budget, int expectedBlocks)
    {
        var engine = new CombatEngine(depthCap, budget);
        engine.StartCombat(1, [Fixture.Card("guard", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1))], [Fixture.Enemy()]);
        int warningsOnBus = 0;
        using var warning = engine.EventBus.Subscribe<TriggerDepthCapReachedEvent>(_ => warningsOnBus++);
        using var loop = engine.EventBus.Subscribe<BlockGainedEvent>(_ => engine.EnqueueDerivedAction(new ActionStep(c => c.GainBlock("player", 1)), atFront: true));
        var result = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId);
        Assert.True(result.Accepted);
        Assert.Equal(expectedBlocks, engine.GetSnapshot().Player.Block);
        Assert.Single(result.Events.OfType<TriggerDepthCapReachedEvent>());
        Assert.Equal(0, warningsOnBus);
        Assert.Empty(engine.GetSnapshot().Limbo);
    }

    [Fact]
    public void DamageConsumesBlockThenClampsHpAndStopsRemainingEffects()
    {
        var engine = new CombatEngine();
        var attack = Fixture.Card("attack", 0, new CardEffectDefinition("DEAL_DAMAGE", "SINGLE_ENEMY", 8, 8));
        engine.StartCombat(2, [attack], [Fixture.Enemy(hp: 10, block: 5)], cardsPerTurn: 1);
        engine.EndPlayerTurn();
        var result = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId, 0);
        var damage = Assert.Single(result.Events.OfType<DamageDealtEvent>());
        Assert.Equal(5, damage.BlockedAmount);
        Assert.Equal(3, damage.HpLoss);
        Assert.Equal(7, engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(0, engine.GetSnapshot().Enemies[0].Block);
    }

    [Fact]
    public void ResolverAllowsExtensionAndResolvesEffectsInAuthoredOrder()
    {
        var resolver = new EffectResolver();
        resolver.Register("DOUBLE_GUARD", new DoubleGuard());
        var engine = new CombatEngine(effectResolver: resolver);
        var card = Fixture.Card("combo", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 2, 2), new CardEffectDefinition("DOUBLE_GUARD", "SELF", 3, 3));
        engine.StartCombat(1, [card], [Fixture.Enemy()]);
        var result = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId);
        Assert.Equal(new[] { 2, 6 }, result.Events.OfType<BlockGainedEvent>().Select(e => e.Amount));
        Assert.Equal(8, engine.GetSnapshot().Player.Block);
    }

    [Fact]
    public void AlreadyQueuedDerivedActionTripsAtExecutionBudgetAndLeavesRootsUntouched()
    {
        var events = new List<CombatEvent>();
        var queue = new ActionQueue(events.Add, () => 1, () => 1, maxActionsPerResolution: 1);
        queue.BeginResolution();
        queue.EnqueueTail(new(new ActionStep(_ => { }), 0, "first"));
        queue.EnqueueTail(new(new ActionStep(_ => { }), 1, "derived"));
        queue.EnqueueTail(new(new ActionStep(_ => { }), 0, "remaining-root"));
        Assert.True(queue.TryDequeue(out _));
        Assert.False(queue.TryDequeue(out _));
        Assert.Single(events.OfType<TriggerDepthCapReachedEvent>());
        Assert.Equal(1, queue.Count);
        Assert.True(queue.HasTripped);
    }
    private sealed class DoubleGuard : IEffectHandler
    {
        public void Resolve(CardEffectDefinition effect, CombatActionContext context, string sourceId, int? targetEnemyIndex, bool upgraded) => context.GainBlock(sourceId, effect.Base * 2);
    }
}



