using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using System.Collections.Generic;
using System.Linq;

namespace UnitTests.ModLib
{
    /// <summary>The helpers gathered from the mods in 2.4.0 (pure parts: no game object).</summary>
    [TestClass]
    public class SharedHelpersTests
    {
        [TestMethod, Description("TextWrapHelper.WrapChars: lines of at most max characters cut between words, a longer word whole, a rich text tag never cut nor counted, a text without spaces cut between characters")]
        public void WrapChars()
        {
            var lines = TextWrapHelper.WrapChars("aaa bbb ccc ddd", 7);
            Check.Eq(2, lines.Count, "two lines");
            Check.Eq("aaa bbb", lines[0], "first line");
            Check.Eq("ccc ddd", lines[1], "second line");
            Check.Eq("abcdefghijk", TextWrapHelper.WrapChars("abcdefghijk xy", 5)[0], "a word longer than a line stays whole");
            var tagged = TextWrapHelper.WrapChars("<sprite name=zm_lingshi> 12 stones here", 12);
            Check.True(tagged[0].StartsWith("<sprite name=zm_lingshi>"), "the tag kept whole", tagged[0]);
            Check.Eq(" 12 stones".Trim(), TextWrapHelper.Untagged(tagged[0]).Trim(), "the tag does not count: 12 characters of text on the line");
            var cjk = TextWrapHelper.WrapChars("一二三四五六七八", 3);
            Check.Eq(3, cjk.Count, "Chinese cut between characters");
            Check.Eq("一二三", cjk[0], "three characters a line");
            Check.Eq(1, TextWrapHelper.WrapChars(string.Empty, 10).Count, "an empty text: one empty line");
        }

        [TestMethod, Description("TextWrapHelper.WrapWidth: about max Latin characters, a CJK character counts 2; nothing for an empty text")]
        public void WrapWidth()
        {
            var lines = TextWrapHelper.WrapWidth("one two three four", 9);
            Check.True(lines.All(x => x.Length <= 9), "each line at most 9", string.Join("|", lines));
            Check.Eq("one two three four", string.Join(" ", lines), "nothing lost");
            Check.Eq(2, TextWrapHelper.WrapWidth("一二三四五六", 6).Count, "6 CJK characters = width 12: two lines of 6");
            Check.Eq(0, TextWrapHelper.WrapWidth("", 6).Count, "empty");
        }

        [TestMethod, Description("TextWrapHelper.WrapPixels: lines of at most width units at a font size (a Latin letter 0.55 x the size); a tagged text whole")]
        public void WrapPixels()
        {
            var lines = TextWrapHelper.WrapPixels("aaaa bbbb cccc", 10 * 0.55f * 10, 10);
            Check.True(lines.Count >= 2, "cut", string.Join("|", lines));
            Check.Eq("aaaa bbbb cccc", string.Join(" ", lines), "nothing lost");
            Check.Eq(1, TextWrapHelper.WrapPixels("[icon:x] a long line of text that would be cut", 20, 10).Count, "a text with icons stays whole");
        }

        // the hashes the mods used before (Taoist: the seeds of the estate maps, the spots of the artisans, the born constitutions)
        private static int OldFnv(string s) { unchecked { var h = (int)2166136261; foreach (var ch in s ?? string.Empty) h = (h ^ ch) * 16777619; return h & 0x7fffffff; } }
        private static int OldPoly23(string s) { unchecked { var h = 23; foreach (var ch in s ?? "") h = h * 31 + ch; return h & 0x7fffffff; } }
        private static float OldRoll(string s) { unchecked { var h = 17; foreach (var ch in s) h = h * 31 + ch; return (System.Math.Abs(h) % 10000) / 100f; } }

        [TestMethod, Description("StableHashHelper: the same values as the hashes the mods used before (the saves keep their maps, spots and born constitutions)")]
        public void StableHash_SameAsBefore()
        {
            foreach (var s in new[] { "", "a", "TownXinDa|0_kxtyVB", "spot:12:34", "uE6QEP:3", "长安" })
            {
                Check.Eq(OldFnv(s), StableHashHelper.Fnv1a(s), $"Fnv1a '{s}'");
                Check.Eq(OldPoly23(s), StableHashHelper.Poly(s, 23) & 0x7fffffff, $"Poly 23 '{s}'");
                Check.Eq(OldRoll(s), StableHashHelper.Roll(s, 17), 0.0001, $"Roll '{s}'");
            }
            Check.Eq(StableHashHelper.Fnv1a(null), StableHashHelper.Fnv1a(string.Empty), "null as empty");
            Check.True(StableHashHelper.Roll("x") >= 0 && StableHashHelper.Roll("x") < 100, "a roll in 0..100", null);
        }

        [TestMethod, Description("MemberIndex: the key of the list holding a unit, as a scan; a unit moved or removed never gives a wrong answer; built once a month")]
        public void MemberIndex_AsScan()
        {
            var lists = new Dictionary<string, List<string>> { ["t1"] = new List<string> { "a", "b" }, ["t2"] = new List<string> { "c" } };
            var idx = new MemberIndex();
            Check.Eq("t1", idx.KeyOf(lists, "b", 1), "b in t1");
            Check.Eq("t2", idx.KeyOf(lists, "c", 1), "c in t2");
            Check.Eq(null, idx.KeyOf(lists, "z", 1), "z nowhere");
            Check.Eq(1, idx.Builds, "built once in the month");
            lists["t1"].Remove("b");
            lists["t2"].Add("b");
            Check.Eq("t2", idx.KeyOf(lists, "b", 1), "b moved: found where it is");
            idx.KeyOf(lists, "a", 2);
            Check.Eq(2, idx.Builds, "built again the next month");
        }

