using ModLib.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ModLib.Helper
{
    /// <summary>
    /// Equipment slots naming an item that is no longer in the bag (an item without config, a mod removed, is left alone: the
    /// game builds it without an error, TB-26 of Taoist). The game
    /// builds the equipment of the player again on every return to the map (MapWorldMgr.Init -> WorldUnitBase.CreateEquip):
    /// such a slot throws a NullReferenceException there, the callback of the scene stops and the loading screen stays
    /// forever (a report: after a battle). The slots of the player are checked right before MapWorldMgr.Init.
    /// </summary>
    [ActionCat("EquipRepair")]
    public static class EquipRepairHelper
    {
        private static bool _patched;

        /// <summary>The check is done before each load of the map.</summary>
        public static bool IsPatched { get; private set; }

        /// <summary>Slots emptied this session.</summary>
        public static int RepairedCount { get; private set; }

        /// <summary>The slot (soleID of its item) names an item that is not in the bag.</summary>
        public static bool IsBroken(string soleId, ICollection<string> bag) => !string.IsNullOrEmpty(soleId) && !bag.Contains(soleId);

        /// <summary>
        /// Empties the equipment slots of a unit whose item is gone.
        /// Returns what was emptied ("slot 2: item x"). Never throws.
        /// </summary>
        public static List<string> RepairEquips(this WorldUnitBase wunit)
        {
            var rs = new List<string>();
            try
            {
                var data = wunit?.data?.unitData;
                var equips = data?.equips;
                var bag = data?.propData?.allProps;
                if (equips == null || bag == null) return rs;
                HashSet<string> items = null;
                for (var i = 0; i < equips.Length; i++)
                {
                    var soleId = equips[i];
                    if (string.IsNullOrEmpty(soleId)) continue;
                    if (items == null)
                        items = new HashSet<string>(bag.ToArray().Where(p => p != null && !string.IsNullOrEmpty(p.soleID)).Select(p => p.soleID));
                    if (!IsBroken(soleId, items)) continue;
                    Il2CppWriteHelper.SetItem(equips, i, string.Empty);
                    RepairedCount++;
                    rs.Add($"slot {i}: item {soleId}");
                }
                if (rs.Count > 0)
                    DebugHelper.WriteLine($"EquipRepair: unit {wunit.GetUnitId()}: {string.Join("; ", rs)}: not in the bag, slot emptied");
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"EquipRepair: {ex.Message}");
            }
            return rs;
        }

        /// <summary>MapWorldMgr.Init patched once (every load of the map: a save, the end of a battle).</summary>
        public static void Patch()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                var m = HarmonyLib.AccessTools.Method(typeof(MapWorldMgr), nameof(MapWorldMgr.Init), new[] { typeof(int), typeof(int) });
                if (m == null) { DebugHelper.WriteLine("EquipRepair: MapWorldMgr.Init not found"); return; }
                new HarmonyLib.Harmony("ModLib.EquipRepair").Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(EquipRepairHelper), nameof(MapInitPrefix)));
                IsPatched = true;
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"EquipRepair: patch of MapWorldMgr.Init: {ex.Message}");
            }
        }

        private static void MapInitPrefix()
        {
            try { g.world?.playerUnit?.RepairEquips(); }
            catch (Exception ex) { DebugHelper.WriteLine($"EquipRepair: {ex.Message}"); }
        }
    }
}
