// Saf C# — UnityEngine'e bağımlı değil. Aynı seed => her platformda aynı sayı dizisi.
namespace PCG.Core
{
    /// <summary>SplitMix64 tabanlı deterministik rastgele sayı üreteci.</summary>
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

        /// <summary>"ankara" gibi metin seed'leri sayıya çevirir (FNV-1a).</summary>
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

        /// <summary>[min, max) aralığında tam sayı.</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextULong() % (ulong)(maxExclusive - minInclusive));
        }

        /// <summary>[0, 1) aralığında float.</summary>
        public float Value() { return (float)((NextULong() >> 40) / (double)(1UL << 24)); }

        public bool Chance(float p) { return Value() < p; }

        /// <summary>
        /// Bağımsız alt akış. Örn. Fork("layout"), Fork("population").
        /// Ana seed'den türetilir; diğer akışların ne kadar sayı tükettiğinden etkilenmez.
        /// Böylece loot kodunu değiştirmek harita düzenini bozmaz.
        /// </summary>
        public Rng Fork(string stream)
        {
            ulong mixed = _seed ^ HashString(stream);
            return new Rng(new Rng(mixed).NextULong());
        }
    }
}