        [TestMethod, Description("GrowTurnHelper (in ModLib since 2.4.0): Period 1 without the mod's PeriodOf, the mod's value when set; groups in range")]
        public void GrowTurn_Period()
        {
            var prev = GrowTurnHelper.PeriodOf;
            try
            {
                GrowTurnHelper.PeriodOf = null;
                Check.Eq(1, GrowTurnHelper.Period, "no PeriodOf: 1");
                GrowTurnHelper.PeriodOf = () => 4;
                Check.Eq(4, GrowTurnHelper.Period, "the mod's period");
                GrowTurnHelper.PeriodOf = () => 0;
                Check.Eq(1, GrowTurnHelper.Period, "at least 1");
                Check.Eq((int)(StableHashHelper.Fnv1aU("npcX") % 5u), GrowTurnHelper.Group("npcX", 5), "group by FNV-1a");
            }
            finally { GrowTurnHelper.PeriodOf = prev; }
        }

        [TestMethod, Description("TitleScreenKit.CompareVersion: current >= required by numeric parts")]
        public void CompareVersion()
        {
            Check.True(TitleScreenKit.CompareVersion("2.4.0", "2.4.0"), "equal", null);
            Check.True(TitleScreenKit.CompareVersion("2.3.9", "2.4.0"), "17 > 9 (numbers, not text)", null);
            Check.True(!TitleScreenKit.CompareVersion("2.4.0", "2.3.16"), "older", null);
            Check.True(TitleScreenKit.CompareVersion("2.3", "2.4.0"), "a newer minor", null);
            Check.True(!TitleScreenKit.CompareVersion("3.0.0", "2.9.9"), "an older major", null);
        }

        [TestMethod, Description("BattlePowerHelper: Taoist's weights (stats, artifacts, monsters), WinChance a^k / (a^k + b^k)")]
        public void BattlePower()
        {
            Check.Eq(10d * 3 + 5 * 10 + 100 + 20 * 3 + 4 * 5, BattlePowerHelper.Stats(10, 5, 100, 20, 4), 0.0001, "ATK x3 + DEF x10 + HP + MP x3 + SP x5");
            Check.Eq(BattlePowerHelper.Stats(1000, 5, 100, 20, 4) + 1000 * 3 * 200 / 1000d, BattlePowerHelper.Stats(1000, 5, 100, 20, 4, 200), 0.0001, "the strongest basis: + ATK x3 x basis / 1000");
            Check.Eq(BattlePowerHelper.Stats(1000, 5, 100, 20, 4), BattlePowerHelper.Stats(1000, 5, 100, 20, 4, -5), 0.0001, "no basis below 0");
            Check.Eq(System.Math.Pow(2, 3) * 10000 + System.Math.Pow(2, 2) * 2000, BattlePowerHelper.Artifact(3, 2), 0.0001, "artifact grade 3 level 2");
            Check.Eq(System.Math.Pow(3, 2) * 10000 + System.Math.Pow(3, 1) * 3000, BattlePowerHelper.OfMonster(1, 2), 0.0001, "monster of area 2, game level 1");
            Check.Eq(0.5, BattlePowerHelper.WinChance(100, 100), 0.0001, "equal: 50 %");
            Check.Eq(0.8, BattlePowerHelper.WinChance(200, 100), 0.0001, "twice the power: 4 / 5");
            Check.Eq(0.5, BattlePowerHelper.WinChance(0, 0), 0.0001, "both 0: 50 %");
            Check.Eq(1d, BattlePowerHelper.WinChance(10, 0), 0.0001, "against nothing");
        }

        [TestMethod, Description("BalanceStatsClient keys: Realm r<grade> (at least r0), Percent (0 for a whole not positive)")]
        public void BalanceStatsKeys()
        {
            Check.Eq("r4", BalanceStatsClient.Realm(4), "realm 4");
            Check.Eq("r0", BalanceStatsClient.Realm(-2), "not below 0");
            Check.Eq(25d, BalanceStatsClient.Percent(1, 4), 0.0001, "1 of 4");
            Check.Eq(0d, BalanceStatsClient.Percent(5, 0), 0.0001, "no whole");
        }

        [TestMethod, Description("SpecialNpcHelper.NameMatches (2.4.7): a special NPC by its name: the key of the game as a part of the raw name, or the text of the key as the name shown; a plain name or a key without text never")]
        public void SpecialNpc_NameMatches()
        {
            System.Func<string, string> ls = k => k == "aoYao" ? "Ao Yao" : k == "shuXian" ? "Lan You" : k;
            Check.Eq(true, SpecialNpcHelper.NameMatches(new[] { "aoYao" }, "Ao Yao", SpecialNpcHelper.FIVE_BLOOMS_NAME_KEYS, ls), "the raw name is the key");
            Check.Eq(true, SpecialNpcHelper.NameMatches(new[] { "Lan", "You" }, "Lan You", SpecialNpcHelper.FIVE_BLOOMS_NAME_KEYS, ls), "the name shown is the text of the key");
            Check.Eq(false, SpecialNpcHelper.NameMatches(new[] { "Li", "Mu" }, "Li Mu", SpecialNpcHelper.FIVE_BLOOMS_NAME_KEYS, ls), "a plain cultivator");
            Check.Eq(false, SpecialNpcHelper.NameMatches(new[] { "Wang" }, "muOu", SpecialNpcHelper.FIVE_BLOOMS_NAME_KEYS, ls), "a key without a text is not compared with the name shown");
            Check.Eq(false, SpecialNpcHelper.NameMatches(null, null, null, null), "nothing");
        }
    }
}
