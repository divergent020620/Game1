using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;
using Xunit;

namespace WenJianLu.Core.Tests.Deck;

public sealed class Sprint2DeckTests
{
    private readonly List<CombatEvent> _events = [];
    private long _sequence;
    private long Next() => ++_sequence;

    private static CardDefinition Definition(string id, bool isPollution = false, bool retainInHand = false) =>
        new(id, "NONE", "BASIC", "SKILL", "NONE", "NONE", false, "NONE",
            new("test", "", "", 0, []), null, isPollution, false, false, retainInHand);

    private static CardInstance Card(int id, string? cardId = null, bool isPollution = false, bool retainInHand = false) =>
        new(id, Definition(cardId ?? "test", isPollution, retainInHand));

    private CardInstance Inject(DeckZoneManager deck, CardDefinition definition, CardZone zone) =>
        deck.InjectCard(definition, zone, _events.Add, Next, 1);

    private void Draw(DeckZoneManager deck, int count) =>
        deck.Draw(count, new DeterministicRng(42), _events.Add, Next, 1);

    [Fact]
    public void InjectCardAllocatesMonotonicUniqueIdsAcrossZones()
    {
        var deck = new DeckZoneManager([Card(3), Card(7)]);
        Assert.Equal(8, deck.NextInstanceId);

        var toDraw = Inject(deck, Definition("pol_whisper", isPollution: true), CardZone.DrawPile);
        var toHand = Inject(deck, Definition("pol_egg", isPollution: true, retainInHand: true), CardZone.Hand);
        var toDiscard = Inject(deck, Definition("pol_madness", isPollution: true, retainInHand: true), CardZone.DiscardPile);

        Assert.Equal(8, toDraw.InstanceId);
        Assert.Equal(9, toHand.InstanceId);
        Assert.Equal(10, toDiscard.InstanceId);
        Assert.Equal(11, deck.NextInstanceId);

        Assert.Contains(deck.DrawPile, c => ReferenceEquals(c, toDraw));
        Assert.Contains(deck.Hand, c => ReferenceEquals(c, toHand));
        Assert.Contains(deck.DiscardPile, c => ReferenceEquals(c, toDiscard));
        Assert.Equal(5, deck.DrawPile.Count + deck.Hand.Count + deck.Limbo.Count + deck.DiscardPile.Count + deck.ExhaustPile.Count);

        var injected = _events.OfType<CardInjectedEvent>().ToArray();
        Assert.Equal(3, injected.Length);
        Assert.Equal([CardZone.DrawPile, CardZone.Hand, CardZone.DiscardPile], injected.Select(e => e.TargetZone));
        Assert.Equal([8, 9, 10], injected.Select(e => e.CardInstanceId));
        Assert.Equal(["pol_whisper", "pol_egg", "pol_madness"], injected.Select(e => e.CardId));
        deck.AssertInvariants();
    }

    [Fact]
    public void EmptyDeckStartsInstanceIdsAtOneAndOverflowHandInjectionLandsInDiscard()
    {
        var deck = new DeckZoneManager([]);
        Assert.Equal(1, deck.NextInstanceId);
        var first = Inject(deck, Definition("pol_whisper", isPollution: true), CardZone.DrawPile);
        Assert.Equal(1, first.InstanceId);

        var full = new DeckZoneManager(Enumerable.Range(1, 10).Select(i => Card(i)));
        Draw(full, 10);
        Assert.Equal(10, full.Hand.Count);

        var overflow = Inject(full, Definition("pol_egg", isPollution: true, retainInHand: true), CardZone.Hand);

        Assert.Equal(11, overflow.InstanceId);
        Assert.Equal(10, full.Hand.Count);
        Assert.Contains(full.DiscardPile, c => ReferenceEquals(c, overflow));
        var injected = _events.OfType<CardInjectedEvent>().Last();
        Assert.Equal(CardZone.DiscardPile, injected.TargetZone);
        Assert.Equal(11, injected.CardInstanceId);
        full.AssertInvariants();
    }

    [Fact]
    public void BurnPollutionInHandBurnsEveryPollutionCardIntoExhaust()
    {
        var deck = new DeckZoneManager(
        [
            Card(1, "strike"),
            Card(2, "pol_whisper", isPollution: true),
            Card(3, "pol_egg", isPollution: true, retainInHand: true),
            Card(4, "defend"),
            Card(5, "pol_madness", isPollution: true, retainInHand: true),
        ]);
        Draw(deck, 5);

        var burned = deck.BurnPollutionInHand(_events.Add, Next, 1, "AuditLedger");

        Assert.Equal([2, 3, 5], burned.Select(c => c.InstanceId));
        Assert.Equal([2, 3, 5], deck.ExhaustPile.Select(c => c.InstanceId));
        Assert.Equal([1, 4], deck.Hand.Select(c => c.InstanceId));
        Assert.Empty(deck.DiscardPile);

        var burnEvents = _events.OfType<PollutionBurnedEvent>().ToArray();
        Assert.Equal([2, 3, 5], burnEvents.Select(e => e.CardInstanceId));
        Assert.Equal(["pol_whisper", "pol_egg", "pol_madness"], burnEvents.Select(e => e.CardId));
        Assert.All(burnEvents, e => Assert.Equal("AuditLedger", e.SourceReason));
        Assert.Equal(3, _events.OfType<CardZoneChangedEvent>().Count(e => e.ToZone == CardZone.ExhaustPile && e.Reason == "AuditLedger"));
        deck.AssertInvariants();
    }

