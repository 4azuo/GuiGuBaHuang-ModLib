using System;
using System.Linq;

namespace ModLib.Helper
{
    /// <summary>
    /// The luck the game's rewards read, capped (2.4.16). Every random reward of the game (the drops of a battle, chests,
    /// encounters...; GetReward(unit, rewardID) passes the unit's luck to it) goes through <c>RewardTool.GetReward(int luck,
    /// List&lt;ConfGameItemRewardItem&gt;, ...)</c>. Its weights go wrong at a high luck: measured (Taoist TG-131, 4 rewards x
    /// 300 rolls) the "nothing" entries fade up to a luck of 320, from about 350 it gives nothing at all; luck has no upper
    /// limit in the game (destinies, pills, mods). The luck it is given is cut to <see cref="Cap"/>: past it more luck
    /// changes nothing, but the rewards keep dropping. Patched once, for every mod (GameHelper's tick); the luck of the
    /// units is unchanged.
    /// </summary>
    public static class RewardLuckHelper
    {
        /// <summary>The default cap: a safe luck, well below the break (about 350 measured; 200 seen by players).</summary>
        public const int DEFAULT_CAP = 200;

        /// <summary>The highest luck a reward reads (default 200). A mod may change it; 0 or less: no cap.</summary>
        public static int Cap = DEFAULT_CAP;

        /// <summary>The patch is in place.</summary>
        public static bool IsPatched { get; private set; }

        /// <summary>Rewards whose luck was cut since the game started (tests, logs).</summary>
        public static int CutCount { get; private set; }

        private static bool _patched;

        /// <summary>The luck a reward reads (pure: unit tests): cut to the cap when it has one.</summary>
        public static int Clamp(int luck, int cap) => cap > 0 && luck > cap ? cap : luck;

        /// <summary>RewardTool.GetReward(int luck, items, ...) patched once.</summary>
        public static void Patch()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                var m = typeof(RewardTool).GetMethods()
                    .FirstOrDefault(x => x.Name == nameof(RewardTool.GetReward) && x.GetParameters().Length > 1
                        && x.GetParameters()[0].ParameterType == typeof(int)
                        && x.GetParameters()[1].ParameterType == typeof(Il2CppSystem.Collections.Generic.List<ConfGameItemRewardItem>));
                if (m == null) { DebugHelper.WriteLine("RewardLuck: RewardTool.GetReward(int luck, items) not found"); return; }
                new HarmonyLib.Harmony("ModLib.RewardLuck").Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(RewardLuckHelper), nameof(GetRewardPrefix)));
                IsPatched = true;
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"RewardLuck: patch of RewardTool.GetReward: {ex.Message}");
            }
        }

        private static void GetRewardPrefix(ref int __0)
        {
            var luck = Clamp(__0, Cap);
            if (luck == __0) return;
            __0 = luck;
            CutCount++;
        }
    }
}
