// Plain C#, no UnityEngine. The same seed gives the same numbers on every platform.
namespace PCG.Core
{
    /// <summary>Deterministic random number generator based on SplitMix64.</summary>
    public sealed class Rng
    {
        private readonly ulong _seed;
        private ulong _state;

        public ulong Seed { get { return _seed; } }

        public Rng(ulong seed)
        {
            _seed = seed;
            _state = seed;
        }

        /// <summary>Turns a text seed such as "ankara" into a number (FNV-1a).</summary>
        public static ulong HashString(string s)
        {
            ulong h = 14695981039346656037UL;
            if (s == null) return h;
            foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
            return h;
        }

        public ulong NextULong()
        {
            ulong z = (_state += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>Integer in [min, max).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextULong() % (ulong)(maxExclusive - minInclusive));
        }

        /// <summary>Float in [0, 1).</summary>
        public float Value() { return (float)((NextULong() >> 40) / (double)(1UL << 24)); }

        public bool Chance(float p) { return Value() < p; }

        /// <summary>
        /// Independent stream, for example Fork("layout") or Fork("population").
        /// Derived from the main seed and unaffected by how many numbers other streams use.
        /// So changing the loot code does not change the map layout.
        /// </summary>
        public Rng Fork(string stream)
        {
            ulong mixed = _seed ^ HashString(stream);
            return new Rng(new Rng(mixed).NextULong());
        }
    }
}
