using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// Deterministic SplitMix64 stream. Cave generation never uses UnityEngine.Random or System.Random,
    /// so a world seed gives the same cave on every machine and every run.
    /// </summary>
    public sealed class CaveRandom
    {
        const ulong Gamma = 0x9E3779B97F4A7C15UL;
        ulong state;

        public CaveRandom(ulong seed) { state = seed; }

        static ulong Finish(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>Hashes a world seed, a generation attempt and a salt (which stage is asking) into one stream seed.</summary>
        public static ulong Derive(int worldSeed, int attempt, int salt)
        {
            ulong a = Finish((ulong)(uint)worldSeed ^ ((ulong)(uint)salt << 32) ^ Gamma);
            return Finish(a + (ulong)(uint)attempt * Gamma);
        }

        public ulong NextU64()
        {
            state += Gamma;
            return Finish(state);
        }

        /// <summary>Uniform in [0, 1).</summary>
        public double NextDouble() => (NextU64() >> 11) * (1.0 / 9007199254740992.0);

        /// <summary>Uniform integer in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive) =>
            minInclusive + (int)(NextU64() % (ulong)(maxExclusive - minInclusive));

        public bool Chance(double p) => NextDouble() < p;

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                T t = list[i];
                list[i] = list[j];
                list[j] = t;
            }
        }

        /// <summary>Picks an item with probability proportional to its weight. Returns default for an empty list.</summary>
        public T WeightedPick<T>(IList<T> items, Func<T, double> weight)
        {
            if (items.Count == 0) return default;
            double total = 0;
            foreach (var it in items) total += Math.Max(0, weight(it));
            if (total <= 0) return items[Range(0, items.Count)];
            double roll = NextDouble() * total;
            foreach (var it in items)
            {
                roll -= Math.Max(0, weight(it));
                if (roll < 0) return it;
            }
            return items[items.Count - 1];
        }
    }
}
