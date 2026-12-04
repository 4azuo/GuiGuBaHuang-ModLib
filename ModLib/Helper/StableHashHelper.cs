namespace ModLib.Helper
{
    /// <summary>
    /// Hashes of a string that never change between runs or machines (string.GetHashCode may): seeds of generated maps,
    /// groups of units, rolls kept with no saved data (2.3.17, gathered from Taoist). A caller keeps the hash it used
    /// before: a different one would move what the saves already have (map seeds, spots).
    /// </summary>
    public static class StableHashHelper
    {
        /// <summary>FNV-1a, 32 bits, as a positive int.</summary>
        public static int Fnv1a(string s)
        {
            unchecked
            {
                var h = (int)2166136261;
                foreach (var ch in s ?? string.Empty)
                    h = (h ^ ch) * 16777619;
                return h & 0x7fffffff;
            }
        }

        /// <summary>FNV-1a, 32 bits, unsigned (groups: h % n).</summary>
        public static uint Fnv1aU(string s)
        {
            unchecked
            {
                var h = 2166136261u;
                foreach (var c in s ?? string.Empty) { h ^= c; h *= 16777619u; }
                return h;
            }
        }

        /// <summary>The polynomial hash h = h * 31 + c from a seed (17, 23...), as is (may be negative).</summary>
        public static int Poly(string s, int seed = 17)
        {
            unchecked
            {
                var h = seed;
                foreach (var ch in s ?? string.Empty) h = h * 31 + ch;
                return h;
            }
        }

        /// <summary>A stable roll 0..100 (two decimals) of a string: Poly, its absolute value modulo 10000 / 100.</summary>
        public static float Roll(string s, int seed = 17) => (System.Math.Abs(Poly(s, seed)) % 10000) / 100f;
    }
}
