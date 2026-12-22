namespace WenJianLu.Core.Data;

public static class StarterDeckBuilder
{
    public const int StarterDeckSize = 10;

    public static IReadOnlyList<CardDefinition> BuildStarterDeck(CardCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (catalog.StarterDeckCardIds.Count != StarterDeckSize)
        {
            throw new DataValidationException(
                "starterDeck",
                $"Starter deck must contain exactly {StarterDeckSize} cards, but contains {catalog.StarterDeckCardIds.Count}.");
        }

        var cards = new List<CardDefinition>(StarterDeckSize);
        for (int index = 0; index < catalog.StarterDeckCardIds.Count; index++)
        {
            string cardId = catalog.StarterDeckCardIds[index];
            if (!catalog.CardsById.TryGetValue(cardId, out var card))
            {
                throw new DataValidationException(
                    $"starterDeck[{index}]",
                    $"Starter deck references unknown card ID '{cardId}'.");
            }

            cards.Add(card);
        }

        return Array.AsReadOnly(cards.ToArray());
    }
}
