using EGameTypeData;
using ModLib.Helper;
using ModLib.Mod;
using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ModLib.AutoTest
{
    /// <summary>
    /// Shortcuts for the scenario files of every mod (2.4.2; imported with "using static ModLib.AutoTest.AutoTestHelper"),
    /// over the helpers of ModLib (UIClickHelper, DramaHelper, EventHelper, AssemblyHelper). Taken from the AutoTest
    /// folder of Taoist, the most complete one; a mod keeps only its own shortcuts in its own class (another name).
    /// </summary>
    public static class AutoTestHelper
    {
        /// <summary>Popups seen on the title screen before the scenarios (closed by the runner: AutoTestRunner.TitlePopups).</summary>
        public static List<string> TitlePopups => AutoTestRunner.TitlePopups;

        /// <summary>Clicks the first button with one of the labels, outside the title / map screens (UIClickHelper.ClickButton).</summary>
        public static string ClickButton(params string[] labels) => UIClickHelper.ClickButton(labels);

        /// <summary>Active texts of every open UI (UIClickHelper.ScreenTexts).</summary>
        public static List<string> ScreenTexts() => UIClickHelper.ScreenTexts();

        /// <summary>Clicks the first button one of whose texts is the label (UIClickHelper.ClickOption).</summary>
        public static string ClickOption(string label) => UIClickHelper.ClickOption(label);

        // A drama asked for right after another one waits in the queue of DramaHelper (the quiet period): the readers below
        // open it at once when no drama is open, so a step reads the drama it just asked for (DramaHelper.OpenQueuedNow).
        // A scenario that tests the queue itself reads DramaHelper.GetOpenDrama first.
        private static void OpenQueued() => DramaHelper.OpenQueuedNow();

        /// <summary>The open drama UI, null when none (DramaHelper.GetOpenDrama; a queued drama opened first).</summary>
        public static UIDramaBase DramaUI() { OpenQueued(); return DramaHelper.GetOpenDrama(); }

        /// <summary>Text of the open drama (DramaHelper.GetDramaText; a queued drama opened first).</summary>
        public static string DramaText() { OpenQueued(); return DramaHelper.GetDramaText(); }

        /// <summary>Options shown by the open drama: (option, label) (DramaHelper.GetDramaOptions; a queued drama opened first).</summary>
        public static List<Tuple<ConfDramaOptionsItem, string>> DramaOptions() { OpenQueued(); return DramaHelper.GetDramaOptions(); }

        /// <summary>Chooses the drama option with this label (DramaHelper.ChooseDramaOption; a queued drama opened first).</summary>
        public static bool ChooseOption(string label) { OpenQueued(); return DramaHelper.ChooseDramaOption(label); }

        /// <summary>Goes to the next line of the open drama (DramaHelper.NextDramaLine; a queued drama opened first).</summary>
        public static bool DramaNext() { OpenQueued(); return DramaHelper.NextDramaLine(); }

        /// <summary>Labels of the buttons that confirm a dialog or leave a result screen (UIClickHelper.CONFIRM_LABELS).</summary>
        public static readonly string[] CONFIRM = UIClickHelper.CONFIRM_LABELS;

        /// <summary>Result of the last watched battle (set by the runner: AutoTestRunner.LastBattleWin).</summary>
        public static bool LastBattleWin { get => AutoTestRunner.LastBattleWin; set => AutoTestRunner.LastBattleWin = value; }

        /// <summary>The ParameterStore of the mod under test (its ModChild's, else the shared one of ModLib).</summary>
        public static ParameterStore Store => AutoTestRunner.Instance?.Parent?.ParameterStore ?? ModMaster.ModObj?.ParameterStore;

        /// <summary>The player world unit.</summary>
        public static WorldUnitBase Player => g.world.playerUnit;

        /// <summary>Living NPCs of the current ParameterStore.</summary>
        public static IEnumerable<WorldUnitBase> Npcs =>
            (Store?.WUnits ?? new WorldUnitBase[0]).Where(x => x != null && !x.isDie && !x.IsPlayer());

        /// <summary>Town at the player position, or the first town of the world.</summary>
        public static MapBuildTown AnyTown =>
            Player.GetMapBuild<MapBuildTown>() ?? Store?.Towns?.FirstOrDefault();

        /// <summary>True when the event with this CacheId is loaded (EventHelper.IsLoaded; not "Instance == null", BUG-16).</summary>
        public static bool IsLoaded(string cacheId) => EventHelper.IsLoaded(cacheId);

        /// <summary>
        /// The loaded event with this CacheId, or a temporary instance (child of the ModChild of the mod under test) when the feature is switched off
        /// in the S&amp;M configs, so its code can still be tested. Use RaiseOpenUIEnd for its UI hooks.
        /// </summary>
        public static T FeatureEvent<T>(string cacheId) where T : ModEvent, new()
        {
            return IsLoaded(cacheId) ? EventHelper.GetEvent<T>(cacheId) : new T { Parent = AutoTestRunner.Instance?.Parent };
        }

        /// <summary>
        /// Runs OnOpenUIEnd of a temporary feature event for an opened UI (a loaded event already received it from ModLib).
        /// </summary>
        public static void RaiseOpenUIEnd(ModEvent ev, string cacheId, UIBase ui, UIType.UITypeBase t)
        {
            if (ev != null && ui != null && !IsLoaded(cacheId))
                ev.OnOpenUIEnd(new OpenUIEnd(ui, t));
        }

        /// <summary>Custom UIs (UICover/UICustom) currently registered for a game UI type.</summary>
        public static int CoverCount(UIType.UITypeBase t) => UIHelper.GetUICustomBase(t).Count;

        /// <summary>Custom buttons of a game UI whose text contains the given text.</summary>
        public static List<UIItemButton> FindButtons(UIType.UITypeBase t, string text) =>
            UIHelper.GetUICustomBase(t).SelectMany(x => x.Items).OfType<UIItemButton>()
                .Where(x => (x.GetFormat() ?? string.Empty).Contains(text)).ToList();

        /// <summary>The texts of the custom items of a game UI (texts as shown, button labels, composite prefixes).</summary>
        public static List<string> WindowTexts(UIType.UITypeBase t)
        {
            var rs = new List<string>();
            foreach (var it in UIHelper.GetUICustomBase(t).SelectMany(x => x.Items))
            {
                try
                {
                    if (it is UIItemButton b) rs.Add(b.Get()?.ToString() ?? b.GetFormat() ?? string.Empty);
                    else if (it is UIItemText tx) rs.Add(tx.Get()?.ToString() ?? tx.GetFormat() ?? string.Empty);
                    else if (it is UIItemComposite cp) rs.Add(cp.Prefix?.Get()?.ToString() ?? string.Empty);
                }
                catch { }
            }
            return rs;
        }

        /// <summary>True when the numeric parts of cur are >= req (AssemblyHelper.VersionGreaterOrEqual).</summary>
        public static bool VersionGreaterOrEqual(string cur, string req) => AssemblyHelper.VersionGreaterOrEqual(cur, req);
    }
}
