using System;

namespace ModLib.Helper
{
    /// <summary>
    /// The balance numbers of one mod (2.3.17, the part Taoist's TaoistStats and Dao of Creation's DocStats each wrote):
    /// BalanceStatsHelper (balance-stats.json in the global cache folder of the mod, only on the player's computer, never
    /// sent) behind calls that never throw (an error is logged once, with the mod's name). An instance a mod; its domain
    /// records (hits, potions...) stay in the mod.
    /// </summary>
    public class BalanceStatsClient
    {
        private readonly Func<string> _modId;
        private readonly string _name;

        /// <param name="modId">The mod id (read when used: it is known after the mod loads).</param>
        /// <param name="name">The name in the logs.</param>
        public BalanceStatsClient(Func<string> modId, string name)
        {
            _modId = modId;
            _name = name ?? "Stats";
        }

        public string ModId => _modId?.Invoke();

        /// <summary>At the load of the mod and when its option changes: the version written with the numbers, on or off.</summary>
        public void Init(string version, bool enabled) => Safe(() =>
        {
            BalanceStatsHelper.SetModVersion(ModId, version);
            BalanceStatsHelper.SetEnabled(ModId, enabled);
        });

        /// <summary>A value of a series (group/key: n, sum, min, max, mean, p50, p90).</summary>
        public void Add(string group, string key, double value) => Safe(() => BalanceStatsHelper.Add(ModId, group, key, value));

        /// <summary>A count (a value of 1).</summary>
        public void Count(string group, string key) => Add(group, key, 1d);

        private void Safe(Action a)
        {
            try { a(); }
            catch (Exception ex) { DebugHelper.WriteLine($"{_name}-Stats: {ex.Message}"); }
        }

        // ------------------------------------------------------------------ keys (pure: unit tests)

        /// <summary>Key of a realm: "r" + the realm.</summary>
        public static string Realm(int grade) => "r" + Math.Max(0, grade);

        /// <summary>Share (%) of a part in a whole, 0 when the whole is not positive.</summary>
        public static double Percent(double part, double whole) => whole <= 0 ? 0d : part * 100d / whole;
    }
}
