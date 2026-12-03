using TMPro;
using ModLib.Attributes;
using ModLib.Const;
using ModLib.Mod;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ModLib.Helper
{
    /// <summary>
    /// Helper for creating and managing dialog drama events.
    /// Provides utilities for opening dialogs with text and clickable options.
    /// </summary>
    [ActionCat("Drama")]
    public static class DramaHelper
    {
        private const int DEFAULT_OPT_ID = 999790000;
        /// <summary>
        /// Dialogue with exactly n options (999890011-19 type 1, 999890021-29 type 2) for 1 to 9 options: the default
        /// dialogues list 10 options that the game does not hide reliably (with options hidden it showed none at all,
        /// 2026-11-20), and with one option left the game shows no button: a click closes the drama without calling
        /// onOptionsClickCall. 0 option and 10: the default dialogue.
        /// </summary>
        private static bool IsExact(int n) => n >= 1 && n <= 9;

        private static int DialogueId(int defaultId, int n)
        {
            if (!IsExact(n))
                return defaultId;
            return (defaultId == ModLibConst.DEFAULT_TYPE1_DRAMA_ID ? 999890010 : 999890020) + n;
        }

        /// <summary>
        /// Speaker of the shared dialogue (its config value is read when the drama opens): 0 none, 1 left unit lit,
        /// 2 right unit lit (the other one is dimmed).
        /// </summary>
        private static void SetSpeaker(int dramaId, int speaker)
        {
            var item = g.conf.dramaDialogue.GetItem(dramaId);
            if (item != null && item.speaker != speaker)
                item.speaker = speaker;
        }

        private static int[] DEFAULT_OPTS = new int[] { 999790000, 999790001, 999790002, 999790003, 999790004, 999790005, 999790006, 999790007, 999790008, 999790009 };

        /// <summary>
        /// Opens a type-1 drama dialog with text and clickable options.
        /// </summary>
        /// <param name="text">The dialog text to display</param>
        /// <param name="optMsgs">List of option texts</param>
        /// <param name="optClickCall">Callback when an option is clicked</param>
        public static void OpenDrama1(string text, List<string> optMsgs, Action<ConfDramaOptionsItem> optClickCall)
        {
            Enqueue(() => Open1(text, optMsgs, optClickCall));
        }

        private static void Open1(string text, List<string> optMsgs, Action<ConfDramaOptionsItem> optClickCall)
        {
            var opts = optMsgs.Select((x, i) => new { Index = i, Value = x }).ToArray();
            var dramaId = DialogueId(ModLibConst.DEFAULT_TYPE1_DRAMA_ID, opts.Length);
            SetSpeaker(dramaId, 0);
            DramaTool.OpenDrama(dramaId, new DramaData
            {
                dialogueText = { [dramaId] = text },
                // exact dialogue: its own options, texts replaced (dialogueOptions would add them a second time)
                dialogueOptions = (IsExact(opts.Length) ? opts.Take(0) : opts).ToIl2CppDictionary(x => DEFAULT_OPT_ID + x.Index, x => x.Value),
                dialogueOptionsText = (IsExact(opts.Length) ? opts : opts.Take(0)).ToIl2CppDictionary(x => DEFAULT_OPT_ID + x.Index, x => x.Value),
                hideDialogueOptions = (IsExact(opts.Length) ? new int[0] : DEFAULT_OPTS.Except(opts.Select((x, i) => DEFAULT_OPT_ID + i))).ToIl2CppList(),
                onOptionsClickCall = Continued(optClickCall),
            });
        }

        /// <summary>
        /// Opens a type-1 drama dialog with text, options, and character portraits.
        /// </summary>
        /// <param name="text">The dialog text to display</param>
        /// <param name="optMsgs">List of option texts</param>
        /// <param name="optClickCall">Callback when an option is clicked</param>
        /// <param name="wunitLeft">World unit to display on left side</param>
        /// <param name="wunitRight">World unit to display on right side</param>
        /// <param name="speaker">Who speaks (lit portrait, the other is dimmed): 0 none (both lit), 1 left, 2 right</param>
        public static void OpenDrama1(string text, List<string> optMsgs, Action<ConfDramaOptionsItem> optClickCall,
            WorldUnitBase wunitLeft, WorldUnitBase wunitRight, int speaker = 0)
        {
            Enqueue(() => Open1(text, optMsgs, optClickCall, wunitLeft, wunitRight, speaker));
        }

        private static void Open1(string text, List<string> optMsgs, Action<ConfDramaOptionsItem> optClickCall,
            WorldUnitBase wunitLeft, WorldUnitBase wunitRight, int speaker)
        {
            var opts = optMsgs.Select((x, i) => new { Index = i, Value = x }).ToArray();
            var dramaId = DialogueId(ModLibConst.DEFAULT_TYPE1_DRAMA_ID, opts.Length);
            SetSpeaker(dramaId, speaker);
            DramaTool.OpenDrama(dramaId, new DramaData
            {
                dialogueText = { [dramaId] = text },
                // exact dialogue: its own options, texts replaced (dialogueOptions would add them a second time)
                dialogueOptions = (IsExact(opts.Length) ? opts.Take(0) : opts).ToIl2CppDictionary(x => DEFAULT_OPT_ID + x.Index, x => x.Value),
                dialogueOptionsText = (IsExact(opts.Length) ? opts : opts.Take(0)).ToIl2CppDictionary(x => DEFAULT_OPT_ID + x.Index, x => x.Value),
                hideDialogueOptions = (IsExact(opts.Length) ? new int[0] : DEFAULT_OPTS.Except(opts.Select((x, i) => DEFAULT_OPT_ID + i))).ToIl2CppList(),
                onOptionsClickCall = Continued(optClickCall),
                unitLeft = wunitLeft,
                unitRight = wunitRight,
            });
        }

        /// <summary>
        /// Opens a type-2 drama dialog with text, options, and custom background.
        /// </summary>
        /// <param name="text">The dialog text to display</param>
        /// <param name="optMsgs">List of option texts</param>
        /// <param name="optClickCall">Callback when an option is clicked</param>
        /// <param name="background">Background image path or identifier</param>
        public static void OpenDrama2(string text, List<string> optMsgs, Action<ConfDramaOptionsItem> optClickCall, string background)
        {
            Enqueue(() => Open2(text, optMsgs, optClickCall, background));
        }

        private static void Open2(string text, List<string> optMsgs, Action<ConfDramaOptionsItem> optClickCall, string background)
        {
            var opts = optMsgs.Select((x, i) => new { Index = i, Value = x }).ToArray();
            var dramaId = DialogueId(ModLibConst.DEFAULT_TYPE2_DRAMA_ID, opts.Length);
            DramaTool.OpenDrama(dramaId, new DramaData
            {
                dialogueText = { [dramaId] = text },
                // exact dialogue: its own options, texts replaced (dialogueOptions would add them a second time)
                dialogueOptions = (IsExact(opts.Length) ? opts.Take(0) : opts).ToIl2CppDictionary(x => DEFAULT_OPT_ID + x.Index, x => x.Value),
                dialogueOptionsText = (IsExact(opts.Length) ? opts : opts.Take(0)).ToIl2CppDictionary(x => DEFAULT_OPT_ID + x.Index, x => x.Value),
                hideDialogueOptions = (IsExact(opts.Length) ? new int[0] : DEFAULT_OPTS.Except(opts.Select((x, i) => DEFAULT_OPT_ID + i))).ToIl2CppList(),
                onOptionsClickCall = Continued(optClickCall),
                backgroud = { [dramaId] = background },
            });
        }

        /// <summary>
        /// Obsolete drama opening method. No longer used.
        /// </summary>
        [Obsolete]
        public static void OpenDrama3()
        {
        }

        /// <summary>
        /// Obsolete drama opening method. No longer used.
        /// </summary>
        [Obsolete]
        public static void OpenDrama4()
        {
        }

        /// <summary>
        /// Obsolete drama opening method. No longer used.
        /// </summary>
        [Obsolete]
        public static void OpenDrama5()
        {
        }

        /// <summary>
        /// Obsolete drama opening method. No longer used.
        /// </summary>
        [Obsolete]
        public static void OpenDrama6()
        {
        }

        /// <summary>
        /// Obsolete drama opening method. No longer used.
        /// </summary>
        [Obsolete]
        public static void OpenDrama7()
        {
        }

        /// <summary>
        /// Obsolete drama opening method. No longer used.
        /// </summary>
        [Obsolete]
        public static void OpenDrama8()
        {
        }

        #region Queue: one drama at a time

        /// <summary>
        /// Queue the dramas opened by OpenDrama1 / OpenDrama2 while another drama is open (the game's or a mod's): opened
        /// over it, the new drama replaced it or was replaced and never seen (e.g. a summary opened with the game's drama
        /// of the month). On by default; false opens at once as before.
        /// </summary>
        public static bool QueueDramas { get; set; } = true;

        /// <summary>
        /// More reasons for a mod to hold the queue (all must be false to open), e.g. a time skip of the mod. The open
        /// drama is always checked. A loading window is not: a drama opened during a time skip interrupts it.
        /// </summary>
        public static List<Func<bool>> QueueBusyChecks { get; } = new List<Func<bool>>();

        /// <summary>
        /// A queued drama opens after no drama was open for this long: a drama of the game and the dramas of its options
        /// (closed, then the next one opened a few frames later) end before a drama of a mod comes. A continuation (the next
        /// line of a story) does not wait for it.
        /// </summary>
        public static int QueueQuietMs { get; set; } = 1000;

        private class Queued
        {
            public Action Open;
            public DateTime Since;
            public bool Continuation;
            /// <summary>The screens up when it was queued (the ones that came after hold it).</summary>
            public Screens At;
        }

        /// <summary>The screens a drama of the map should not open over: a battle, a loading window (battle start, a
        /// region change...), the NPC info (the game's "View" option of a drama).</summary>
        [Flags]
        public enum Screens
        {
            None = 0,
            Battle = 1,
            Loading = 2,
            NpcInfo = 4,
        }

        /// <summary>The screens up now (see Screens).</summary>
        public static Screens ScreensNow()
        {
            var rs = Screens.None;
            try
            {
                // the end of a battle counts as the battle until the map is back: the wait before the result screen
                // (isBattle already false) and the result screen (won / lost); a drama queued on the map opened there and
                // was never seen (TB-20, a battle ended by the game itself)
                if (GameHelper.IsInBattlle() || g.ui.HasUI(UIType.BattleEnd) || g.ui.HasUI(UIType.BattleDie)
                    || (SceneType.battle != null && !g.ui.HasUI(UIType.MapMain)))
                    rs |= Screens.Battle;
                if (g.ui.HasUI(UIType.Loading)) rs |= Screens.Loading;
                if (g.ui.HasUI(UIType.NPCInfo)) rs |= Screens.NpcInfo;
            }
            catch (Exception)
            {
            }
            return rs;
        }

        /// <summary>
        /// A queued drama waits while a screen is up that was not when it was queued (an option of the game's drama started
        /// a battle, opened the NPC info...): a drama queued on the map opens back on the map. A screen already up when it
        /// was queued does not hold it (a drama of a mod opened in a battle or over the NPC info on purpose).
        /// </summary>
        public static bool HoldsScreens { get; set; } = true;

        private static bool HeldByScreens(Queued q) => HoldsScreens && (ScreensNow() & ~q.At) != Screens.None;

        private static readonly List<Queued> _queue = new List<Queued>();
        private static DateTime _lastOpen = DateTime.MinValue;
        private static DateTime _lastBusy = DateTime.MinValue;

        /// <summary>
        /// A window closed (ModDelayEvent.OnCloseUIEnd): a drama or the action course popup starts the quiet period, even
        /// with nothing queued (a drama of a mod opened right after it waits for the next drama of the game's options).
        /// </summary>
        public static void NoteUIClosed(string uiName)
        {
            if (string.IsNullOrEmpty(uiName)) return;
            if (uiName.StartsWith("Drama") || uiName == UIType.ActionCourseInfo.uiName)
                _lastBusy = DateTime.Now;
        }

        /// <summary>A drama (any type, the game's or a mod's) or the game's action course popup that follows some options is open.</summary>
        private static bool DramaOpenNow()
        {
            try
            {
                return GetOpenDrama() != null || g.ui.HasUI(UIType.ActionCourseInfo);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Dramas opened by OpenDrama1 / OpenDrama2 since the game started (tests: a drama opened while the step
        /// timers are paused, in a battle).</summary>
        public static int OpenedDramas { get; private set; }

        /// <summary>The screens up when the last drama opened (tests).</summary>
        public static Screens LastOpenedAt { get; private set; }

        private static void Opened()
        {
            _lastOpen = DateTime.Now;
            OpenedDramas++;
            LastOpenedAt = ScreensNow();
            // a drama of a battle: the battle held at once (the window comes a few frames later)
            UpdateBattleHold();
        }

        /// <summary>Dramas waiting for the open one to close.</summary>
        public static int QueuedDramas { get { lock (_queue) return _queue.Count; } }

        /// <summary>A drama is open or about to open (opened within 300 ms: its window may not be up yet), or a mod holds the queue.</summary>
        public static bool IsDramaBusy() => IsDramaBusy(QueueQuietMs);

        private static bool IsDramaBusy(int quietMs)
        {
            var now = DateTime.Now;
            if ((now - _lastOpen).TotalMilliseconds < 300) return true;
            if (DramaOpenNow()) { _lastBusy = now; return true; }
            if ((now - _lastBusy).TotalMilliseconds < quietMs) return true;
            foreach (var c in QueueBusyChecks.ToArray())
            {
                try { if (c()) return true; }
                catch (Exception ex) { DebugHelper.WriteLine($"DramaHelper.QueueBusyChecks: {ex.Message}"); }
            }
            return false;
        }

        // > 0 while a continuation runs (an option callback of a drama, AsContinuation): what it opens goes to the front
        [ThreadStatic] private static int _continuation;
        // where the next continuation goes in the queue (after the ones queued by the same callback, in their order)
        private static int _insertAt;

        private static void Enqueue(Action open)
        {
            lock (_queue)
            {
                // the dramas queued for another screen (the map, while a battle is up) do not hold one of this screen
                if (!QueueDramas || (!_queue.Any(x => !HeldByScreens(x)) && !IsDramaBusy()))
                {
                    Opened();
                    open();
                    return;
                }
                var q = new Queued { Open = open, Since = DateTime.Now, Continuation = _continuation > 0, At = ScreensNow() };
                if (_continuation > 0)
                {
                    // the next line of a story (or the answer of a choice): right after the drama it follows, before the
                    // dramas queued meanwhile by other features
                    _queue.Insert(Math.Min(_insertAt, _queue.Count), q);
                    _insertAt++;
                }
                else
                    _queue.Add(q);
            }
        }

        /// <summary>
        /// Runs an action as the continuation of the drama just closed: the dramas it opens go to the front of the queue
        /// (in their order), not after the dramas other features queued meanwhile. The option callbacks of OpenDrama1 /
        /// OpenDrama2 run this way already; use it for a continuation run later (e.g. a DelayEvent from a callback).
        /// </summary>
        public static void AsContinuation(Action action)
        {
            if (action == null) return;
            if (_continuation == 0) lock (_queue) _insertAt = 0;
            _continuation++;
            try { action(); }
            finally { _continuation--; }
        }

        private static Action<ConfDramaOptionsItem> Continued(Action<ConfDramaOptionsItem> call)
        {
            if (call == null) return null;
            return o => AsContinuation(() => call(o));
        }

        /// <summary>Opens the first queued drama of the screen up when nothing is open. Called every 500 ms by ModDelayEvent.</summary>
        public static void PumpDramaQueue()
        {
            UpdateBattleHold();
            Queued q;
            lock (_queue)
            {
                if (_queue.Count == 0) return;
                // back to the title screen: the queued dramas belonged to the save left
                if (!GameHelper.IsInGame()) { _queue.Clear(); return; }
                // the first drama of the screen up (a drama queued on the map waits for the battle to end, the dramas of
                // the battle do not wait for it). No time limit: a drama waits for the player to read and answer it (the
                // game never closes one by itself), the next one never opens over it
                q = _queue.FirstOrDefault(x => !HeldByScreens(x));
                if (q == null) return;
                // a continuation follows the drama it answers at once; the others wait for the quiet (the game's chains)
                if (IsDramaBusy(q.Continuation ? 0 : QueueQuietMs)) return;
                _queue.Remove(q);
                Opened();
            }
            try
            {
                q.Open();
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine(new Exception("DramaHelper: a queued drama", ex));
            }
        }

        /// <summary>
        /// Opens the first queued drama of the screen up at once when no drama is open (the quiet period skipped), true when
        /// one opened. For the autotests, which read a drama right after asking for it.
        /// </summary>
        public static bool OpenQueuedNow()
        {
            Queued q;
            lock (_queue)
            {
                if (_queue.Count == 0 || DramaOpenNow()) return false;
                q = _queue.FirstOrDefault(x => !HeldByScreens(x));
                if (q == null) return false;
                _queue.Remove(q);
                Opened();
            }
            try
            {
                q.Open();
                return true;
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine(new Exception("DramaHelper: a queued drama", ex));
                return false;
            }
        }

        /// <summary>Drops the queued dramas (a save left: they belong to it).</summary>
        public static void ClearDramaQueue()
        {
            lock (_queue) _queue.Clear();
        }

        #endregion

        #region Battle held while its dramas are read

        /// <summary>
        /// While a drama is open in a battle, or a drama queued in the battle waits: the battle does not end (the game's
        /// lock <c>battleEnd.lockEndBattle</c>; every enemy dead, the game ends the battle once the lock is off) and the
        /// player cannot die (the NotDie state). Both back as before when the dramas of the battle are read: the value of
        /// the lock of before (a story battle locks it itself), the NotDie state removed when it was added here. No time
        /// limit: a drama waits for the player. On by default.
        /// </summary>
        public static bool HoldsBattleEnd { get; set; } = true;

        /// <summary>True while the battle is held for its dramas (see HoldsBattleEnd).</summary>
        public static bool BattleEndHeld => _heldScene != null;

        private static SceneBattle _heldScene;
        private static bool _heldLock0;
        // BattleEndMgr.BattleEnd(win) asked while the battle is held (a mod ending its battle, the autotests): the game
        // drops it under the lock and never asks again (the battle stood with every enemy dead); kept and asked again
        // when the battle is released
        private static bool? _endRequested;
        private static bool _endPatched;
        private static UnitCtrlBase _heldPlayer;
        private static bool _heldNotDie;

        /// <summary>A drama open in the battle, or one queued in it (not the dramas queued on the map, which wait for the map).</summary>
        private static bool BattleDramaPending()
        {
            if (DramaOpenNow()) return true;
            // opened within 300 ms in a battle: its window may not be up yet
            if ((DateTime.Now - _lastOpen).TotalMilliseconds < 300 && (LastOpenedAt & Screens.Battle) != 0) return true;
            lock (_queue) return _queue.Any(x => (x.At & Screens.Battle) != 0);
        }

        /// <summary>Holds or releases the battle (see HoldsBattleEnd). Called when a drama opens and by the queue pump.</summary>
        public static void UpdateBattleHold()
        {
            try
            {
                SceneBattle scene = GameHelper.IsInBattlle() ? ModBattleEvent.SceneBattle : null;
                // another battle, or back on the map: the held one is gone with its units
                if (_heldScene != null && (scene == null || scene.Pointer != _heldScene.Pointer))
                    ReleaseHold(false);
                var end = scene?.battleEnd;
                if (end == null) return;
                var pending = HoldsBattleEnd && !end.isEnd && BattleDramaPending();
                if (pending && _heldScene == null)
                {
                    PatchBattleEnd();
                    _endRequested = null;
                    _heldScene = scene;
                    _heldLock0 = end.lockEndBattle;
                    end.lockEndBattle = true;
                    _heldPlayer = ModBattleEvent.PlayerUnit;
                    _heldNotDie = false;
                    if (_heldPlayer != null && !_heldPlayer.isDie && !_heldPlayer.IsState(UnitStateType.NotDie))
                    {
                        _heldPlayer.AddState(UnitStateType.NotDie, float.MaxValue);
                        _heldNotDie = true;
                    }
                    DebugHelper.WriteLine($"DramaHelper: battle held for its dramas (lock before: {_heldLock0})");
                }
                else if (!pending && _heldScene != null)
                    ReleaseHold(true);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"DramaHelper.UpdateBattleHold: {ex.Message}");
            }
        }

        private static void ReleaseHold(bool sceneAlive)
        {
            if (sceneAlive)
            {
                try
                {
                    var end = _heldScene.battleEnd;
                    if (end != null) end.lockEndBattle = _heldLock0;
                    // the end asked while held: asked again now (the prefix lets it through: _heldScene cleared first)
                    var asked = _endRequested;
                    _endRequested = null;
                    if (end != null && asked.HasValue && !end.isEnd)
                    {
                        _heldScene = null;
                        DebugHelper.WriteLine($"DramaHelper: the battle end asked while held ({(asked.Value ? "win" : "lose")}) goes on");
                        end.BattleEnd(asked.Value);
                    }
                    if (_heldNotDie && _heldPlayer != null && !_heldPlayer.isDie)
                    {
                        _heldPlayer.DelState(UnitStateType.NotDie);
                        // NotDie keeps a unit at 0 hp: 1 hp left, the next hit decides
                        if (_heldPlayer.data.hp < 1) _heldPlayer.data.hp = 1;
                    }
                }
                catch (Exception ex)
                {
                    DebugHelper.WriteLine($"DramaHelper.ReleaseHold: {ex.Message}");
                }
                DebugHelper.WriteLine("DramaHelper: battle released (its dramas read)");
            }
            _heldScene = null;
            _heldPlayer = null;
            _heldNotDie = false;
            _endRequested = null;
        }

        /// <summary>The prefix of BattleEndMgr.BattleEnd, patched once (ModLib patches nothing else: no PatchAll per mod).</summary>
        private static void PatchBattleEnd()
        {
            if (_endPatched) return;
            _endPatched = true;
            try
            {
                var h = new HarmonyLib.Harmony("ModLib.DramaHelper.BattleEnd");
                h.Patch(HarmonyLib.AccessTools.Method(typeof(BattleEndMgr), nameof(BattleEndMgr.BattleEnd)),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(DramaHelper), nameof(BattleEndPrefix)));
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"DramaHelper.PatchBattleEnd: {ex.Message}");
            }
        }

        /// <summary>A battle end asked while the battle is held for its dramas: kept for the release (see _endRequested).</summary>
        private static bool BattleEndPrefix(BattleEndMgr __instance, bool __0)
        {
            try
            {
                var held = _heldScene?.battleEnd;
                if (held == null || __instance == null || held.Pointer != __instance.Pointer || __instance.isEnd)
                    return true;
                _endRequested = __0;
                DebugHelper.WriteLine($"DramaHelper: battle end ({(__0 ? "win" : "lose")}) kept until its dramas are read");
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        #endregion

        #region Read and drive an open drama

        /// <summary>The open drama UI (any type: dialogue, fortuitous, NPCs around, heresy...), null when none.</summary>
        public static UIDramaBase GetOpenDrama() =>
            g.ui.uiRoot?.GetComponentsInChildren<UIDramaBase>().FirstOrDefault(x => x != null && x.gameObject.activeInHierarchy);

        /// <summary>
        /// Text of the open drama: its longest TextMeshPro text outside the option buttons (an option with an icon tag
        /// can be longer than the dialogue), empty when none.
        /// </summary>
        public static string GetDramaText()
        {
            var ui = GetOpenDrama();
            if (ui == null) return string.Empty;
            return ui.GetComponentsInChildren<TextMeshProUGUI>()
                .Where(x => x.gameObject.activeInHierarchy && !string.IsNullOrEmpty(x.text) && x.GetComponentInParent<UnityEngine.UI.Button>() == null)
                .Select(x => x.text).OrderByDescending(x => x.Length).FirstOrDefault() ?? string.Empty;
        }

        /// <summary>
        /// Options shown by the open drama: (option, label). Options given in code (OpenDrama1...) come from the texts of
        /// the drama data; the others from the game's config (one per id: the game keeps a list per layout, CN/EN).
        /// </summary>
        public static List<Tuple<ConfDramaOptionsItem, string>> GetDramaOptions()
        {
            var ui = GetOpenDrama();
            var rs = new List<Tuple<ConfDramaOptionsItem, string>>();
            if (ui == null) return rs;
            var given = ui.dramaData?.dialogueOptionsText != null && ui.dramaData.dialogueOptionsText.Count > 0 ? ui.dramaData.dialogueOptionsText : ui.dramaData?.dialogueOptions;
            if ((ui.activeOptionsData == null || ui.activeOptionsData.Count == 0) && given != null)
            {
                foreach (var kv in given)
                {
                    var conf = g.conf.dramaOptions.GetItem(kv.Key);
                    if (conf != null) rs.Add(Tuple.Create(conf, kv.Value));
                }
                return rs;
            }
            if (ui.activeOptionsData == null) return rs;
            var texts = ui.dramaData?.dialogueOptionsText;
            var custom = ui.dramaData?.dialogueOptions;
            foreach (var o in ui.activeOptionsData.ToArray())
            {
                if (rs.Any(x => x.Item1.id == o.id)) continue;
                var label = texts != null && texts.ContainsKey(o.id) ? texts[o.id] : custom != null && custom.ContainsKey(o.id) ? custom[o.id] : GameTool.LS(o.text);
                rs.Add(Tuple.Create(o, label));
            }
            return rs;
        }

        /// <summary>Chooses the option of the open drama with this label, as a click does. False when it is not shown.</summary>
        public static bool ChooseDramaOption(string label)
        {
            var ui = GetOpenDrama();
            var o = GetDramaOptions().FirstOrDefault(x => x.Item2 == label);
            if (ui == null || o == null) return false;
            ui.ClickOption(o.Item1);
            return true;
        }

        /// <summary>The next line of the open drama (a click on its text). False without a drama.</summary>
        public static bool NextDramaLine()
        {
            var d = g.ui.HasUI(UIType.DramaDialogue) ? g.ui.GetUI<UIDramaDialogue>(UIType.DramaDialogue) : null;
            if (d != null) { d.OnNextClick(); return true; }
            var f = g.ui.HasUI(UIType.DramaFortuitous) ? g.ui.GetUI<UIDramaFortuitous>(UIType.DramaFortuitous) : null;
            if (f != null) { f.OnNextClick(); return true; }
            var btn = GetOpenDrama()?.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b => b.name.Contains("btnNext"));
            if (btn != null) { btn.onClick.Invoke(); return true; }
            return false;
        }

        /// <summary>
        /// Closes the open drama dialogs (an NPC joining a battle, stalkers, deals...) and an NPC info opened from them:
        /// they wait for a click and block the battle start / end and the game's timers. Also confirms the action
        /// course popup ("the target begs for their life..."; clicked, not closed: its callback goes on). Returns the count.
        /// </summary>
        public static int DismissDramas()
        {
            // during a month run of the game a drama is read through as a player does (the last option: leave / ignore,
            // or the next line): a closed one never calls back and the run waits for it forever (the month never ends)
            if (g.world?.run?.isRunning == true && GetOpenDrama() != null)
            {
                var opts = GetDramaOptions();
                return (opts.Count > 0 ? ChooseDramaOption(opts[opts.Count - 1].Item2) : NextDramaLine()) ? 1 : 0;
            }
            var n = 0;
            // closed, not clicked: the first labeled button of a drama is "View" (opens the NPC info and blocks again)
            foreach (var t in new[] { UIType.DramaDialogue, UIType.DramaFortuitous, UIType.DramaHerdNPC, UIType.DramaDialogueBigTexture, UIType.DramaBigTexture, UIType.NPCInfo })
            {
                if (!g.ui.HasUI(t)) continue;
                g.ui.CloseUI(t);
                n++;
            }
            // a drama window of another type (a drama opened in a battle; none closed above: not the same window twice)
            var other = n == 0 ? GetOpenDrama() : null;
            if (other != null)
            {
                g.ui.CloseUI(other, true);
                n++;
            }
            var course = g.ui.GetUI<UIActionCourseInfo>(UIType.ActionCourseInfo);
            if (course != null && course.btnOK != null && course.btnOK.gameObject.activeInHierarchy && course.btnOK.interactable)
            {
                course.btnOK.onClick.Invoke();
                n++;
            }
            return n;
        }

        #endregion
    }
}