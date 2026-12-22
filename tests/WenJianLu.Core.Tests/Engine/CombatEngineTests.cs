using WenJianLu.Core.Tests.Actions;
using WenJianLu.Core.Actions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Engine;

public sealed class CombatEngineTests
{
    [Fact]
    public void StartInitializesDefaultPlayerDeckAndIntent()
    {
        var engine = new CombatEngine();
        var result = engine.StartCombat(202601, Fixture.StarterDeck(), [Fixture.Dummy()]);
        var state = engine.GetSnapshot();
        Assert.True(result.Accepted);
        Assert.Equal(1, state.TurnNumber);
        Assert.Equal(CombatPhase.PlayerTurn, state.Phase);
        Assert.Equal(60, state.Player.Hp);
        Assert.Equal(60, state.Player.MaxHp);
        Assert.Equal(3, state.Player.CurrentQi);
        Assert.Equal(0, state.Player.Block);
        Assert.Equal(5, state.Hand.Count);
        Assert.Equal(5, state.DrawPile.Count);
        Assert.Empty(state.Limbo);
        Assert.Empty(state.DiscardPile);
        Assert.Empty(state.ExhaustPile);
        Assert.Single(result.Events.OfType<EnemyIntentDeclaredEvent>());
        Assert.IsType<CombatStartedEvent>(result.Events[0]);
    }

