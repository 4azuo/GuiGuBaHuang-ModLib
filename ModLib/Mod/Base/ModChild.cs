using ModLib.Object;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Linq;

namespace ModLib.Mod
{
    /// <summary>
    /// Entry class of a mod using ModLib (exactly one per mod, CacheId = mod id).
    /// Loaded first (order -1, Global, WorkOn All) and owns an optional ParameterStore shared by its events.
    /// </summary>
    public abstract class ModChild : ModEvent
    {
        [JsonIgnore]
        public ParameterStore ParameterStore { get; private set; }

        /// <summary>
        /// Overrides the data set (units, buildings) used by this mod's events this month.
        /// </summary>
        public void SetParameterStore(ParameterStore parameterStore)
        {
            ParameterStore = parameterStore;
        }

        /// <summary>
        /// The achievements of this mod (2.4.0, AchievementHelper): override to declare them with their condition
        /// (IsMet), level and what they give; ModLib keeps the achieved ones for every game. None by default.
        /// </summary>
        public virtual IEnumerable<AchievementDef> DeclareAchievements() => Enumerable.Empty<AchievementDef>();
    }
}
