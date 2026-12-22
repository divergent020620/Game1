using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;
using Xunit;

namespace WenJianLu.Core.Tests.Deck;

public sealed class DeckZoneManagerTests
{
    private readonly List<CombatEvent> _events = [];
    private long _sequence;
    private long Next() => ++_sequence;
    private static CardInstance Card(int id) => new(id, new CardDefinition("test", "NONE", "BASIC", "SKILL", "NONE", "NONE", false, "NONE", new("test", "", "", 0, []), null));
    private void Move(DeckZoneManager deck, CardInstance card, CardZone from, CardZone to) => deck.Move(card, from, to, "test", _events.Add, Next, 1);
    private void Draw(DeckZoneManager deck, int count) => deck.Draw(count, new DeterministicRng(42), _events.Add, Next, 1);

    [Fact]
    public void ReshuffleCannotDrawResolvingCardFromLimbo()
    {
        var deck = new DeckZoneManager([Card(1), Card(2)]);
        Draw(deck, 2);
        Move(deck, deck.Hand[0], CardZone.Hand, CardZone.Limbo);
        Move(deck, deck.Hand[0], CardZone.Hand, CardZone.DiscardPile);
        Draw(deck, 2);
        Assert.Equal(1, Assert.Single(deck.Limbo).InstanceId);
        Assert.Equal(2, Assert.Single(deck.Hand).InstanceId);
        Assert.Single(_events.OfType<DeckReshuffledEvent>());
        deck.AssertInvariants();
    }

    [Fact]
    public void EleventhCardBurnsToDiscardWithBothEvents()
    {
        var deck = new DeckZoneManager(Enumerable.Range(1, 11).Select(Card));
        Draw(deck, 11);
        Assert.Equal(10, deck.Hand.Count);
        Assert.Equal(11, Assert.Single(deck.DiscardPile).InstanceId);
        Assert.True(_events.OfType<CardDrawnEvent>().Last().BurnedToDiscard);
        var moved = _events.OfType<CardZoneChangedEvent>().Last();
        Assert.Equal(CardZone.DrawPile, moved.FromZone);
        Assert.Equal(CardZone.DiscardPile, moved.ToZone);
        deck.AssertInvariants();
    }

    [Fact]
    public void EmptyDrawPileReshufflesDiscardAndPreservesEveryId()
    {
        var deck = new DeckZoneManager(Enumerable.Range(1, 10).Select(Card));
        Draw(deck, 10);
        deck.DiscardHand(_events.Add, Next, 1);
        Assert.Equal(Enumerable.Range(1, 10), deck.DiscardPile.Select(c => c.InstanceId));
        Draw(deck, 5);
        Assert.Equal(5, deck.Hand.Count);
        Assert.Equal(5, deck.DrawPile.Count);
        Assert.Empty(deck.DiscardPile);
        Assert.Equal(10, Assert.Single(_events.OfType<DeckReshuffledEvent>()).CardCount);
        deck.AssertInvariants();
    }

    [Fact]
    public void InvalidMoveAndDuplicateIdLeaveDeckIntact()
    {
        Assert.Throws<ArgumentException>(() => new DeckZoneManager([Card(1), Card(1)]));
        var deck = new DeckZoneManager([Card(1)]);
        Assert.Throws<InvalidOperationException>(() => Move(deck, deck.DrawPile[0], CardZone.Hand, CardZone.ExhaustPile));
        Assert.Throws<ArgumentOutOfRangeException>(() => Move(deck, deck.DrawPile[0], CardZone.DrawPile, (CardZone)99));
        Assert.Single(deck.DrawPile);
        Assert.Empty(_events);
        deck.AssertInvariants();
    }

    [Fact]
    public void ZonesAreReadOnlyAndExhaustStillCountsTowardConservation()
    {
        var deck = new DeckZoneManager([Card(1), Card(2)]);
        Assert.Throws<NotSupportedException>(() => ((IList<CardInstance>)deck.DrawPile).Clear());
        Move(deck, deck.DrawPile[0], CardZone.DrawPile, CardZone.ExhaustPile);
        Assert.Single(deck.ExhaustPile);
        deck.AssertInvariants();
    }
}
