using WenJianLu.Core.Data;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;

namespace WenJianLu.Core.Deck;

/// <summary>Owns all combat cards. Index zero is the next card drawn.</summary>
public sealed class DeckZoneManager
{
    public const int DefaultHandCap = 10;
    private readonly Dictionary<CardZone, List<CardInstance>> _zones;
    private readonly Dictionary<int, CardInstance> _ownedCards;

    public DeckZoneManager(IEnumerable<CardInstance> cards, int handCap = DefaultHandCap)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentOutOfRangeException.ThrowIfNegative(handCap);
        var initial = cards.ToList();
        if (initial.Any(c => c is null || c.Definition is null || c.InstanceId <= 0) || initial.Select(c => c.InstanceId).Distinct().Count() != initial.Count)
            throw new ArgumentException("Cards must have unique positive instance IDs and definitions.", nameof(cards));
        _ownedCards = initial.ToDictionary(c => c.InstanceId);
        NextInstanceId = initial.Count == 0 ? 1 : initial.Max(c => c.InstanceId) + 1;
        _zones = Enum.GetValues<CardZone>().ToDictionary(z => z, _ => new List<CardInstance>());
        _zones[CardZone.DrawPile].AddRange(initial);
        HandCap = handCap;
        DrawPile = _zones[CardZone.DrawPile].AsReadOnly();
        Hand = _zones[CardZone.Hand].AsReadOnly();
        Limbo = _zones[CardZone.Limbo].AsReadOnly();
        DiscardPile = _zones[CardZone.DiscardPile].AsReadOnly();
        ExhaustPile = _zones[CardZone.ExhaustPile].AsReadOnly();
        AssertInvariants();
    }

    public int HandCap { get; }
    public IReadOnlyList<CardInstance> DrawPile { get; }
    public IReadOnlyList<CardInstance> Hand { get; }
    public IReadOnlyList<CardInstance> Limbo { get; }
    public IReadOnlyList<CardInstance> DiscardPile { get; }
    public IReadOnlyList<CardInstance> ExhaustPile { get; }

    /// <summary>Next globally unique instance ID handed out by <see cref="InjectCard"/>.</summary>
    public int NextInstanceId { get; private set; }

    public void Move(CardInstance card, CardZone from, CardZone to, string reason, Action<CombatEvent> emitEvent, Func<long> nextSeq, int turnNumber)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(emitEvent);
        ArgumentNullException.ThrowIfNull(nextSeq);
        if (!_zones.TryGetValue(from, out var source)) throw new ArgumentOutOfRangeException(nameof(from));
        if (!_zones.TryGetValue(to, out var destination)) throw new ArgumentOutOfRangeException(nameof(to));
        if (from == to || !_ownedCards.TryGetValue(card.InstanceId, out var owned) || !ReferenceEquals(card, owned) || !source.Contains(card))
            throw new InvalidOperationException("Card is not owned by the specified source zone or destination equals source.");
        source.Remove(card);
        destination.Add(card);
        AssertInvariants();
        emitEvent(new CardZoneChangedEvent(nextSeq(), turnNumber, card.InstanceId, card.Definition.Id, from, to, reason));
    }

    public void Draw(int count, DeterministicRng deckRng, Action<CombatEvent> emitEvent, Func<long> nextSeq, int turnNumber)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentNullException.ThrowIfNull(deckRng);
        ArgumentNullException.ThrowIfNull(emitEvent);
        ArgumentNullException.ThrowIfNull(nextSeq);
        for (int i = 0; i < count; i++)
        {
            if (DrawPile.Count == 0)
            {
                if (DiscardPile.Count == 0) break;
                foreach (var discarded in DiscardPile.ToArray())
                    Move(discarded, CardZone.DiscardPile, CardZone.DrawPile, "Reshuffle", emitEvent, nextSeq, turnNumber);
                DeckShuffler.Shuffle(_zones[CardZone.DrawPile], deckRng);
                emitEvent(new DeckReshuffledEvent(nextSeq(), turnNumber, DrawPile.Count));
            }
            var card = DrawPile[0];
            bool burned = Hand.Count >= HandCap;
            Move(card, CardZone.DrawPile, burned ? CardZone.DiscardPile : CardZone.Hand, burned ? "HandCap" : "Draw", emitEvent, nextSeq, turnNumber);
            emitEvent(new CardDrawnEvent(nextSeq(), turnNumber, card.InstanceId, card.Definition.Id, burned));
        }
    }

    /// <summary>Discards every non-retained hand card at end of turn; <c>RetainInHand</c> cards stay in hand.</summary>
    public void DiscardHand(Action<CombatEvent> emitEvent, Func<long> nextSeq, int turnNumber)
    {
        foreach (var card in Hand.ToArray())
            if (!card.Definition.RetainInHand)
                Move(card, CardZone.Hand, CardZone.DiscardPile, "EndTurn", emitEvent, nextSeq, turnNumber);
    }

    /// <summary>
    /// Creates a brand-new card instance with a unique monotonic instance ID and places it in
    /// <paramref name="targetZone"/>. A hand injection over <see cref="HandCap"/> lands in the discard pile.
    /// </summary>
    public CardInstance InjectCard(CardDefinition definition, CardZone targetZone, Action<CombatEvent> emitEvent, Func<long> nextSeq, int turnNumber, bool upgraded = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(emitEvent);
        ArgumentNullException.ThrowIfNull(nextSeq);
        if (!_zones.TryGetValue(targetZone, out var requested)) throw new ArgumentOutOfRangeException(nameof(targetZone));
        var actualZone = targetZone == CardZone.Hand && Hand.Count >= HandCap ? CardZone.DiscardPile : targetZone;
        var card = new CardInstance(NextInstanceId++, definition, upgraded);
        _ownedCards.Add(card.InstanceId, card);
        _zones[actualZone].Add(card);
        AssertInvariants();
        emitEvent(new CardInjectedEvent(nextSeq(), turnNumber, card.InstanceId, definition.Id, actualZone));
        return card;
    }

    /// <summary>
    /// Burns pollution cards currently in hand into the exhaust pile, emitting <see cref="PollutionBurnedEvent"/>
    /// for each. Optionally filtered by card IDs and capped at <paramref name="maxCount"/>.
    /// </summary>
    public IReadOnlyList<CardInstance> BurnPollutionInHand(Action<CombatEvent> emitEvent, Func<long> nextSeq, int turnNumber, string sourceReason, int? maxCount = null, IReadOnlyList<string>? cardIdFilter = null)
    {
        ArgumentNullException.ThrowIfNull(emitEvent);
        ArgumentNullException.ThrowIfNull(nextSeq);
        ArgumentNullException.ThrowIfNull(sourceReason);
        if (maxCount is < 0) throw new ArgumentOutOfRangeException(nameof(maxCount));
        if (maxCount == 0) return Array.Empty<CardInstance>();
        var filter = cardIdFilter is { Count: > 0 } ? new HashSet<string>(cardIdFilter, StringComparer.Ordinal) : null;
        var burned = Hand.Where(c => c.Definition.IsPollution && (filter is null || filter.Contains(c.Definition.Id))).ToList();
        if (maxCount is int limit && burned.Count > limit) burned.RemoveRange(limit, burned.Count - limit);
        foreach (var card in burned)
        {
            Move(card, CardZone.Hand, CardZone.ExhaustPile, sourceReason, emitEvent, nextSeq, turnNumber);
            emitEvent(new PollutionBurnedEvent(nextSeq(), turnNumber, card.InstanceId, card.Definition.Id, sourceReason));
        }
        AssertInvariants();
        return burned.AsReadOnly();
    }

    /// <summary>Moves a card from any zone into the exhaust pile (used for egg hatching and exhaust effects).</summary>
    public void ExhaustCard(CardInstance card, CardZone fromZone, string reason, Action<CombatEvent> emitEvent, Func<long> nextSeq, int turnNumber)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(emitEvent);
        ArgumentNullException.ThrowIfNull(nextSeq);
        Move(card, fromZone, CardZone.ExhaustPile, reason, emitEvent, nextSeq, turnNumber);
    }

    public void AssertInvariants()
    {
        var seen = new HashSet<int>();
        foreach (var card in _zones.Values.SelectMany(z => z))
            if (!seen.Add(card.InstanceId) || !_ownedCards.TryGetValue(card.InstanceId, out var owned) || !ReferenceEquals(owned, card))
                throw new InvalidOperationException("A card is duplicated or does not belong to this deck.");
        if (seen.Count != _ownedCards.Count) throw new InvalidOperationException("Total card count is not conserved.");
    }
}
