using ModLib.Mod;
using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ModLib.Helper
{
    /// <summary>
    /// Achievements shared by the mods (2.4.0): every mod declares its own (ModChild.DeclareAchievements, or Register),
    /// ModLib keeps the achieved ones for every game (ModAchievementEvent, global cache) and the ones turned off in a save
    /// (ModAchievementSaveEvent); the conditions are checked every month in a game. The achievements of the game itself
    /// are read too (GameAchievements: its config table and what the game marks achieved). What an achievement gives is up
    /// to the mod that declared it: Active(modId) lists the achieved ones turned on in this save.
    /// </summary>
    public static class AchievementHelper
    {
        public const string GAME = "game";
        public const int MAX_LEVEL = 6;

        private static readonly Dictionary<string, AchievementDef> _defs = new Dictionary<string, AchievementDef>();
        private static bool _declared;

        /// <summary>Registers achievements (a mod's own; one already there with the same id is replaced).</summary>
        public static void Register(string modId, IEnumerable<AchievementDef> defs)
        {
            if (defs == null) return;
            lock (_defs)
                foreach (var d in defs.Where(x => x != null && !string.IsNullOrEmpty(x.Id)))
                {
                    if (string.IsNullOrEmpty(d.ModId)) d.ModId = modId;
                    if (string.IsNullOrEmpty(d.Group)) d.Group = d.ModId;
                    _defs[d.Id] = d;
                }
        }

        public static void Register(string modId, params AchievementDef[] defs) => Register(modId, (IEnumerable<AchievementDef>)defs);

        /// <summary>Removes the achievements of a mod (tests, a mod that declares again).</summary>
        public static void Unregister(string modId)
        {
            lock (_defs)
                foreach (var k in _defs.Where(x => x.Value.ModId == modId).Select(x => x.Key).ToList()) _defs.Remove(k);
        }

        /// <summary>The mods asked again for their achievements at the next read (a mod whose list depends on the game's
        /// data, read too early on the title screen).</summary>
        public static void Redeclare() => _declared = false;

        /// <summary>The ModChild of every mod asked once for its achievements.</summary>
        private static void Declare()
        {
            if (_declared) return;
            _declared = true;
            try { DeclareAll(); }
            catch (Exception) { /* no mod loaded (unit tests): only the registered ones */ }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void DeclareAll()
        {
            foreach (var child in EventHelper.GetModChilds())
            {
                try { Register(child.ModId, child.DeclareAchievements()); }
                catch (Exception ex) { DebugHelper.WriteLine($"AchievementHelper: {child.ModId}: {ex.Message}"); }
            }
        }

        /// <summary>Every achievement declared (the mods' own, and the game's ones a mod registered), by group then level.</summary>
        public static List<AchievementDef> All()
        {
            Declare();
            lock (_defs) return _defs.Values.OrderBy(x => x.Group == GAME ? 0 : 1).ThenBy(x => x.Group).ThenBy(x => x.SafeLevel).ThenBy(x => x.Id).ToList();
        }

        public static AchievementDef Get(string id)
        {
            Declare();
            lock (_defs) return id != null && _defs.TryGetValue(id, out var d) ? d : null;
        }

        private static Dictionary<string, AchievementRecord> Records => ModAchievementEvent.Instance?.Records ?? new Dictionary<string, AchievementRecord>();

        public static bool IsUnlocked(string id) => id != null && Records.ContainsKey(id);

        public static AchievementRecord RecordOf(string id) => id != null && Records.TryGetValue(id, out var r) ? r : null;

        /// <summary>Marks an achievement achieved for every game (kept in the global cache at once). True when new.</summary>
        public static bool Unlock(string id)
        {
            var ev = ModAchievementEvent.Instance;
            if (ev == null || string.IsNullOrEmpty(id) || ev.Records.ContainsKey(id)) return false;
            var r = new AchievementRecord { Id = id, At = DateTime.Now };
            try
            {
                if (GameHelper.IsInGame())
                {
                    r.Player = g.world?.playerUnit?.GetName();
                    r.Year = GameHelper.GetGameYear();
                    r.Month = GameHelper.GetGameMonth();
                }
            }
            catch { /* out of a game: no date */ }
            ev.Records[id] = r;
            CacheHelper.SaveGlobalCache(ev);
            var d = Get(id);
            DebugHelper.WriteLine($"AchievementHelper: achieved {id} ({d?.ModId})");
            try { OnUnlocked?.Invoke(d ?? new AchievementDef { Id = id }); }
            catch (Exception ex) { DebugHelper.WriteLine($"AchievementHelper.OnUnlocked: {ex.Message}"); }
            return true;
        }

        /// <summary>Called when an achievement is achieved (a mod shows a message, writes a log).</summary>
        public static event Action<AchievementDef> OnUnlocked;

        /// <summary>Forgets an achievement (tests).</summary>
        public static void Lock(string id)
        {
            var ev = ModAchievementEvent.Instance;
            if (ev == null || id == null || !ev.Records.Remove(id)) return;
            CacheHelper.SaveGlobalCache(ev);
        }

        /// <summary>The conditions of the achievements not achieved yet, checked now (in a game). Returns the new ones.</summary>
        public static List<AchievementDef> CheckAll()
        {
            var rs = new List<AchievementDef>();
            if (!GameHelper.IsInGame()) return rs;
            foreach (var d in All().Where(x => x.IsMet != null && !IsUnlocked(x.Id)))
            {
                bool met;
                try { met = d.IsMet(); }
                catch (Exception ex) { DebugHelper.WriteLine($"AchievementHelper: condition of {d.Id}: {ex.Message}"); continue; }
                if (met && Unlock(d.Id)) rs.Add(d);
            }
            return rs;
        }

        // ------------------------------------------------------------------ a save

        /// <summary>Turned off in this save (or, out of a game, for the next new game).</summary>
        public static bool IsOff(string id)
        {
            if (id == null) return false;
            if (GameHelper.IsInGame() && ModAchievementSaveEvent.Instance != null) return ModAchievementSaveEvent.Instance.Off.Contains(id);
            return ModAchievementEvent.Instance?.PendingOff.Contains(id) ?? false;
        }

        /// <summary>Turns an achievement on / off (in a game: this save; out of one: the next new game).</summary>
        public static void SetOff(string id, bool off)
        {
            if (id == null) return;
            if (GameHelper.IsInGame() && ModAchievementSaveEvent.Instance != null)
            {
                if (off) ModAchievementSaveEvent.Instance.Off.Add(id); else ModAchievementSaveEvent.Instance.Off.Remove(id);
                return;
            }
            var ev = ModAchievementEvent.Instance;
            if (ev == null) return;
            if (off) ev.PendingOff.Add(id); else ev.PendingOff.Remove(id);
            CacheHelper.SaveGlobalCache(ev);
        }

        /// <summary>The achieved ones turned on (of a mod, or every mod): what applies in this save.</summary>
        public static List<AchievementDef> Active(string modId = null) =>
            All().Where(x => (modId == null || x.ModId == modId) && IsUnlocked(x.Id) && !IsOff(x.Id)).ToList();

        /// <summary>The sum of a stat over the active achievements (of a mod).</summary>
        public static double StatTotal(string stat, string modId = null) =>
            Active(modId).Sum(x => x.Stats != null && x.Stats.TryGetValue(stat, out var v) ? v : 0);

        /// <summary>The text of what an achievement gives: its Describe, else its stats.</summary>
        public static string DescribeOf(AchievementDef d)
        {
            if (d == null) return string.Empty;
            try { if (d.Describe != null) return d.Describe() ?? string.Empty; }
            catch (Exception ex) { DebugHelper.WriteLine($"AchievementHelper: describe {d.Id}: {ex.Message}"); }
            return d.Stats == null ? string.Empty : string.Join(", ", d.Stats.Select(x => $"{x.Key} {(x.Value >= 0 ? "+" : string.Empty)}{x.Value:0.##}"));
        }

        /// <summary>A text of the def: a localText key's text, else the text itself.</summary>
        public static string Text(string keyOrText)
        {
            if (string.IsNullOrEmpty(keyOrText)) return string.Empty;
            var t = GameTool.LS(keyOrText);
            return string.IsNullOrEmpty(t) ? keyOrText : t;
        }

        // ------------------------------------------------------------------ the game's own achievements

        /// <summary>An achievement of the game: its id, name and condition (texts of the current language), achieved.</summary>
        public class GameAchievement
        {
            public int Id;
            public string Name;
            public string Condition;
            public bool Achieved;
            /// <summary>1-6: the game's "Difficulty" of the row (1 when it has none).</summary>
            public int Level = 1;
            /// <summary>Every field of its config row (text form).</summary>
            public Dictionary<string, string> Fields = new Dictionary<string, string>();
        }

        private const BindingFlags ALL = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        /// <summary>
        /// The achievements of the game: the rows of its config (g.conf.achievement), their name / condition (the text
        /// fields of the row) and whether the game marks them achieved (its object with IsAchieved(int)). Read by
        /// reflection (the members differ between versions of the game); empty when not found.
        /// </summary>
        public static List<GameAchievement> GameAchievements()
        {
            var rs = new List<GameAchievement>();
            try
            {
                var conf = g.conf?.GetType().GetProperty("achievement", ALL)?.GetValue(g.conf);
                var list = conf?.GetType().GetProperty("_allConfList", ALL)?.GetValue(conf);
                if (list == null) return rs;
                var count = (int)list.GetType().GetProperty("Count").GetValue(list);
                var getItem = list.GetType().GetMethod("get_Item");
                var mgr = FindGameManager();
                var isAchieved = mgr?.GetType().GetMethod("IsAchieved", new[] { typeof(int) });
                var achievedIds = isAchieved == null ? FindAchievedIds() : null;
                for (var i = 0; i < count; i++)
                {
                    var it = getItem.Invoke(list, new object[] { i });
                    if (it == null) continue;
                    var a = new GameAchievement();
                    foreach (var p in it.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (p.GetIndexParameters().Length > 0 || p.Name == "Pointer" || p.Name == "ObjectClass" || p.Name == "WasCollected") continue;
                        object v;
                        try { v = p.GetValue(it); } catch { continue; }
                        if (v == null || !(v is string || v.GetType().IsPrimitive)) continue;
                        a.Fields[p.Name] = v.ToString();
                    }
                    a.Id = a.Fields.TryGetValue("id", out var sid) ? sid.Parse<int>() : 0;
                    a.Name = TextOfField(a.Fields, "name", "title");
                    a.Condition = TextOfField(a.Fields, "desc", "des", "info", "condition", "tips");
                    a.Level = a.Fields.TryGetValue("Difficulty", out var dif) ? Math.Max(1, Math.Min(MAX_LEVEL, dif.Parse<int>())) : 1;
                    if (isAchieved != null)
                        try { a.Achieved = (bool)isAchieved.Invoke(mgr, new object[] { a.Id }); } catch { /* not readable */ }
                    else if (achievedIds != null)
                        a.Achieved = achievedIds.Contains(a.Id);
                    rs.Add(a);
                }
            }
            catch (Exception ex) { DebugHelper.WriteLine($"AchievementHelper.GameAchievements: {ex.Message}"); }
            return rs;
        }

        private static string TextOfField(Dictionary<string, string> f, params string[] names)
        {
            foreach (var n in names)
                if (f.TryGetValue(n, out var key) && !string.IsNullOrEmpty(key))
                {
                    var t = GameTool.LS(key);
                    return string.IsNullOrEmpty(t) ? key : t;
                }
            return string.Empty;
        }

        /// <summary>Where the achieved state was found (tests, the investigation of a game update).</summary>
        public static string AchievedSource { get; private set; }

        /// <summary>
        /// The ids the game marks achieved, from its data when no IsAchieved method is found: a list under g.data (or a
        /// member of it, two levels down) named *chiev* whose items have an id (achievementId / id) and a bool achieved;
        /// a list of ints named *achieved*. Null when nothing like it is found.
        /// </summary>
        public static HashSet<int> FindAchievedIds()
        {
            // the game keeps them for every save in g.data.globle.achievement.allAchievement (id -> AchievementData), found by TI-13 of Taoist
            try
            {
                var all = g.data?.globle?.achievement?.allAchievement;
                if (all != null)
                {
                    var rs = new HashSet<int>();
                    foreach (var kv in all)
                        if (kv.Value != null && kv.Value.achieved) rs.Add(kv.Key);
                    AchievedSource = "g.data.globle.achievement.allAchievement";
                    return rs;
                }
            }
            catch (Exception ex) { DebugHelper.WriteLine($"AchievementHelper: allAchievement: {ex.Message}"); }
            try
            {
                var data = typeof(g).GetProperty("data", ALL)?.GetValue(null) ?? typeof(g).GetField("data", ALL)?.GetValue(null);
                return data == null ? null : Search(data, "g.data", 0);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"AchievementHelper.FindAchievedIds: {ex.Message}");
                return null;
            }
        }

        private static HashSet<int> Search(object o, string path, int depth)
        {
            if (o == null || depth > 3) return null;
            foreach (var p in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0 || p.Name.StartsWith("Native") || p.PropertyType.IsPrimitive || p.PropertyType == typeof(string)) continue;
                var name = p.Name.ToLowerInvariant();
                var relevant = name.Contains("chiev") || name.Contains("glob");
                if (!relevant) continue;
                object v;
                try { v = p.GetValue(o); } catch { continue; }
                if (v == null) continue;
                var ids = FromList(v);
                if (ids != null)
                {
                    AchievedSource = $"{path}.{p.Name}";
                    return ids;
                }
                var deeper = Search(v, $"{path}.{p.Name}", depth + 1);
                if (deeper != null) return deeper;
            }
            return null;
        }

        /// <summary>The achieved ids of a list (Il2Cpp List / array: Count + get_Item): items with an id and achieved, or ints.</summary>
        private static HashSet<int> FromList(object v)
        {
            var count = v.GetType().GetProperty("Count")?.GetValue(v) ?? v.GetType().GetProperty("Length")?.GetValue(v);
            var getItem = v.GetType().GetMethod("get_Item", new[] { typeof(int) });
            if (!(count is int n) || getItem == null) return null;
            var rs = new HashSet<int>();
            for (var i = 0; i < n; i++)
            {
                var it = getItem.Invoke(v, new object[] { i });
                if (it is int id) { rs.Add(id); continue; }
                if (it == null) continue;
                var t = it.GetType();
                var idP = t.GetProperty("achievementId") ?? t.GetProperty("achievementID") ?? t.GetProperty("id");
                var doneP = t.GetProperty("achieved") ?? t.GetProperty("isAchieved");
                if (idP == null || doneP == null) return null;
                if ((doneP.GetValue(it) as bool?) == true) rs.Add(Convert.ToInt32(idP.GetValue(it)));
            }
            return rs;
        }

        /// <summary>The object of the game that knows what is achieved (a member of g / g.data with IsAchieved(int), or
        /// the static instance of AchievementMgr); null when not found.</summary>
        public static object FindGameManager()
        {
            try
            {
                var data = typeof(g).GetProperty("data", ALL)?.GetValue(null) ?? typeof(g).GetField("data", ALL)?.GetValue(null);
                foreach (var (o, t) in new[] { ((object)null, typeof(g)), (data, data?.GetType()) })
                {
                    if (t == null) continue;
                    foreach (var m in t.GetProperties(ALL).Cast<MemberInfo>().Concat(t.GetFields(ALL)))
                    {
                        if (m.Name.StartsWith("Native")) continue;
                        object v;
                        try { v = m is PropertyInfo p ? (p.GetIndexParameters().Length == 0 ? p.GetValue(o) : null) : ((FieldInfo)m).GetValue(o); }
                        catch { continue; }
                        if (v != null && v.GetType().GetMethod("IsAchieved", new[] { typeof(int) }) != null) return v;
                    }
                }
                // by its name (GetTypes() of the game's assembly throws ReflectionTypeLoadException and loads every type)
                var mgrType = typeof(g).Assembly.GetType("AchievementMgr", false);
                var inst = mgrType?.GetProperties(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(p => p.PropertyType == mgrType);
                return inst?.GetValue(null);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"AchievementHelper.FindGameManager: {ex.Message}");
                return null;
            }
        }
    }
}
