using System;
using System.Collections.Generic;
using System.Linq;

namespace ModLib.Helper
{
    /// <summary>
    /// The special NPCs of the game (2.4.7): the characters of a story of the game or of a DLC (NpcSpecial.json), whom the
    /// random events of the mods (a storyline, a marriage, a rivalry...) should leave alone, their story still to come.
    /// - The heroines of Five Blooms (NpcSpecial 1010-1014: Shuang Ling, Lan You, Ao Yao, Yin'er, Tianxiang): a hidden
    ///   destiny each (8012521-8012525, the immortal life of the DLC) and the name of the DLC ("name_aoYao"...).
    /// - The named characters of NpcSpecial (1005 the Ugly Sage, 1006 Zhuge Chen).
    /// The heroes of the game (<see cref="WUnitHelper.IsHero"/>) are not counted here: a mod decides about them.
    /// </summary>
    public static class SpecialNpcHelper
    {
        /// <summary>The hidden destinies of the Five Blooms heroines (one each).</summary>
        public static readonly int[] FIVE_BLOOMS_LUCKS = { 8012521, 8012522, 8012523, 8012524, 8012525 };
        /// <summary>The names (LocalText keys of the game) of the Five Blooms heroines.</summary>
        public static readonly string[] FIVE_BLOOMS_NAME_KEYS = { "xueNv", "shuXian", "aoYao", "muOu", "zhiZhuNv" };
        /// <summary>The names (LocalText keys) of the other named special NPCs of the game.</summary>
        public static readonly string[] NAMED_NAME_KEYS = { "uglyMan", "zhugeChen" };

        /// <summary>One of the Five Blooms heroines: her hidden destiny, else her name.</summary>
        public static bool IsFiveBlooms(this WorldUnitBase wunit)
        {
            if (wunit?.data?.unitData == null) return false;
            try
            {
                if (FIVE_BLOOMS_LUCKS.Any(id => wunit.GetLuck(id) != null)) return true;
            }
            catch (Exception ex) { DebugHelper.WriteLine($"SpecialNpcHelper.IsFiveBlooms: {ex.Message}"); }
            return HasNameOf(wunit, FIVE_BLOOMS_NAME_KEYS);
        }

        /// <summary>A special NPC of the game: a Five Blooms heroine or a named character of NpcSpecial (not the player).</summary>
        public static bool IsSpecialNpc(this WorldUnitBase wunit)
        {
            if (wunit?.data?.unitData == null || wunit.IsPlayer()) return false;
            return wunit.IsFiveBlooms() || HasNameOf(wunit, NAMED_NAME_KEYS);
        }

        /// <summary>
        /// The unit has one of these names: its name given by the game as the key (the special NPCs) or as the text of
        /// the key in the language of the game.
        /// </summary>
        public static bool HasNameOf(WorldUnitBase wunit, IEnumerable<string> keys)
        {
            try
            {
                var parts = wunit?.data?.unitData?.propertyData?.name;
                var raw = parts == null ? new string[0] : parts.ToArray();
                var shown = wunit.GetName();
                return NameMatches(raw, shown, keys, GameTool.LS);
            }
            catch (Exception ex) { DebugHelper.WriteLine($"SpecialNpcHelper.HasNameOf: {ex.Message}"); return false; }
        }

        /// <summary>
        /// A name matches a key: a part of the raw name is the key, or the name shown is the text of the key (pure, unit
        /// tests: <paramref name="localize"/> gives the text of a key).
        /// </summary>
        public static bool NameMatches(IEnumerable<string> rawParts, string shown, IEnumerable<string> keys, Func<string, string> localize)
        {
            var raw = new HashSet<string>((rawParts ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrEmpty(x)));
            foreach (var key in keys ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrEmpty(key)) continue;
                if (raw.Contains(key)) return true;
                var text = localize?.Invoke(key);
                if (!string.IsNullOrEmpty(text) && text != key && (text == shown || raw.Contains(text))) return true;
            }
            return false;
        }
    }
}
