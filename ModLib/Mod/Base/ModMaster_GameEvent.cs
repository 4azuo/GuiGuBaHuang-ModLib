using EGameTypeData;
using UnityEngine;
using ModLib.Helper;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace ModLib.Mod
{
    /// <summary>
    /// ModMaster partial: game (EGameType) events, load sequence and monthly/yearly ticks.
    /// </summary>
    public abstract partial class ModMaster : MonoBehaviour
    {
        #region ModLib - Handlers
        //public virtual void _OnTownAuctionStart(ETypeData e)
        //{
        //    CallEvents("OnTownAuctionStart");
        //}

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnOpenUIStart through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnOpenUIStart(ETypeData e)
        {
            CallEvents<OpenUIStart>("OnOpenUIStart", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnOpenUIEnd through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnOpenUIEnd(ETypeData e)
        {
            CallEvents<OpenUIEnd>("OnOpenUIEnd", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnCloseUIStart through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnCloseUIStart(ETypeData e)
        {
            CallEvents<CloseUIStart>("OnCloseUIStart", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnCloseUIEnd through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnCloseUIEnd(ETypeData e)
        {
            CallEvents<CloseUIEnd>("OnCloseUIEnd", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnInitWorld through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnInitWorld(ETypeData e)
        {
            CallEvents<ETypeData>("OnInitWorld", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnLoadSceneStart through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnLoadSceneStart(ETypeData e)
        {
            CallEvents<LoadSceneStart>("OnLoadSceneStart", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnLoadScene through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnLoadScene(ETypeData e)
        {
            CallEvents<LoadScene>("OnLoadScene", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnIntoWorld through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnIntoWorld(ETypeData e)
        {
            CallEvents<ETypeData>("OnIntoWorld", e);
        }

        /// <summary>SaveData events run by this mod (OnSave), and those skipped (raised again by the game inside a save of ModLib).</summary>
        public int SaveEventsHandled { get; private set; }

        /// <summary>See <see cref="SaveEventsHandled"/>.</summary>
        public int SaveEventsSkipped { get; private set; }

        /// <summary>
        /// Save callback: runs OnSave only when game variables exist and a save game is open.
        /// </summary>
        public virtual void _OnSave(ETypeData e)
        {
            // a save of ModLib raises SaveData itself before g.data.SaveData, which raises it again: run once
            if (GameHelper.IsModLibSaveCall)
            {
                SaveEventsSkipped++;
                return;
            }
            SaveEventsHandled++;
            if (Gamevars == null)
                return;

            if (GameHelper.IsInGame())
            {
                // a month spread over frames is saved whole, never half done
                FinishMonth();
                CallEvents<ETypeData>("OnSave", e);
            }
            Guard("BalanceStats", BalanceStatsHelper.FlushAll);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnOpenDrama through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnOpenDrama(ETypeData e)
        {
            CallEvents<OpenDrama>("OnOpenDrama", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnOpenNPCInfoUI through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnOpenNPCInfoUI(ETypeData e)
        {
            CallEvents<OpenNPCInfoUI>("OnOpenNPCInfoUI", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnTaskAdd through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnTaskAdd(ETypeData e)
        {
            CallEvents<TaskAdd>("OnTaskAdd", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnTaskComplete through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnTaskComplete(ETypeData e)
        {
            CallEvents<TaskComplete>("OnTaskComplete", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnTaskFail through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnTaskFail(ETypeData e)
        {
            CallEvents<TaskFail>("OnTaskFail", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnTaskGive through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnTaskGive(ETypeData e)
        {
            CallEvents<TaskGive>("OnTaskGive", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnTaskOverl through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnTaskOverl(ETypeData e)
        {
            CallEvents<TaskOverl>("OnTaskOverl", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnUnitSetGrade through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnUnitSetGrade(ETypeData e)
        {
            CallEvents<ETypeData>("OnUnitSetGrade", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnUnitSetHeartState through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnUnitSetHeartState(ETypeData e)
        {
            CallEvents<ETypeData>("OnUnitSetHeartState", e);
        }

        /// <summary>
        /// Native game callback (registered in Init()). Forwards the event to OnWorldRunStart through CallEvents, which logs timing and catches exceptions.
        /// </summary>
        public virtual void _OnWorldRunStart(ETypeData e)
        {
            CallEvents<WorldRunStart>("OnWorldRunStart", e);
        }

        /// <summary>
        /// Months the running OnMonthly / OnMonthlyForEachWUnit stand for: 1 in normal play, N when the calendar moved
        /// N months since the previous dispatch (a time skip advancing several months at once). Handlers that accumulate
        /// (interest, fees, growth...) multiply by it; handlers that roll a monthly chance use ChanceOver.
        /// </summary>
        public static int MonthsPassed { get; private set; } = 1;

        /// <summary>Years the running OnYearly stands for (year boundaries crossed since the previous dispatch).</summary>
        public static int YearsPassed { get; private set; } = 1;

        /// <summary>
        /// Times an "every period months" handler is due in the running dispatch: the multiples of period passed in the
        /// months it stands for (normal play: 1 when the month is a multiple of period, else 0).
        /// </summary>
        public static int Ticks(int period) => TimeScaleHelper.Ticks(GameHelper.GetGameTotalMonth(), MonthsPassed, period);

        /// <summary>Chance (0-100) of something with a monthly (or yearly) chance happening at least once over n months (years).</summary>
        public static float ChanceOver(float chance, int n) => TimeScaleHelper.ChanceOver(chance, n);

        /// <summary>
        /// World-run end callback. When the month changed: refreshes the ParameterStore and raises
        /// OnRefreshParameterStoreOnMonthly, OnFirstMonth (once), OnMonthly, OnMonthlyForEachWUnit and OnYearly (when
        /// a year boundary was crossed), then OnWorldRunEnd. MonthsPassed / YearsPassed tell what the dispatch stands for.
        /// With SliceNextMonth set, that month is spread over frames (MonthInProgress until it ends, WhenMonthDone).
        /// </summary>
        public virtual void _OnWorldRunEnd(ETypeData e)
        {
            if (Gamevars == null)
                return;

            if (GameHelper.IsInGame())
            {
                // a month still spread over frames ends first (the months never overlap)
                FinishMonth();
                if (Gamevars.CurMonth != g.game.world.run.roundMonth)
                {
                    var prev = Gamevars.CurMonth;
                    var cur = g.game.world.run.roundMonth;
                    MonthsPassed = TimeScaleHelper.MonthsBetween(prev, cur);
                    YearsPassed = TimeScaleHelper.YearsBetween(prev, cur);
                    Gamevars.CurMonth = cur;
                    var sliceMs = SliceNextMonth;
                    SliceNextMonth = 0;
                    // DebugMode Fine: the time of each phase and of each handler, written after the month (WriteProfile)
                    monthProfiling = ModLibConfigs.DebugMode >= Enum.DebugModeEnum.Fine;
                    monthSliceTicks = (long)(System.Diagnostics.Stopwatch.Frequency * (sliceMs / 1000.0));
                    monthUnits = 0;
                    monthUnitsDone = 0;
                    monthRun = MonthSteps(e, sliceMs > 0).GetEnumerator();
                    // spread: the first slice now, the next ones every frame (StepMonthFrame); else all of it now
                    StepMonth(sliceMs > 0 ? monthSliceTicks : long.MaxValue);
                    return;
                }

                //end run
                CallEvents<WorldRunEnd>("OnWorldRunEnd", e);
            }
        }

        // ------------------------------------------------------------------ a month of the mods, step by step

        /// <summary>
        /// Milliseconds of work a frame for the next month of the mods (consumed by it), 0: the whole month at once (the
        /// month runs of the game itself). A time skip sets it for its months of the mods (TimeSkipEvent of Taoist): the
        /// window keeps drawing (loading spinner, progress) instead of freezing for the whole month. The order of the
        /// calls is the same: OnMonthly / OnYearly handler by handler, OnMonthlyForEachWUnit unit by unit; between two
        /// frames other things of the game may run (OnMonoUpdate, timers).
        /// </summary>
        public static int SliceNextMonth { get; set; }

        /// <summary>A month of the mods is spread over frames and not over yet.</summary>
        public static bool MonthInProgress => ModObj?.monthRun != null;

        /// <summary>Share (0-1) of the units of the running month already done (1 when none runs).</summary>
        public static float MonthProgress => ModObj?.monthRun == null ? 1f : ModObj.monthUnits <= 0 ? 0f : Math.Min(1f, ModObj.monthUnitsDone / (float)ModObj.monthUnits);

        /// <summary>Runs act when the month of the mods spread over frames ends (at once when none runs).</summary>
        public static void WhenMonthDone(Action act)
        {
            if (act == null) return;
            if (ModObj?.monthRun == null) act();
            else ModObj.monthDone.Add(act);
        }

        private IEnumerator<bool> monthRun;
        private readonly List<Action> monthDone = new List<Action>();
        private string monthPhase;
        private bool monthProfiling;
        private long monthSliceTicks;
        private int monthUnits, monthUnitsDone;
        private bool monthStepping;

        /// <summary>Runs the steps of the month until maxTicks of work (Stopwatch ticks) are spent or the month ends.</summary>
        private void StepMonth(long maxTicks)
        {
            var it = monthRun;
            // called again from inside a step (the save of OnWorldRunEnd raises SaveData -> _OnSave -> FinishMonth): the
            // month goes on where it is (a nested MoveNext of a running iterator returns false: the month would end early)
            if (it == null || monthStepping)
                return;
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var stepStart = start;
            var ended = false;
            monthStepping = true;
            try
            {
                while (true)
                {
                    if (!it.MoveNext()) { ended = true; break; }
                    var now = System.Diagnostics.Stopwatch.GetTimestamp();
                    // the step belongs to the phase it ran in (set by the step itself when a phase starts)
                    if (monthProfiling && monthPhase != null)
                        EventHelper.AddProfile($"month:{monthPhase}", now - stepStart);
                    stepStart = now;
                    if (now - start >= maxTicks)
                        break;
                }
            }
            catch (Exception ex)
            {
                // a broken month must not hold the callers (WhenMonthDone) for ever
                DebugHelper.WriteLine(new Exception("【Error】month of the mods", ex));
                ended = true;
            }
            finally
            {
                monthStepping = false;
            }
            if (!ended)
                return;
            MonthsPassed = 1;
            YearsPassed = 0;
            monthRun = null;
            var done = monthDone.ToArray();
            monthDone.Clear();
            foreach (var act in done)
            {
                try { act(); }
                catch (Exception ex) { DebugHelper.WriteLine(new Exception("【Error】month of the mods: WhenMonthDone", ex)); }
            }
        }

        /// <summary>The month spread over frames: its next slice (called every frame, before OnMonoUpdate).</summary>
        private void StepMonthFrame()
        {
            if (monthRun != null)
                StepMonth(monthSliceTicks);
        }

        /// <summary>Ends the month spread over frames at once (a new month, a save).</summary>
        public void FinishMonth()
        {
            if (monthRun != null)
                StepMonth(long.MaxValue);
        }

        /// <summary>The ModMaster method is the one of ModLib (a mod overriding it gets that call in one go).</summary>
        private bool IsOwn(string methodName) =>
            GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)?.DeclaringType == typeof(ModMaster);

        /// <summary>
        /// The month of the mods as steps (one MoveNext a step). In one go: the calls of before (CallEvents). Spread
        /// (sliced): the handlers of OnMonthly / OnYearly one by one and OnMonthlyForEachWUnit unit by unit, same order.
        /// </summary>
        private IEnumerable<bool> MonthSteps(ETypeData e, bool sliced)
        {
            monthPhase = "RefreshParameterStore";
            // not refreshed: the units of the month before, rather than no month at all (and no save)
            Guard("RefreshParameterStore", RefreshParameterStore);
            yield return true;
            monthPhase = "OnRefreshParameterStoreOnMonthly";
            CallEvents("OnRefreshParameterStoreOnMonthly");
            yield return true;

            //first month
            if (Gamevars.LoadFirstMonth)
            {
                monthPhase = "OnFirstMonth";
                CallEvents("OnFirstMonth");
                Gamevars.LoadFirstMonth = false;
                yield return true;
            }
            //monthly
            monthPhase = "OnMonthly";
            if (sliced && IsOwn("OnMonthly"))
            {
                foreach (var step in EventHelper.MinorEventSteps("OnMonthly"))
                    yield return step;
            }
            else
            {
                CallEvents("OnMonthly");
                yield return true;
            }
            var units = ParameterStore?.WUnits;
            monthUnits = units?.Length ?? 0;
            monthPhase = $"OnMonthlyForEachWUnit ({monthUnits} units)";
            if (sliced && IsOwn("OnMonthlyForEachWUnit"))
            {
                foreach (var step in EventHelper.ForEachWUnitSteps(units))
                {
                    monthUnitsDone++;
                    yield return step;
                }
            }
            else
            {
                CallEvents("OnMonthlyForEachWUnit");
                monthUnitsDone = monthUnits;
                yield return true;
            }
            //yearly (once even when several years passed: YearsPassed)
            if (YearsPassed > 0)
            {
                monthPhase = "OnYearly";
                if (sliced && IsOwn("OnYearly"))
                {
                    foreach (var step in EventHelper.MinorEventSteps("OnYearly"))
                        yield return step;
                }
                else
                {
                    CallEvents("OnYearly");
                    yield return true;
                }
            }
            MonthsPassed = 1;
            YearsPassed = 0;

            //end run (+ save)
            monthPhase = "OnWorldRunEnd + save";
            CallEvents<WorldRunEnd>("OnWorldRunEnd", e);
            yield return true;
            monthPhase = null;
            if (monthProfiling)
                EventHelper.WriteProfile($"month {GameHelper.GetGameYear()}/{GameHelper.GetGameMonth()}");
        }
        #endregion

        #region ModLib - Events
        /// <summary>
        /// Logs the opened UI and dispatches OnOpenUIStart.
        /// </summary>
        public virtual void OnOpenUIStart(OpenUIStart e)
        {
            DebugHelper.WriteLine($"Open: {e.uiType.uiName}");
            EventHelper.RunMinorEvents("OnOpenUIStart", e);
        }

        /// <summary>
        /// First UI ever: runs OnInitMod, OnInitConf, OnInitEObj, OnLoadGlobals.
        /// First MapMain of a save: OnLoadGameVariables, OnLoadGameCaches, then OnLoadNewGame (new save only), OnLoadGameBefore, OnLoadGame, OnLoadGameAfter.
        /// Finally dispatches OnOpenUIEnd.
        /// </summary>
        public virtual void OnOpenUIEnd(OpenUIEnd e)
        {
            if (loadModFlg)
            {
                CallEvents("OnInitMod");
                CallEvents("OnInitConf");
                CallEvents("OnInitEObj");
                CallEvents("OnLoadGlobals");
                loadModFlg = false;
            }

            if (GameHelper.IsInGame())
            {
                if (e.uiType.uiName == UIType.MapMain.uiName)
                {
                    if (loadSttFlg)
                    {
                        CallEvents("OnLoadGameVariables");
                        CallEvents("OnLoadGameCaches");
                        loadSttFlg = false;
                    }

                    // its file could not be read (logged): the variables of a save already played, rather than no event of the mods at all
                    if (Gamevars == null)
                        Gamevars = new ModLib.Object.Gamevar { LoadNewGame = false, LoadFirstMonth = false };

                    if (Gamevars.LoadNewGame)
                    {
                        CallEvents("OnLoadNewGame");
                        Gamevars.LoadNewGame = false;
                    }

                    if (Gamevars.LoadGameBefore)
                    {
                        CallEvents("OnLoadGameBefore");
                        Gamevars.LoadGameBefore = false;
                    }

                    if (Gamevars.LoadGame)
                    {
                        CallEvents("OnLoadGame");
                        Gamevars.LoadGame = false;
                    }

                    if (Gamevars.LoadGameAfter)
                    {
                        CallEvents("OnLoadGameAfter");
                        Gamevars.LoadGameAfter = false;
                    }

                    //if (e.uiType.uiName == UIType.Town.uiName) <- Have a problem with the condition
                    //{
                    //    if (InGameSettings.LoadMapNewGame)
                    //    {
                    //        CallEvents("OnLoadMapNewGame");
                    //        InGameSettings.LoadMapNewGame = false;
                    //    }

                    //    if (InGameSettings.LoadMapFirst)
                    //    {
                    //        CallEvents("OnLoadMapFirst");
                    //        InGameSettings.LoadMapFirst = false;
                    //    }
                    //}
                }
            }

            EventHelper.RunMinorEvents("OnOpenUIEnd", e);
        }

        /// <summary>
        /// Dispatches OnCloseUIStart to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnCloseUIStart(CloseUIStart e)
        {
            EventHelper.RunMinorEvents("OnCloseUIStart", e);
        }

        /// <summary>
        /// Dispatches OnCloseUIEnd and logs the closed UI.
        /// </summary>
        public virtual void OnCloseUIEnd(CloseUIEnd e)
        {
            EventHelper.RunMinorEvents("OnCloseUIEnd", e);
            DebugHelper.WriteLine($"Close: {e.uiType.uiName}");
        }

        /// <summary>
        /// Dispatches OnLoadNewGame to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnLoadNewGame()
        {
            EventHelper.RunMinorEvents("OnLoadNewGame");
        }

        /// <summary>
        /// Dispatches OnLoadGameBefore to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnLoadGameBefore()
        {
            // a new game: the saves queued for the previous one are dropped (GameHelper.Saves), its save diagnostics too
            GameHelper.NoteGameLoading();
            EventHelper.RunMinorEvents("OnLoadGameBefore");
        }

        /// <summary>
        /// Dispatches OnLoadGame to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnLoadGame()
        {
            //save folder of this save -> player unit id (to remove the mod data once the save is deleted)
            try { SaveCleanupHelper.Register(SaveCleanupHelper.IndexPath(SaveCleanupHelper.GameDataPath), g.cache?.curCache?.data?.folder, g.world.playerUnit.GetUnitId()); }
            catch (System.Exception ex) { DebugHelper.WriteLine($"Save index not updated: {ex.Message}"); }
            EventHelper.RunMinorEvents("OnLoadGame");
        }

        /// <summary>
        /// Dispatches OnLoadGameAfter to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnLoadGameAfter()
        {
            EventHelper.RunMinorEvents("OnLoadGameAfter");
        }

        //public virtual void OnLoadMapNewGame()
        //{
        //    EventHelper.RunMinorEvents("OnLoadMapNewGame");
        //}

        //public virtual void OnLoadMapFirst()
        //{
        //    EventHelper.RunMinorEvents("OnLoadMapFirst");
        //}

        /// <summary>
        /// Dispatches OnInitWorld to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnInitWorld(ETypeData e)
        {
            EventHelper.RunMinorEvents("OnInitWorld", e);
        }

        /// <summary>
        /// Dispatches OnLoadScene to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnLoadScene(LoadScene e)
        {
            EventHelper.RunMinorEvents("OnLoadScene", e);
        }

        /// <summary>
        /// Dispatches OnLoadSceneStart to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnLoadSceneStart(LoadSceneStart e)
        {
            EventHelper.RunMinorEvents("OnLoadSceneStart", e);
        }

        /// <summary>
        /// Dispatches OnIntoWorld to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnIntoWorld(ETypeData e)
        {
            EventHelper.RunMinorEvents("OnIntoWorld", e);
        }

        /// <summary>
        /// Dispatches OnFirstMonth to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnFirstMonth()
        {
            EventHelper.RunMinorEvents("OnFirstMonth");
        }

        /// <summary>
        /// Dispatches OnYearly to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnYearly()
        {
            EventHelper.RunMinorEvents("OnYearly");
        }

        /// <summary>
        /// Dispatches OnMonthly to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnMonthly()
        {
            EventHelper.RunMinorEvents("OnMonthly");
        }

        /// <summary>
        /// Dispatches OnRefreshParameterStoreOnMonthly to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnRefreshParameterStoreOnMonthly()
        {
            EventHelper.RunMinorEvents("OnRefreshParameterStoreOnMonthly");
        }

        /// <summary>
        /// Dispatches OnMonthlyForEachWUnit once for every unit of the ParameterStore; the handlers of a mod that set
        /// its own ParameterStore this month (ModChild.SetParameterStore) get only the units of that store.
        /// </summary>
        public virtual void OnMonthlyForEachWUnit()
        {
            EventHelper.RunMinorEventsForEachWUnit(ParameterStore.WUnits);
        }

        /// <summary>
        /// Dispatches OnSave, then saves game variables, all caches and the log.
        /// </summary>
        public virtual void OnSave(ETypeData e)
        {
            DebugHelper.WriteLine($"Save: {GameHelper.GetGameYear()}年{GameHelper.GetGameMonth()}月{GameHelper.GetGameDay()}日");
            EventHelper.RunMinorEvents("OnSave", e);
            // each on its own: the data of the mods is saved even when the variables are not
            Guard("save of the variables", () => Gamevars.Save());
            Guard("save of the caches", CacheHelper.Save);
            DebugHelper.Save();
        }

        /// <summary>
        /// Dispatches OnOpenDrama to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnOpenDrama(OpenDrama e)
        {
            EventHelper.RunMinorEvents("OnOpenDrama", e);
        }

        /// <summary>
        /// Dispatches OnOpenNPCInfoUI to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnOpenNPCInfoUI(OpenNPCInfoUI e)
        {
            EventHelper.RunMinorEvents("OnOpenNPCInfoUI", e);
        }

        /// <summary>
        /// Dispatches OnTaskAdd to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnTaskAdd(TaskAdd e)
        {
            EventHelper.RunMinorEvents("OnTaskAdd", e);
        }

        /// <summary>
        /// Dispatches OnTaskComplete to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnTaskComplete(TaskComplete e)
        {
            EventHelper.RunMinorEvents("OnTaskComplete", e);
        }

        /// <summary>
        /// Dispatches OnTaskFail to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnTaskFail(TaskFail e)
        {
            EventHelper.RunMinorEvents("OnTaskFail", e);
        }

        /// <summary>
        /// Dispatches OnTaskGive to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnTaskGive(TaskGive e)
        {
            EventHelper.RunMinorEvents("OnTaskGive", e);
        }

        /// <summary>
        /// Dispatches OnTaskOverl to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnTaskOverl(TaskOverl e)
        {
            EventHelper.RunMinorEvents("OnTaskOverl", e);
        }

        /// <summary>
        /// Dispatches OnUnitSetGrade to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnUnitSetGrade(ETypeData e)
        {
            EventHelper.RunMinorEvents("OnUnitSetGrade", e);
        }

        /// <summary>
        /// Dispatches OnUnitSetHeartState to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnUnitSetHeartState(ETypeData e)
        {
            EventHelper.RunMinorEvents("OnUnitSetHeartState", e);
        }

        /// <summary>
        /// Dispatches OnWorldRunStart to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnWorldRunStart(WorldRunStart e)
        {
            EventHelper.RunMinorEvents("OnWorldRunStart", e);
        }

        /// <summary>
        /// True while a mod runs many months in a row (time skip) and saves only some of them: OnWorldRunEnd does not save.
        /// </summary>
        public static bool NoSaveOnWorldRunEnd { get; set; }

        /// <summary>
        /// Dispatches OnWorldRunEnd, then saves the game (unless NoSaveOnWorldRunEnd).
        /// </summary>
        public virtual void OnWorldRunEnd(WorldRunEnd e)
        {
            DebugHelper.WriteLine($"WorldRunEnd: {GameHelper.GetGameYear()}年{GameHelper.GetGameMonth()}月{GameHelper.GetGameDay()}日{(NoSaveOnWorldRunEnd ? " (no save)" : string.Empty)}");
            EventHelper.RunMinorEvents("OnWorldRunEnd", e);
            if (!NoSaveOnWorldRunEnd)
                GameHelper.SaveGame();
        }

        /// <summary>
        /// Dispatches OnMonoUpdate to every loaded ModEvent that overrides it (EventHelper.RunMinorEvents honours EventCondition and delays).
        /// </summary>
        public virtual void OnMonoUpdate()
        {
            // windows waiting for their UI of the game (UICustom1.WhenFree / UICustom2.WhenFree)
            Guard("UICustomQueue", updateQueue);
            // the popup menu: a right click or Escape closes it
            Guard("UIPopupMenu", updatePopup);
            EventHelper.RunMinorEvents("OnMonoUpdate");
        }

        // kept: no delegate made every frame
        private static readonly Action updateQueue = ModLib.Object.UICustomQueue.Update;
        private static readonly Action updatePopup = ModLib.Object.UIPopupMenu.Update;
        #endregion
    }
}