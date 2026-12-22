namespace WenJianLu.Core.Rng;

/// <summary>
/// Bit-reproducible pseudo-random number generator implemented in pure C#:
/// a SplitMix64 seeder feeding the Xoshiro256** state transition.
/// Deliberately avoids <see cref="System.Random"/>, whose algorithm is not
/// guaranteed to stay identical across .NET runtime versions and whose internal
/// state cannot be read back for deterministic state hashing.
/// </summary>
public sealed class DeterministicRng
{
    private const ulong Gamma = 0x9E3779B97F4A7C15UL;

    private ulong _s0;
    private ulong _s1;
    private ulong _s2;
    private ulong _s3;

    /// <summary>Seeds the Xoshiro256** state from <paramref name="seed"/> via four SplitMix64 outputs.</summary>
    public DeterministicRng(ulong seed)
    {
        ulong state = seed;
        _s0 = NextSplitMix64(ref state);
        _s1 = NextSplitMix64(ref state);
        _s2 = NextSplitMix64(ref state);
        _s3 = NextSplitMix64(ref state);

        // Xoshiro requires a non-zero state; SplitMix64 never yields all zeros
        // in practice, but keep the invariant explicit.
        if ((_s0 | _s1 | _s2 | _s3) == 0UL)
        {
            _s0 = Gamma;
        }
    }

    /// <summary>Stateless SplitMix64 step (state increment + finalizer), used to derive domain seeds.</summary>
    public static ulong SplitMix64(ulong state)
    {
        return MixFinalize(state + Gamma);
    }

    /// <summary>Returns the next 64-bit output of Xoshiro256**.</summary>
    public ulong NextUInt64()
    {
        ulong result = RotateLeft(_s1 * 5UL, 7) * 9UL;
        ulong t = _s1 << 17;

        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;

        _s2 ^= t;
        _s3 = RotateLeft(_s3, 45);

        return result;
    }

    /// <summary>
    /// Returns an unbiased value in [0, <paramref name="maxExclusive"/>).
    /// Uses rejection sampling so modulo bias cannot skew distributions (critical for shuffles).
    /// </summary>
    public int NextInt(int maxExclusive)
    {
        if (maxExclusive <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxExclusive),
                maxExclusive,
                "maxExclusive must be greater than zero.");
        }

        return (int)NextBoundedUInt64((ulong)maxExclusive);
    }

    /// <summary>Returns an unbiased value in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxExclusive),
                maxExclusive,
                $"maxExclusive ({maxExclusive}) must be greater than minInclusive ({minInclusive}).");
        }

        ulong range = (ulong)((long)maxExclusive - (long)minInclusive);
        ulong offset = NextBoundedUInt64(range);
        return (int)((long)minInclusive + (long)offset);
    }

    /// <summary>Captures the full internal state for deterministic state hashing.</summary>
    public (ulong S0, ulong S1, ulong S2, ulong S3) GetState()
    {
        return (_s0, _s1, _s2, _s3);
    }

    /// <summary>Restores the exact 256-bit Xoshiro256** internal state from a persisted node snapshot.</summary>
    public void RestoreState(ulong s0, ulong s1, ulong s2, ulong s3)
    {
        if ((s0 | s1 | s2 | s3) == 0UL)
        {
            throw new ArgumentException("Xoshiro256** state cannot be all zeros.");
        }

        _s0 = s0;
        _s1 = s1;
        _s2 = s2;
        _s3 = s3;
    }

    private ulong NextBoundedUInt64(ulong range)
    {
        // Reject the lowest (2^64 mod range) outputs so every residue is equally likely.
        ulong threshold = unchecked(0UL - range) % range;
        while (true)
        {
            ulong candidate = NextUInt64();
            if (candidate >= threshold)
            {
                return candidate % range;
            }
        }
    }

    private static ulong NextSplitMix64(ref ulong state)
    {
        state += Gamma;
        return MixFinalize(state);
    }

    private static ulong MixFinalize(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static ulong RotateLeft(ulong value, int shift)
    {
        return (value << shift) | (value >> (64 - shift));
    }
}
