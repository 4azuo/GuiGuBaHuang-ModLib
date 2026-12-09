using System;
using System.Collections.Generic;

namespace ModLib.Object
{
    /// <summary>
    /// An achievement of a mod (2.4.0, AchievementHelper): gathered over every game (not one save) and carried to the next
    /// new games. A mod declares its own in its ModChild (DeclareAchievements) or registers them (AchievementHelper.Register).
    /// ModLib keeps which are achieved (global cache) and which the player turned off for a save; what an achievement gives
    /// (stats...) is up to the mod that applies it (Stats + Describe).
    /// </summary>
    public class AchievementDef
    {
        /// <summary>Unique id (a prefix of the mod is advised: "MOD_nE7UL2.realm5").</summary>
        public string Id { get; set; }
        /// <summary>The mod that declared it (set by ModLib from the ModChild; "game" for the achievements of the game).</summary>
        public string ModId { get; set; }
        /// <summary>A group shown in the window ("game", a mod name...); default: the mod id.</summary>
        public string Group { get; set; }
        /// <summary>Name: a localText key (or a plain text).</summary>
        public string Name { get; set; }
        /// <summary>How to get it: a localText key (or a plain text).</summary>
        public string Condition { get; set; }
        /// <summary>Level 1 (white) .. 6 (red), like the items.</summary>
        public int Level { get; set; } = 1;
        /// <summary>Checked in a game (every month and when the window opens): true = achieved now (kept for every game).
        /// Null: achieved only by AchievementHelper.Unlock.</summary>
        public Func<bool> IsMet { get; set; }
        /// <summary>Its condition reads data of every game, not of a save (the game's own achievements, kept by the game
        /// for all its saves): checked out of a game too (the title screen, the window opened there).</summary>
        public bool OutOfGame { get; set; }
        /// <summary>What it gives, by stat name (meaning given by the mod that applies them).</summary>
        public Dictionary<string, double> Stats { get; set; } = new Dictionary<string, double>();
        /// <summary>The text of what it gives (the window); default: the Stats as "name +value".</summary>
        public Func<string> Describe { get; set; }
        /// <summary>A text icon of the game (zm_*, the names of TextIconHelper), optional.</summary>
        public string Icon { get; set; }

        public int SafeLevel => Math.Max(1, Math.Min(6, Level));
    }

    /// <summary>When and how an achievement was achieved (the global cache of ModLib).</summary>
    public class AchievementRecord
    {
        public string Id { get; set; }
        /// <summary>Real date (local time).</summary>
        public DateTime At { get; set; }
        /// <summary>The character and the game date of that moment.</summary>
        public string Player { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
    }
}
