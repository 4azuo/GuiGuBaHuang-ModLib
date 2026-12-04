using ModLib.Enum;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ModLib.Helper
{
    /// <summary>
    /// A rough battle power of a unit, shared by the mods (2.4.0, from Taoist's UnitPowerCalHelper): to compare units or
    /// teams without a battle (hunters, successions, duels decided by power). The base part reads the game's stats (the
    /// DynInt values: every mod's bonuses to them are in) and the equipped artifacts; each mod adds what the game does not
    /// see (refines, special stats, forged arts) with a contributor (RegisterContributor). The weights are Taoist's, as its
    /// features are tuned on them.
    /// </summary>
    public static class BattlePowerHelper
    {
        private static readonly Dictionary<string, Func<WorldUnitBase, double>> _contributors = new Dictionary<string, Func<WorldUnitBase, double>>();

        /// <summary>A contributor of a mod (registering again replaces it; null removes it). Exceptions count 0.</summary>
        public static void RegisterContributor(string source, Func<WorldUnitBase, double> extra)
        {
            if (string.IsNullOrEmpty(source)) return;
            lock (_contributors)
            {
                if (extra == null) _contributors.Remove(source);
                else _contributors[source] = extra;
            }
        }

        /// <summary>The game part: ATK x 3 + DEF x 10 + max HP + max MP x 3 + max SP x 5 + each equipped artifact
        /// 2^grade x 10000 + 2^level x 2000.</summary>
        public static double BaseOf(WorldUnitBase w)
        {
            if (w == null) return 0;
            return Stats(w.GetDynProperty(UnitDynPropertyEnum.Attack).value, w.GetDynProperty(UnitDynPropertyEnum.Defense).value,
                    w.GetDynProperty(UnitDynPropertyEnum.HpMax).value, w.GetDynProperty(UnitDynPropertyEnum.MpMax).value,
                    w.GetDynProperty(UnitDynPropertyEnum.SpMax).value)
                + w.GetEquippedArtifacts().Sum(a => Artifact(a.propsInfoBase.grade, a.propsInfoBase.level));
        }

        /// <summary>Weights of the stats (no game object: unit tests).</summary>
        public static double Stats(double atk, double def, double hpMax, double mpMax, double spMax) => atk * 3 + def * 10 + hpMax + mpMax * 3 + spMax * 5;

        /// <summary>An equipped artifact: 2^grade x 10000 + 2^level x 2000.</summary>
        public static double Artifact(int grade, int level) => Math.Pow(2, grade) * 10000 + Math.Pow(2, level) * 2000;

        /// <summary>The power of a unit: the game part and every contributor.</summary>
        public static double Of(WorldUnitBase w)
        {
            if (w == null) return 0;
            var rs = BaseOf(w);
            KeyValuePair<string, Func<WorldUnitBase, double>>[] all;
            lock (_contributors) all = _contributors.ToArray();
            foreach (var c in all)
            {
                try
                {
                    var v = c.Value(w);
                    if (!double.IsNaN(v) && !double.IsInfinity(v)) rs += v;
                }
                catch (Exception ex) { DebugHelper.WriteLine($"BattlePowerHelper: contributor {c.Key}: {ex.Message}"); }
            }
            return rs;
        }

        /// <summary>The power of a team: the average of its units (0 for none).</summary>
        public static double Of(IEnumerable<WorldUnitBase> units)
        {
            var list = units?.Where(x => x != null).ToList();
            return list == null || list.Count == 0 ? 0 : list.Average(Of);
        }

        /// <summary>A monster of an area at the difficulty: 3^area x 10000 + 3^gameLvl x 3000.</summary>
        public static double OfMonster(int gameLvl, int areaId) => Math.Pow(3, areaId) * 10000 + Math.Pow(3, gameLvl) * 3000;

        /// <summary>Chance (0..1) that a power a wins over b: a^k / (a^k + b^k) (0.5 when both are 0).</summary>
        public static double WinChance(double a, double b, double k = 2)
        {
            a = Math.Max(0, a);
            b = Math.Max(0, b);
            if (a <= 0 && b <= 0) return 0.5;
            var pa = Math.Pow(a, k);
            var pb = Math.Pow(b, k);
            return pa / (pa + pb);
        }
    }
}
