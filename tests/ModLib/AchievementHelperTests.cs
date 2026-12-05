using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using ModLib.Object;
using System.Linq;

namespace UnitTests.ModLib
{
    /// <summary>
    /// AchievementHelper (2.4.0), the parts without a game: the registry of the mods' achievements (register, replace, the
    /// mod id and group set, ordered by group then level, removed by mod), the level kept in 1..6, the default text of what
    /// an achievement gives. Achieving them, the save's choice and the windows: the autotests TG-112 / TT-10 of Taoist.
    /// </summary>
    [TestClass]
    public class AchievementHelperTests
    {
        private const string MOD = "unittest.ach";

        [TestCleanup]
        public void Clean() => AchievementHelper.Unregister(MOD);

        [TestMethod, Description("Register: the mod id and the group set when missing; the same id again replaces it; Get by id; Unregister removes the mod's ones only")]
        public void Registry()
        {
            AchievementHelper.Register(MOD, new AchievementDef { Id = "u.a", Name = "A", Level = 3 }, new AchievementDef { Id = "u.b", Name = "B", Level = 1, Group = "Other" });
            var a = AchievementHelper.Get("u.a");
            Check.True(a != null && a.ModId == MOD && a.Group == MOD, "mod id and group set", a?.Group);
            Check.Eq("Other", AchievementHelper.Get("u.b").Group, "a group given is kept");
            AchievementHelper.Register(MOD, new AchievementDef { Id = "u.a", Name = "A2", Level = 5 });
            Check.Eq("A2", AchievementHelper.Get("u.a").Name, "the same id replaced");
            Check.Eq(2, AchievementHelper.All().Count(x => x.ModId == MOD), "no duplicate");
            AchievementHelper.Register(MOD, (AchievementDef)null, new AchievementDef { Name = "no id" });
            Check.Eq(2, AchievementHelper.All().Count(x => x.ModId == MOD), "null / no id ignored");
            AchievementHelper.Unregister(MOD);
            Check.True(AchievementHelper.Get("u.a") == null && AchievementHelper.Get("u.b") == null, "removed", null);
        }

        [TestMethod, Description("All: the game's group first, then by group, level and id")]
        public void Order()
        {
            AchievementHelper.Register(MOD,
                new AchievementDef { Id = "u.z", Level = 6, Group = "B" }, new AchievementDef { Id = "u.y", Level = 2, Group = "B" },
                new AchievementDef { Id = "u.x", Level = 4, Group = AchievementHelper.GAME }, new AchievementDef { Id = "u.w", Level = 1, Group = "A" });
            var ids = AchievementHelper.All().Where(x => x.ModId == MOD).Select(x => x.Id).ToArray();
            CollectionAssert.AreEqual(new[] { "u.x", "u.w", "u.y", "u.z" }, ids, string.Join(",", ids));
        }

        [TestMethod, Description("SafeLevel within 1..6; DescribeOf: Describe when given (an error: the stats), else the stats \"name +value\"")]
        public void Level_And_Describe()
        {
            Check.Eq(1, new AchievementDef { Level = -3 }.SafeLevel, "below 1");
            Check.Eq(6, new AchievementDef { Level = 9 }.SafeLevel, "above 6");
            var d = new AchievementDef { Id = "u.d" };
            d.Stats["Evade"] = 1.5;
            d.Stats["Hp"] = -2;
            Check.Eq("Evade +1.5, Hp -2", AchievementHelper.DescribeOf(d), "stats");
            d.Describe = () => "custom";
            Check.Eq("custom", AchievementHelper.DescribeOf(d), "Describe");
            Check.Eq(string.Empty, AchievementHelper.DescribeOf(null), "null");
        }
    }
}