    [Fact]
    public void InvalidCardQiAndTargetsAreRejectedWithoutAnySideEffects()
    {
        var engine = new CombatEngine();
        var costly = Fixture.Card("costly", 4, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1));
        var hit = Fixture.Card("hit", 0, new CardEffectDefinition("DEAL_DAMAGE", "SINGLE_ENEMY", 5, 5));
        engine.StartCombat(1, [costly, hit], [Fixture.Enemy()]);
        AssertRejectedUnchanged(engine, () => engine.PlayCard(999));
        AssertRejectedUnchanged(engine, () => engine.PlayCard(engine.GetSnapshot().Hand.Single(c => c.Definition.Id == "costly").InstanceId));
        int id = engine.GetSnapshot().Hand.Single(c => c.Definition.Id == "hit").InstanceId;
        AssertRejectedUnchanged(engine, () => engine.PlayCard(id));
        AssertRejectedUnchanged(engine, () => engine.PlayCard(id, -1));
        AssertRejectedUnchanged(engine, () => engine.PlayCard(id, 1));
    }

    [Fact]
    public void DeadEnemyAndFinishedCombatCommandsAreRejected()
    {
        var engine = new CombatEngine();
        engine.StartCombat(1, Enumerable.Repeat(Fixture.Card("hit", 0, new CardEffectDefinition("DEAL_DAMAGE", "SINGLE_ENEMY", 50, 50)), 3).ToArray(), [Fixture.Enemy(1), Fixture.Enemy(1)]);
        Assert.True(engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId, 0).Accepted);
        AssertRejectedUnchanged(engine, () => engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId, 0));
        var won = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId, 1);
        Assert.Equal(CombatOutcome.Victory, engine.GetSnapshot().Outcome);
        Assert.Single(won.Events.OfType<CombatEndedEvent>());
        Assert.Empty(engine.GetSnapshot().Limbo);
        AssertRejectedUnchanged(engine, () => engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId, 1));
        AssertRejectedUnchanged(engine, engine.EndPlayerTurn);
    }

    [Fact]
    public void LethalEffectStopsFurtherEffectsAndEnemyDeathStopsFurtherTurns()
    {
        var engine = new CombatEngine();
        engine.StartCombat(1, [Fixture.Card("lethal", 0, new CardEffectDefinition("DEAL_DAMAGE", "SINGLE_ENEMY", 100, 100), new CardEffectDefinition("GAIN_BLOCK", "SELF", 9, 9))], [Fixture.Enemy(1)]);
        var result = engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId, 0);
        Assert.Equal(1, Assert.Single(result.Events.OfType<DamageDealtEvent>()).HpLoss);
        Assert.Empty(result.Events.OfType<BlockGainedEvent>());
        Assert.Equal(CombatPhase.Ended, engine.GetSnapshot().Phase);
        var defeat = new CombatEngine();
        defeat.StartCombat(1, [], [Fixture.Enemy(damage: 99), Fixture.Enemy(damage: 99)]);
        var lost = defeat.EndPlayerTurn();
        Assert.Equal(0, defeat.GetSnapshot().Player.Hp);
        Assert.Equal(CombatOutcome.Defeat, defeat.GetSnapshot().Outcome);
        Assert.Single(lost.Events.OfType<DamageDealtEvent>());
        Assert.IsType<CombatEndedEvent>(lost.Events.Last());
    }

    [Fact]
    public void ThreeRepositoryDeckTurnsMatchDummyIntentValues()
    {
        var engine = new CombatEngine();
        engine.StartCombat(202601, Fixture.StarterDeck(), [Fixture.Dummy()]);
        for (int turn = 1; turn <= 3; turn++)
        {
            // Exercise damage, guard and draw while retaining hand-authored intent expectations below.
            while (engine.GetSnapshot().Hand.FirstOrDefault(c => c.Definition.NormalState.Cost <= engine.GetSnapshot().Player.CurrentQi) is { } card)
                Assert.True(engine.PlayCard(card.InstanceId, 0).Accepted);
            var result = engine.EndPlayerTurn();
            Assert.True(result.Accepted);
            Assert.Equal(turn + 1, engine.GetSnapshot().TurnNumber);
            Assert.Equal(3, engine.GetSnapshot().Player.CurrentQi);
            Assert.Equal(0, engine.GetSnapshot().Player.Block);
            Assert.Equal(5, engine.GetSnapshot().Hand.Count);
            if (turn == 1) Assert.Equal(6, Assert.Single(result.Events.OfType<DamageDealtEvent>()).RawAmount);
            if (turn == 2) Assert.Equal(5, Assert.Single(result.Events.OfType<BlockGainedEvent>()).Amount);
            if (turn == 3) Assert.Equal(8, Assert.Single(result.Events.OfType<DamageDealtEvent>()).RawAmount);
            AssertZoneInvariants(engine.GetSnapshot(), 10);
        }
        Assert.NotEmpty(engine.AllEvents.OfType<DeckReshuffledEvent>());
    }

    [Fact]
    public void SameSeedAndCommandsProduceEqualEventsAndHashes()
    {
        var first = new CombatEngine();
        var second = new CombatEngine();
        var deck = Fixture.StarterDeck();
        var enemy = Fixture.Dummy();
        first.StartCombat(202601, deck, [enemy]);
        second.StartCombat(202601, deck, [enemy]);
        for (int turn = 0; turn < 3; turn++)
        {
            while (first.GetSnapshot().Hand.FirstOrDefault(c => c.Definition.NormalState.Cost <= first.GetSnapshot().Player.CurrentQi) is { } card)
            {
                Assert.True(first.PlayCard(card.InstanceId, 0).Accepted);
                Assert.True(second.PlayCard(card.InstanceId, 0).Accepted);
            }
            Assert.True(first.EndPlayerTurn().Accepted);
            Assert.True(second.EndPlayerTurn().Accepted);
            Assert.Equal(first.ComputeStateHash(), second.ComputeStateHash());
        }
        Assert.Equal(first.AllEvents.ToArray(), second.AllEvents.ToArray());
        Assert.Matches("^[0-9a-f]{64}$", first.ComputeStateHash());
    }

    [Fact]
    public void TenThousandLegalBotActionsPreserveZonesHpAndEventSequence()
    {
        var rng = new Random(202601);
        var deck = Fixture.StarterDeck();
        var enemy = Fixture.Dummy();
        CombatEngine? engine = null;
        int games = 0;
        long lastSequence = 0;
        for (int step = 0; step < 10000; step++)
        {
            if (engine is null || engine.GetSnapshot().Outcome != CombatOutcome.Ongoing)
            {
                engine = new CombatEngine();
                engine.StartCombat((ulong)++games, deck, [enemy]);
                lastSequence = engine.AllEvents.Last().Sequence;
            }
            var snapshot = engine.GetSnapshot();
            var legal = snapshot.Hand.Where(c => c.Definition.NormalState.Cost <= snapshot.Player.CurrentQi).ToArray();
            var result = legal.Length > 0 && rng.Next(4) != 0 ? engine.PlayCard(legal[rng.Next(legal.Length)].InstanceId, 0) : engine.EndPlayerTurn();
            Assert.True(result.Accepted);
            AssertZoneInvariants(engine.GetSnapshot(), 10);
            Assert.True(engine.GetSnapshot().Player.Hp >= 0);
            Assert.All(engine.GetSnapshot().Enemies, e => Assert.True(e.Hp >= 0));
            foreach (var e in result.Events)
            {
                Assert.True(e.Sequence > lastSequence);
                lastSequence = e.Sequence;
            }
        }
        Assert.True(games > 1);
    }

    [Fact]
    public void SnapshotsAndCommandBatchesAreDetachedReadOnlyViews()
    {
        var engine = new CombatEngine();
        var started = engine.StartCombat(1, Fixture.StarterDeck(), [Fixture.Dummy()]);
        var snapshot = engine.GetSnapshot();
        Assert.Throws<NotSupportedException>(() => ((IList<CardInstanceSnapshot>)snapshot.Hand).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<CombatEvent>)started.Events).Clear());
        engine.EndPlayerTurn();
        Assert.Equal(1, snapshot.TurnNumber);
        Assert.Equal(5, snapshot.Hand.Count);
        Assert.Equal(60, snapshot.Player.Hp);
    }

    [Fact]
    public void ReentrantCommandsAndDerivedActionsOutsideCallbacksCannotChangeState()
    {
        var engine = new CombatEngine();
        engine.StartCombat(1, [Fixture.Card("guard", 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1))], [Fixture.Enemy()]);
        Assert.False(engine.EnqueueDerivedAction(new ActionQueueAndResolverTests.ActionStep(c => c.GainBlock("player", 99))));
        using var sub = engine.EventBus.Subscribe<BlockGainedEvent>(_ =>
        {
            Assert.False(engine.EndPlayerTurn().Accepted);
            Assert.False(engine.StartCombat(99, [], []).Accepted);
        });
        Assert.True(engine.PlayCard(engine.GetSnapshot().Hand[0].InstanceId).Accepted);
        Assert.Equal(1, engine.GetSnapshot().TurnNumber);
        Assert.Equal(1, engine.GetSnapshot().Player.Block);
    }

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

    private static void AssertZoneInvariants(CombatSnapshot state, int total)
    {
        var cards = state.DrawPile.Concat(state.Hand).Concat(state.Limbo).Concat(state.DiscardPile).Concat(state.ExhaustPile).ToArray();
        Assert.Equal(total, cards.Length);
        Assert.Equal(Enumerable.Range(1, total), cards.Select(c => c.InstanceId).Order());
    }
}


