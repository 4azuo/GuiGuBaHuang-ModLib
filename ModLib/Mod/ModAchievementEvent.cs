using ModLib.Attributes;
using ModLib.Helper;
using ModLib.Object;
using System.Collections.Generic;

namespace ModLib.Mod
{
    /// <summary>
    /// The achievements of every game (2.4.0, AchievementHelper): global cache of ModLib (not a save), the achieved ones and
    /// the ones the player turned off for the next new game; the conditions checked every month in a game.
    /// </summary>
    [Cache("$ACHIEVEMENTS$", OrderIndex = 95, CacheType = CacheAttribute.CType.Global, WorkOn = CacheAttribute.WType.All)]
    public class ModAchievementEvent : ModEvent
    {
        public static ModAchievementEvent Instance { get; set; }

        /// <summary>Achieved, by id.</summary>
        public Dictionary<string, AchievementRecord> Records { get; set; } = new Dictionary<string, AchievementRecord>();
        /// <summary>Turned off on the new save screen: given to the next new game, then cleared.</summary>
        public HashSet<string> PendingOff { get; set; } = new HashSet<string>();

        public override void OnLoadGame()
        {
            base.OnLoadGame();
            ModAchievementSaveEvent.Instance?.Start();
            AchievementHelper.CheckAll();
        }

        public override void OnMonthly()
        {
            base.OnMonthly();
            AchievementHelper.CheckAll();
        }
    }

    /// <summary>The achievements of a save (2.4.0): the ones turned off for this save (all on by default).</summary>
    [Cache("$ACHIEVEMENTS_SAVE$", OrderIndex = 96, CacheType = CacheAttribute.CType.Local, WorkOn = CacheAttribute.WType.Local)]
    public class ModAchievementSaveEvent : ModEvent
    {
        public static ModAchievementSaveEvent Instance { get; set; }

        /// <summary>Turned off for this save.</summary>
        public HashSet<string> Off { get; set; } = new HashSet<string>();
        /// <summary>The choice of the new save screen was taken (once per save).</summary>
        public bool Started { get; set; }

        /// <summary>A save seen the first time: the choice of the new save screen (ModAchievementEvent.PendingOff).</summary>
        public void Start()
        {
            if (Started) return;
            Started = true;
            var g0 = ModAchievementEvent.Instance;
            if (g0 == null) return;
            Off = new HashSet<string>(g0.PendingOff);
            g0.PendingOff.Clear();
            CacheHelper.SaveGlobalCache(g0);
        }
    }
}
