namespace WenJianLu.Core.Rng;

/// <summary>
/// Owns the three independent deterministic random streams used by the game:
/// <see cref="MapRng"/> (map/encounters), <see cref="DeckRng"/> (draw/shuffle)
/// and <see cref="AiRng"/> (enemy decisions). Each stream is derived from the
/// single master seed with its own domain salt and keeps a private state, so
/// drawing from one stream can never disturb the sequence of another.
/// </summary>
public sealed class RngContext
{
    // Distinct 8-byte ASCII domain salts: "MAPRNG01", "DECKRNG1", "AIRNG001".
    public const ulong MapDomainSalt = 0x4D4150524E473031UL;
    public const ulong DeckDomainSalt = 0x4445434B524E4731UL;
    public const ulong AiDomainSalt = 0x4149524E47303031UL;

    public RngContext(ulong masterSeed)
    {
        MasterSeed = masterSeed;
        MapRng = new DeterministicRng(DeriveStreamSeed(masterSeed, MapDomainSalt));
        DeckRng = new DeterministicRng(DeriveStreamSeed(masterSeed, DeckDomainSalt));
        AiRng = new DeterministicRng(DeriveStreamSeed(masterSeed, AiDomainSalt));
    }

    public ulong MasterSeed { get; }

    public DeterministicRng MapRng { get; }

    public DeterministicRng DeckRng { get; }

    public DeterministicRng AiRng { get; }

    private static ulong DeriveStreamSeed(ulong masterSeed, ulong domainSalt)
    {
        // XOR the domain salt into the master seed and run it through the
        // SplitMix64 finalizer so nearby salts produce completely unrelated seeds.
        return DeterministicRng.SplitMix64(masterSeed ^ domainSalt);
    }
}
