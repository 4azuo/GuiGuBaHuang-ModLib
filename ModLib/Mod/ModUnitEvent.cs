using ModLib.Attributes;
using ModLib.Helper;
using System;

namespace ModLib.Mod
{
    /// <summary>
    /// The units kept in step with the configs (2.4.6): the bottleneck luck of the phase (WUnitHelper.SyncBottleneck) of
    /// every unit after a save loads (the level-up exp of the configs may have changed since: a mod's rate), and of the
    /// player every month (exp set by other code, a lowered max).
    /// </summary>
    [Cache("$UNITS$", OrderIndex = 97, CacheType = CacheAttribute.CType.Local, WorkOn = CacheAttribute.WType.Local)]
    public class ModUnitEvent : ModEvent
    {
        public override void OnLoadGameAfter()
        {
            base.OnLoadGameAfter();
            var n = SyncBottlenecks();
            if (n > 0) DebugHelper.WriteLine($"Units: the bottleneck luck of {n} unit(s) put in step with their exp");
        }

        public override void OnMonthly()
        {
            base.OnMonthly();
            try { g.world?.playerUnit?.SyncBottleneck(); }
            catch (Exception ex) { DebugHelper.WriteLine($"Units: the bottleneck of the player: {ex.Message}"); }
        }

        /// <summary>The bottleneck luck of every living unit put in step with its exp; the count changed.</summary>
        public static int SyncBottlenecks()
        {
            var n = 0;
            var units = g.world?.unit?.GetUnits();
            if (units == null) return 0;
            foreach (var u in units.ToArray())
            {
                try { if (u.SyncBottleneck()) n++; }
                catch (Exception ex) { DebugHelper.WriteLine($"Units: the bottleneck of a unit: {ex.Message}"); }
            }
            return n;
        }
    }
}
