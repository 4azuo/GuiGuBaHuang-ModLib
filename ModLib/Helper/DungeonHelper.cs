using ModLib.Attributes;

namespace ModLib.Helper
{
    /// <summary>
    /// Helper for identifying dungeon and battle types.
    /// Provides utilities to check specific dungeon scenarios (sparring, arena, trials, etc.).
    /// </summary>
    [ActionCat("Dungeon")]
    public static class DungeonHelper
    {
        /// <summary>The typeDesc of the spar rows of DungeonBase (LocalText "Spar" / 切磋).</summary>
        public const string SPAR_TYPE_DESC = "dungeon_typeDesc2";

        /// <summary>
        /// Checks if current battle is a sparring match: a DungeonBase row of the spar type (ids 12, 19, 113-119, 139...;
        /// there is no row 2, the old check that never matched kept for safety).
        /// </summary>
        /// <returns>True if sparring</returns>
        public static bool IsSpar()
        {
            var item = g.world?.battle?.data?.dungeonBaseItem;
            return item != null && (item.id == 2 || item.typeDesc == SPAR_TYPE_DESC);
        }

        /// <summary>
        /// The death of a unit in this battle is a real kill: not in a spar, the arena or the Trail of Lightning, and a
        /// cultivator (world unit) only dies in a real battle (a story spar of NPCs kills nobody); a monster always counts.
        /// </summary>
        /// <param name="dead">The unit that died</param>
        /// <returns>True if it counts as a kill</returns>
        public static bool KillCounts(UnitCtrlBase dead)
        {
            if (dead == null || g.world?.battle?.data == null) return false;
            if (IsSpar() || IsArena() || IsTrailOfLightning()) return false;
            return !dead.IsWorldUnit() || g.world.battle.data.isRealBattle;
        }

        /// <summary>
        /// Checks if current battle is the Trail of Lightning dungeon.
        /// </summary>
        /// <returns>True if Trail of Lightning</returns>
        public static bool IsTrailOfLightning()
        {
            return g.world.battle.data.dungeonBaseItem.id == 110081;
        }

        /// <summary>
        /// Checks if current battle is an arena fight.
        /// </summary>
        /// <returns>True if arena</returns>
        public static bool IsArena()
        {
            return g.world.battle.data.dungeonBaseItem.id == 24;
        }

        /// <summary>
        /// Checks if current battle is a challenge dungeon.
        /// </summary>
        /// <returns>True if challenge</returns>
        public static bool IsChallenge()
        {
            return g.world.battle.data.dungeonBaseItem.id == 100411;
        }

        /// <summary>
        /// Checks if current battle is the Reborn Bamboo Challenge.
        /// </summary>
        /// <returns>True if Reborn Bamboo Challenge</returns>
        public static bool IsRebornBambooChallenge()
        {
            return g.world.battle.data.dungeonBaseItem.id == 2303;
        }

        /// <summary>
        /// Checks if current battle is a skill preview test.
        /// </summary>
        /// <returns>True if skill preview</returns>
        public static bool IsSkillPreview()
        {
            return g.world.battle.data.dungeonBaseItem.id == 10;
        }

        /// <summary>
        /// Checks if current battle is a real battle (not sparring or preview).
        /// </summary>
        /// <returns>True if real battle</returns>
        public static bool IsRealBattle()
        {
            return g.world.battle.data.isRealBattle;
        }

        /// <summary>
        /// Determines whether the current battle is a self battle.
        /// </summary>
        /// <returns><see langword="true"/> if the current battle involves the player themselves; otherwise, <see
        /// langword="false"/>.</returns>
        public static bool IsSelfBattle()
        {
            return g.world.battle.data.isSelfBattle;
        }

        /// <summary>
        /// Determines whether the current battle is a "Three Legs Crow" battle.
        /// </summary>
        /// <returns><see langword="true"/> if the current battle is identified as a "Three Legs Crow" battle; otherwise, <see
        /// langword="false"/>.</returns>
        public static bool IsThreeLegsCrowBattle()
        {
            return g.world.battle.data.dungeonBaseItem.id == 2039; //have to die
        }

        /// <summary>
        /// DungeonBase rows of the fights for a place in a sect: the position dungeon (4601), the duels for Elder (100404)
        /// and Grand Elder (100405), the trials of the Sect Tradition for Sect Leader (100411-100416, 100421-100426) and
        /// the one of the hidden sect (100501).
        /// </summary>
        public static bool IsSectPromotionDungeon(int dungeonId) =>
            dungeonId == 4601 || dungeonId == 100404 || dungeonId == 100405 || dungeonId == 100501
            || (dungeonId >= 100411 && dungeonId <= 100416) || (dungeonId >= 100421 && dungeonId <= 100426);

        /// <summary>
        /// Checks if the current battle is a duel to join a sect or to rise in it: a round of the Sect Tryouts or of a
        /// Promotion Duel (the matches of the game, not those of a town), or one of <see cref="IsSectPromotionDungeon"/>.
        /// The game flags them as real battles.
        /// </summary>
        /// <returns>True if a sect tryout or promotion duel</returns>
        public static bool IsSectPromotion()
        {
            var data = g.world?.battle?.data;
            if (data == null) return false;
            if (data.dungeonBaseItem != null && IsSectPromotionDungeon(data.dungeonBaseItem.id)) return true;
            return data.matchFight != null && string.IsNullOrEmpty(data.matchFight.townId);
        }
    }
}