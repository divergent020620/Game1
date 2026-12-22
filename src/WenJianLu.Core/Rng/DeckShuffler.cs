namespace WenJianLu.Core.Rng;

/// <summary>Unbiased Fisher-Yates shuffle driven by the dedicated deck stream.</summary>
public static class DeckShuffler
{
    /// <summary>
    /// Shuffles <paramref name="items"/> in place using Fisher-Yates with
    /// <see cref="DeterministicRng.NextInt(int)"/> (rejection sampled, so every
    /// permutation is equally likely). Same seed yields the same permutation.
    /// </summary>
    public static void Shuffle<T>(IList<T> items, DeterministicRng deckRng)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(deckRng);

        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = deckRng.NextInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
