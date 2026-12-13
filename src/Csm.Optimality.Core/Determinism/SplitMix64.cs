using System;
using System.Text;

namespace Csm.Optimality.Core.Determinism
{
    /// <summary>
    /// Owned, domain-separated deterministic SplitMix64 PRNG using pure integer arithmetic.
    /// Guarantees identical sequences across platforms, runtimes, and replays.
    /// </summary>
    public struct SplitMix64
    {
        private const ulong GoldenGamma = 0x9E3779B97F4A7C15UL;
        private const ulong MixConst1 = 0xBF58476D1CE4E5B9UL;
        private const ulong MixConst2 = 0x94D049BB133111EBUL;

        public ulong State { get; private set; }

        public SplitMix64(ulong seed)
        {
            State = seed;
        }

        /// <summary>
        /// Creates a domain-separated SplitMix64 instance seeded from (worldSeed, domainId, tick, entityId).
        /// </summary>
        public static SplitMix64 Create(ulong worldSeed, ulong domainId, long tick, long entityId)
        {
            unchecked
            {
                ulong s = Mix64(worldSeed ^ 0x243F6A8885A308D3UL);
                s = Mix64(s ^ (domainId + GoldenGamma));
                s = Mix64(s ^ ((ulong)tick + (GoldenGamma * 2UL)));
                s = Mix64(s ^ ((ulong)entityId + (GoldenGamma * 3UL)));
                return new SplitMix64(s);
            }
        }

        public ulong NextUInt64()
        {
            State += GoldenGamma;
            return Mix64(State);
        }

        /// <summary>
        /// Returns an unbiased integer in [minInclusive, maxExclusive) using integer rejection sampling.
        /// </summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxExclusive),
                    "maxExclusive must be strictly greater than minInclusive.");
            }

            ulong range = (ulong)((long)maxExclusive - (long)minInclusive);
            ulong threshold = unchecked(0UL - range) % range;

            while (true)
            {
                ulong r = NextUInt64();
                if (r >= threshold)
                {
                    return (int)((long)minInclusive + (long)(r % range));
                }
            }
        }

        /// <summary>
        /// Returns a deterministic basis-point value in [0, 10_000].
        /// </summary>
        public int NextBp()
        {
            return NextInt(0, 10001);
        }

        /// <summary>
        /// Returns a deterministic signed basis-point value in [-10_000, +10_000].
        /// </summary>
        public int NextSignedBp()
        {
            return NextInt(-10000, 10001);
        }

        /// <summary>
        /// Deterministic 64-bit FNV-1a hash for UTF-8 strings (replaces non-deterministic string.GetHashCode).
        /// </summary>
        public static ulong HashString64(string value)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            const ulong offsetBasis = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;

            byte[] bytes = Encoding.UTF8.GetBytes(value);
            ulong hash = offsetBasis;
            for (int i = 0; i < bytes.Length; i++)
            {
                hash ^= bytes[i];
                hash *= prime;
            }

            return hash;
        }

        private static ulong Mix64(ulong z)
        {
            z = (z ^ (z >> 30)) * MixConst1;
            z = (z ^ (z >> 27)) * MixConst2;
            return z ^ (z >> 31);
        }
    }
}
