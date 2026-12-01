using ModLib.Mod;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using ModLib.Helper;

namespace ModLib.Object
{
    /// <summary>
    /// Snapshot of world data used by monthly events (units with a valid area, buildings, towns, schools).
    /// </summary>
    public class ParameterStore
    {
        [JsonIgnore]
        public WorldUnitBase[] WUnits { get; private set; }
        [JsonIgnore]
        public MapBuildBase[] Buildings { get; private set; }
        [JsonIgnore]
        public MapBuildTown[] Towns { get; private set; }
        [JsonIgnore]
        public MapBuildSchool[] Schools { get; private set; }

        /// <summary>
        /// Use the factory methods.
        /// </summary>
        private ParameterStore() { }

        // ------------------------------------------------------------------ lookups of the month (made once, on first use)

        private Dictionary<string, MapBuildTown> townsById;
        private Dictionary<int, MapBuildTown[]> townsByArea;
        private readonly Dictionary<IntPtr, MapBuildTown> townAtGrid = new Dictionary<IntPtr, MapBuildTown>();
        private IntPtr worldPtr;

        /// <summary>The town of the snapshot with this build id (null when none): a dictionary instead of a scan of Towns.</summary>
        public MapBuildTown Town(string buildId)
        {
            if (string.IsNullOrEmpty(buildId) || Towns == null)
                return null;
            if (townsById == null)
            {
                var d = new Dictionary<string, MapBuildTown>();
                foreach (var t in Towns)
                {
                    var id = t?.buildData?.id;
                    if (id != null && !d.ContainsKey(id)) d[id] = t;
                }
                townsById = d;
            }
            return townsById.TryGetValue(buildId, out var rs) ? rs : null;
        }

        /// <summary>The towns of the snapshot in an area (empty when none), in the order of Towns.</summary>
        public MapBuildTown[] TownsInArea(int areaId)
        {
            if (Towns == null)
                return new MapBuildTown[0];
            if (townsByArea == null)
                townsByArea = Towns.Where(x => x?.gridData != null).GroupBy(x => x.gridData.areaBaseID).ToDictionary(x => x.Key, x => x.ToArray());
            return townsByArea.TryGetValue(areaId, out var rs) ? rs : new MapBuildTown[0];
        }

        /// <summary>
        /// The town on the grid where the unit stands (null when none), as wunit.GetMapBuild&lt;MapBuildTown&gt;() but the
        /// town of a grid looked up once a month: the grid is read from the unit every time (a unit that moved is on
        /// another grid), the buildings of the map do not move within a month.
        /// </summary>
        public MapBuildTown TownAt(WorldUnitBase wunit)
        {
            var grid = wunit?.data?.unitData?.pointGridData;
            // another world (a save loaded since the snapshot): its grids are not the ones of the cache
            if (grid == null || g.world == null || g.world.Pointer != worldPtr)
                return g.world.build.GetBuild<MapBuildTown>(wunit.GetUnitPos());
            var key = grid.Pointer;
            if (townAtGrid.TryGetValue(key, out var rs))
                return rs;
            rs = g.world.build.GetBuild<MapBuildTown>(wunit.GetUnitPos());
            townAtGrid[key] = rs;
            return rs;
        }

        /// <summary>
        /// Builds the snapshot from the current world.
        /// </summary>
        public static ParameterStore CreateModMasterParameterStore()
        {
            return new ParameterStore
            {
                worldPtr = g.world.Pointer,
                WUnits = g.world.unit.GetUnits().ToArray().Where(x =>
                {
                    try
                    {
                        return x.GetUnitPosAreaId() > 0;
                    }
                    catch
                    {
                        return false;
                    }
                }).ToArray(),
                Buildings = g.world.build.GetBuilds().ToArray(),
                Towns = g.world.build.GetBuilds<MapBuildTown>().ToArray(),
                Schools = g.world.build.GetBuilds<MapBuildSchool>().ToArray()
            };
        }

        /// <summary>
        /// Builds a subset for a ModChild; missing arguments fall back to the ModMaster snapshot.
        /// </summary>
        public static ParameterStore CreateModChildParameterStore(WorldUnitBase[] wunits = null, MapBuildBase[] buildings = null, MapBuildTown[] towns = null, MapBuildSchool[] schools = null)
        {
            return new ParameterStore
            {
                WUnits = wunits ?? ModMaster.ModObj.ParameterStore.WUnits,
                Buildings = buildings ?? ModMaster.ModObj.ParameterStore.Buildings,
                Towns = towns ?? ModMaster.ModObj.ParameterStore.Towns,
                Schools = schools ?? ModMaster.ModObj.ParameterStore.Schools
            };
        }
    }
}
