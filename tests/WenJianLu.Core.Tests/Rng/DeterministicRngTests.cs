using WenJianLu.Core.Rng;
using Xunit;

namespace WenJianLu.Core.Tests.Rng;

public sealed class DeterministicRngTests
{
    private const ulong MasterSeed = 0xC0FFEE123456789AUL;

    [Fact]
    public void RngContext_SameMasterSeed_ProducesIdenticalStreamsAndState()
    {
        var a = new RngContext(MasterSeed);
        var b = new RngContext(MasterSeed);

        for (int i = 0; i < 256; i++)
        {
            Assert.Equal(a.MapRng.NextUInt64(), b.MapRng.NextUInt64());
            Assert.Equal(a.DeckRng.NextUInt64(), b.DeckRng.NextUInt64());
            Assert.Equal(a.AiRng.NextUInt64(), b.AiRng.NextUInt64());
            Assert.Equal(a.MapRng.NextInt(100), b.MapRng.NextInt(100));
            Assert.Equal(a.DeckRng.NextInt(100), b.DeckRng.NextInt(100));
            Assert.Equal(a.AiRng.NextInt(100), b.AiRng.NextInt(100));
        }

        Assert.Equal(a.MapRng.GetState(), b.MapRng.GetState());
        Assert.Equal(a.DeckRng.GetState(), b.DeckRng.GetState());
        Assert.Equal(a.AiRng.GetState(), b.AiRng.GetState());
    }

    [Fact]
    public void RngContext_StreamsAreIsolated()
    {
        var instanceA = new RngContext(MasterSeed);
        var instanceB = new RngContext(MasterSeed);

        for (int i = 0; i < 100; i++)
        {
            instanceA.MapRng.NextUInt64();
            instanceA.AiRng.NextInt(64);
        }

        var sequenceA = new List<ulong>();
        var sequenceB = new List<ulong>();
        for (int i = 0; i < 200; i++)
        {
            sequenceA.Add(instanceA.DeckRng.NextUInt64());
            sequenceB.Add(instanceB.DeckRng.NextUInt64());
        }

        Assert.Equal(sequenceB, sequenceA);
        Assert.Equal(instanceB.DeckRng.GetState(), instanceA.DeckRng.GetState());
    }

    [Fact]
    public void DeckShuffler_SameSeed_ProducesIdenticalPermutation()
    {
        var first = Enumerable.Range(0, 20).ToList();
        var second = Enumerable.Range(0, 20).ToList();

        DeckShuffler.Shuffle(first, new RngContext(MasterSeed).DeckRng);
        DeckShuffler.Shuffle(second, new RngContext(MasterSeed).DeckRng);

        Assert.Equal(second, first);
        Assert.Equal(Enumerable.Range(0, 20), first.OrderBy(x => x));
    }

    [Fact]
    public void DeckShuffler_FourElementShuffle_IsUniform()
    {
        const int totalShuffles = 24_000;
        var deckRng = new RngContext(MasterSeed).DeckRng;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        var items = new List<int> { 0, 1, 2, 3 };
        for (int i = 0; i < totalShuffles; i++)
        {
            items[0] = 0;
            items[1] = 1;
            items[2] = 2;
            items[3] = 3;
            DeckShuffler.Shuffle(items, deckRng);

            string key = string.Concat(items);
            counts.TryGetValue(key, out int current);
            counts[key] = current + 1;
        }

        Assert.Equal(24, counts.Count);

        double expected = totalShuffles / 24.0;
        double chiSquare = 0;
        foreach (int observed in counts.Values)
        {
            double delta = observed - expected;
            chiSquare += delta * delta / expected;
        }

        Assert.True(
            chiSquare < 41.6,
            $"Chi-square statistic {chiSquare:F3} exceeded threshold 41.6 (23 dof) over {totalShuffles} shuffles.");
    }

    [Fact]
    public void NextInt_InvalidBounds_ThrowsArgumentOutOfRangeException()
    {
        var rng = new DeterministicRng(12345UL);

        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(5, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(10, 5));
    }
}