    [Fact]
    public void BurnPollutionInHandHonoursCardFilterAndMaxCount()
    {
        var deck = new DeckZoneManager(
        [
            Card(1, "strike"),
            Card(2, "pol_whisper", isPollution: true),
            Card(3, "pol_whisper", isPollution: true),
            Card(4, "pol_egg", isPollution: true, retainInHand: true),
            Card(5, "pol_madness", isPollution: true, retainInHand: true),
        ]);
        Draw(deck, 5);

        var burned = deck.BurnPollutionInHand(_events.Add, Next, 2, "CardExorcise", maxCount: 1, cardIdFilter: ["pol_whisper"]);

        var only = Assert.Single(burned);
        Assert.Equal(2, only.InstanceId);
        Assert.Equal("pol_whisper", only.Definition.Id);
        Assert.Equal([2], deck.ExhaustPile.Select(c => c.InstanceId));
        Assert.Equal([1, 3, 4, 5], deck.Hand.Select(c => c.InstanceId));
        var burnedEvent = Assert.Single(_events.OfType<PollutionBurnedEvent>());
        Assert.Equal(2, burnedEvent.CardInstanceId);
        Assert.Equal("CardExorcise", burnedEvent.SourceReason);

        var none = deck.BurnPollutionInHand(_events.Add, Next, 2, "CardExorcise", maxCount: 1, cardIdFilter: ["strike"]);
        Assert.Empty(none);
        Assert.Single(_events.OfType<PollutionBurnedEvent>());
        deck.AssertInvariants();
    }

    [Fact]
    public void DiscardHandRetainsRetainInHandCardsAndDiscardsTheRest()
    {
        var deck = new DeckZoneManager(
        [
            Card(1, "strike"),
            Card(2, "pol_madness", isPollution: true, retainInHand: true),
            Card(3, "defend"),
            Card(4, "pol_egg", isPollution: true, retainInHand: true),
        ]);
        Draw(deck, 4);

        deck.DiscardHand(_events.Add, Next, 1);

        Assert.Equal([2, 4], deck.Hand.Select(c => c.InstanceId));
        Assert.Equal([1, 3], deck.DiscardPile.Select(c => c.InstanceId));
        Assert.Equal(2, _events.OfType<CardZoneChangedEvent>().Count(e => e.FromZone == CardZone.Hand && e.ToZone == CardZone.DiscardPile && e.Reason == "EndTurn"));
        deck.AssertInvariants();
    }

    [Fact]
    public void ExhaustCardMovesHandCardIntoExhaustPile()
    {
        var deck = new DeckZoneManager([Card(1, "pol_egg", isPollution: true, retainInHand: true), Card(2, "strike")]);
        Draw(deck, 2);
        var egg = deck.Hand[0];

        deck.ExhaustCard(egg, CardZone.Hand, "EggHatch", _events.Add, Next, 3);

        Assert.Equal([1], deck.ExhaustPile.Select(c => c.InstanceId));
        Assert.Equal([2], deck.Hand.Select(c => c.InstanceId));
        var moved = _events.OfType<CardZoneChangedEvent>().Last();
        Assert.Equal(CardZone.Hand, moved.FromZone);
        Assert.Equal(CardZone.ExhaustPile, moved.ToZone);
        Assert.Equal("EggHatch", moved.Reason);
        Assert.Equal(3, moved.TurnNumber);
        deck.AssertInvariants();
    }

    [Fact]
    public void CardInstanceSnapshotIsolatesRuntimeCounterFromLaterMutations()
    {
        var card = Card(1, "pol_egg", isPollution: true, retainInHand: true);
        Assert.Equal(0, card.RuntimeCounter);
        Assert.Equal(0, card.ToSnapshot().RuntimeCounter);

        card.IncrementRuntimeCounter();
        var firstTurnSnapshot = card.ToSnapshot();
        Assert.Equal(1, firstTurnSnapshot.RuntimeCounter);
        Assert.Equal(1, card.RuntimeCounter);

        card.IncrementRuntimeCounter();
        var secondTurnSnapshot = card.ToSnapshot();

        Assert.Equal(2, card.RuntimeCounter);
        Assert.Equal(2, secondTurnSnapshot.RuntimeCounter);
        Assert.Equal(1, firstTurnSnapshot.RuntimeCounter);
        Assert.NotEqual(firstTurnSnapshot, secondTurnSnapshot);
        Assert.Equal(1, firstTurnSnapshot.InstanceId);
        Assert.True(firstTurnSnapshot.Upgraded == card.Upgraded);

        card.ResetRuntimeCounter();
        Assert.Equal(0, card.RuntimeCounter);
        Assert.Equal(1, firstTurnSnapshot.RuntimeCounter);
        Assert.Equal(2, secondTurnSnapshot.RuntimeCounter);
    }
}
