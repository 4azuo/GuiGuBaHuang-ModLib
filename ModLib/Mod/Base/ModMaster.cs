using ModLib.Helper;
using ModLib.Object;
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnhollowerBaseLib;
using UnhollowerRuntimeLib;
using UnityEngine;

namespace ModLib.Mod
{
    /// <summary>
    /// ModLib core (MonoBehaviour created by the ModLib mod). Registers game timers/events, dispatches them to ModEvents,
    /// manages the load sequence (mod -&gt; configs -&gt; enums -&gt; global caches -&gt; game variables -&gt; game caches) and saving.
    /// </summary>
    public abstract partial class ModMaster : MonoBehaviour
    {
        protected static HarmonyLib.Harmony harmony;
        private bool loadModFlg = true;
        private bool loadSttFlg = true;

        public static ModMaster ModObj { get; protected set; }
        public abstract string ModName { get; }
        public abstract string ModId { get; }
        public abstract string Version { get; }
        public Gamevar Gamevars { get; protected set; }
        public ParameterStore ParameterStore { get; protected set; }
        public ModConfigs ModLibConfigs { get; protected set; } = new ModConfigs(); //default

        #region caller
        private Action callTimeUpdate10ms;
        private Action callTimeUpdate100ms;
        private Action callTimeUpdate200ms;
        private Action callTimeUpdate500ms;
        private Action callTimeUpdate1000ms;
        private Action<ETypeData> callPlayerOpenTreeVault;
        private Action<ETypeData> callPlayerEquipCloth;
        private Action<ETypeData> callPlayerInMonstArea;
        private Action<ETypeData> callPlayerRoleEscapeInMap;
        private Action<ETypeData> callPlayerRoleUpGradeBig;
        private Action<ETypeData> callUpGradeAndCloseFateFeatureUI;
        private Action<ETypeData> callUseHobbyProps;
        //private Action<ETypeData> callFortuitousTrigger;
        //private Action<ETypeData> callTownAuctionStart;
        private Action<ETypeData> callOpenUIStart;
        private Action<ETypeData> callOpenUIEnd;
        private Action<ETypeData> callCloseUIStart;
        private Action<ETypeData> callCloseUIEnd;
        private Action<ETypeData> callInitWorld;
        private Action<ETypeData> callLoadSceneStart;
        private Action<ETypeData> callLoadScene;
        private Action<ETypeData> callIntoWorld;
        private Action<ETypeData> callSave;
        private Action<ETypeData> callOpenDrama;
        private Action<ETypeData> callOpenNPCInfoUI;
        private Action<ETypeData> callTaskAdd;
        private Action<ETypeData> callTaskComplete;
        private Action<ETypeData> callTaskFail;
        private Action<ETypeData> callTaskGive;
        private Action<ETypeData> callTaskOverl;
        private Action<ETypeData> callUnitSetGrade;
        private Action<ETypeData> callUnitSetHeartState;
        private Action<ETypeData> callBattleUnitInit;
        private Action<ETypeData> callBattleUnitHit;
        private Action<ETypeData> callBattleUnitHitDynIntHandler;
        private Action<ETypeData> callBattleUnitShieldHitDynIntHandler;
        private Action<ETypeData> callBattleUnitUseProp;
        private Action<ETypeData> callBattleUnitUseSkill;
        private Action<ETypeData> callBattleUnitUseStep;
        private Action<ETypeData> callBattleUnitDie;
        private Action<ETypeData> callBattleUnitDieEnd;
        private Action<ETypeData> callBattleUnitAddEffectStart;
        private Action<ETypeData> callBattleUnitAddEffect;
        private Action<ETypeData> callBattleUnitAddHP;
        private Action<ETypeData> callBattleUnitUpdateProperty;
        private Action<ETypeData> callBattleSetUnitType;
        private Action<ETypeData> callBattleStart;
        private Action<ETypeData> callBattleEnd;
        private Action<ETypeData> callBattleEndFront;
        private Action<ETypeData> callBattleEndHandler;
        private Action<ETypeData> callBattleEscapeFailed;
        private Action<ETypeData> callBattleExit;
        private Action<ETypeData> callWorldRunStart;
        private Action<ETypeData> callWorldRunEnd;
        #endregion

        #region timer
        private TimerMgr.CoroutineTime timerUpdate10ms;
        private TimerMgr.CoroutineTime timerUpdate100ms;
        private TimerMgr.CoroutineTime timerUpdate200ms;
        private TimerMgr.CoroutineTime timerUpdate500ms;
        private TimerMgr.CoroutineTime timerUpdate1000ms;
        #endregion

        #region event
        private EventsMgr.EventsData eventPlayerOpenTreeVault1;
        private EventsMgr.EventsData eventPlayerOpenTreeVault2;
        private EventsMgr.EventsData eventPlayerEquipCloth;
        private EventsMgr.EventsData eventPlayerInMonstArea;
        private EventsMgr.EventsData eventPlayerRoleEscapeInMap;
        private EventsMgr.EventsData eventPlayerRoleUpGradeBig;
        private EventsMgr.EventsData eventUpGradeAndCloseFateFeatureUI;
        private EventsMgr.EventsData eventUseHobbyProps;
        //private EventsMgr.EventsData eventFortuitousTrigger;
        //private EventsMgr.EventsData eventTownAuctionStart1;
        //private EventsMgr.EventsData eventTownAuctionStart2;
        //private EventsMgr.EventsData eventTownAuctionStart3;
        //private EventsMgr.EventsData eventTownAuctionStart4;
        //private EventsMgr.EventsData eventTownAuctionStart5;
        //private EventsMgr.EventsData eventTownAuctionStart6;
        //private EventsMgr.EventsData eventTownAuctionStart7;
        //private EventsMgr.EventsData eventTownAuctionStart8;
        //private EventsMgr.EventsData eventTownAuctionStart9;
        //private EventsMgr.EventsData eventTownAuctionStart10;
        private EventsMgr.EventsData eventOpenUIStart;
        private EventsMgr.EventsData eventOpenUIEnd;
        private EventsMgr.EventsData eventCloseUIStart;
        private EventsMgr.EventsData eventCloseUIEnd;
        private EventsMgr.EventsData eventInitWorld;
        private EventsMgr.EventsData eventLoadSceneStart;
        private EventsMgr.EventsData eventLoadScene;
        private EventsMgr.EventsData eventIntoWorld;
        private EventsMgr.EventsData eventSave;
        private EventsMgr.EventsData eventOpenDrama;
        private EventsMgr.EventsData eventOpenNPCInfoUI;
        private EventsMgr.EventsData eventTaskAdd;
        private EventsMgr.EventsData eventTaskComplete;
        private EventsMgr.EventsData eventTaskFail;
        private EventsMgr.EventsData eventTaskGive;
        private EventsMgr.EventsData eventTaskOverl;
        private EventsMgr.EventsData eventUnitSetGrade;
        private EventsMgr.EventsData eventUnitSetHeartState;
        private EventsMgr.EventsData eventBattleUnitInit;
        private EventsMgr.EventsData eventBattleUnitHit;
        private EventsMgr.EventsData eventBattleUnitHitDynIntHandler;
        private EventsMgr.EventsData eventBattleUnitShieldHitDynIntHandler;
        private EventsMgr.EventsData eventBattleUnitUseProp;
        private EventsMgr.EventsData eventBattleUnitUseSkill;
        private EventsMgr.EventsData eventBattleUnitUseStep;
        private EventsMgr.EventsData eventBattleUnitDie;
        private EventsMgr.EventsData eventBattleUnitDieEnd;
        private EventsMgr.EventsData eventBattleUnitAddEffectStart;
        private EventsMgr.EventsData eventBattleUnitAddEffect;
        private EventsMgr.EventsData eventBattleUnitAddHP;
        private EventsMgr.EventsData eventBattleUnitUpdateProperty;
        private EventsMgr.EventsData eventBattleSetUnitType;
        private EventsMgr.EventsData eventBattleStart;
        private EventsMgr.EventsData eventBattleEnd;
        private EventsMgr.EventsData eventBattleEndFront;
        private EventsMgr.EventsData eventBattleEndHandler;
        private EventsMgr.EventsData eventBattleEscapeFailed;
        private EventsMgr.EventsData eventBattleExit;
        private EventsMgr.EventsData eventWorldRunStart;
        private EventsMgr.EventsData eventWorldRunEnd;
        #endregion

        #region mono
        private MonoUpdater monoUpdater;
        private static bool monoUpdaterRegistered;
        #endregion

        //GameEvent
        /// <summary>
        /// Called by the game when ModLib loads: patches Harmony, registers timers (10/100/200/500/1000 ms),
        /// map/game/battle events and the MonoUpdater used for OnMonoUpdate.
        /// </summary>
        public virtual void Init()
        {
            try
            {
                DebugHelper.SetMainThread();
                // High, never RealTime: run as administrator, RealTime takes the CPU from the mouse, the sound and the disk.
                // Refused by the system (an anti-virus...): the game goes on without it.
                try
                {
                    using (var process = Process.GetCurrentProcess())
                        process.PriorityClass = ProcessPriorityClass.High;
                }
                catch (Exception ex) { DebugHelper.WriteLine($"Process priority not set: {ex.Message}"); }

                DebugHelper.WriteLine("Load.");

                ModObj = this;

                //load harmony
                harmony?.UnpatchSelf();
                harmony = new HarmonyLib.Harmony(ModName);
                // class by class: one the game refuses (changed by an update...) is logged, the other patches are still applied
                foreach (var type in HarmonyLib.AccessTools.GetTypesFromAssembly(Assembly.GetExecutingAssembly()))
                    Guard($"Patch {type.FullName} not applied", () => harmony.CreateClassProcessor(type).Patch());

                //declare caller
                #region caller
                callTimeUpdate10ms = _OnTimeUpdate10ms;
                callTimeUpdate100ms = _OnTimeUpdate100ms;
                callTimeUpdate200ms = _OnTimeUpdate200ms;
                callTimeUpdate500ms = _OnTimeUpdate500ms;
                callTimeUpdate1000ms = _OnTimeUpdate1000ms;
                callPlayerOpenTreeVault = _OnPlayerOpenTreeVault;
                callPlayerEquipCloth = _OnPlayerEquipCloth;
                callPlayerInMonstArea = _OnPlayerInMonstArea;
                callPlayerRoleEscapeInMap = _OnPlayerRoleEscapeInMap;
                callPlayerRoleUpGradeBig = _OnPlayerRoleUpGradeBig;
                callUpGradeAndCloseFateFeatureUI = _OnUpGradeAndCloseFateFeatureUI;
                callUseHobbyProps = _OnUseHobbyProps;
                //callFortuitousTrigger = _OnFortuitousTrigger;
                //callTownAuctionStart = _OnTownAuctionStart;
                callOpenUIStart = _OnOpenUIStart;
                callOpenUIEnd = _OnOpenUIEnd;
                callCloseUIStart = _OnCloseUIStart;
                callCloseUIEnd = _OnCloseUIEnd;
                callInitWorld = _OnInitWorld;
                callLoadSceneStart = _OnLoadSceneStart;
                callLoadScene = _OnLoadScene;
                callIntoWorld = _OnIntoWorld;
                callSave = _OnSave;
                callOpenDrama = _OnOpenDrama;
                callOpenNPCInfoUI = _OnOpenNPCInfoUI;
                callTaskAdd = _OnTaskAdd;
                callTaskComplete = _OnTaskComplete;
                callTaskFail = _OnTaskFail;
                callTaskGive = _OnTaskGive;
                callTaskOverl = _OnTaskOverl;
                callUnitSetGrade = _OnUnitSetGrade;
                callUnitSetHeartState = _OnUnitSetHeartState;
                callBattleUnitInit = _OnBattleUnitInit;
                callBattleUnitHit = _OnBattleUnitHit;
                callBattleUnitHitDynIntHandler = _OnBattleUnitHitDynIntHandler;
                callBattleUnitShieldHitDynIntHandler = _OnBattleUnitShieldHitDynIntHandler;
                callBattleUnitUseProp = _OnBattleUnitUseProp;
                callBattleUnitUseSkill = _OnBattleUnitUseSkill;
                callBattleUnitUseStep = _OnBattleUnitUseStep;
                callBattleUnitDie = _OnBattleUnitDie;
                callBattleUnitDieEnd = _OnBattleUnitDieEnd;
                callBattleUnitAddEffectStart = _OnBattleUnitAddEffectStart;
                callBattleUnitAddEffect = _OnBattleUnitAddEffect;
                callBattleUnitAddHP = _OnBattleUnitAddHP;
                callBattleUnitUpdateProperty = _OnBattleUnitUpdateProperty;
                callBattleSetUnitType = _OnBattleSetUnitType;
                callBattleStart = _OnBattleStart;
                callBattleEnd = _OnBattleEnd;
                callBattleEndFront = _OnBattleEndFront;
                callBattleEndHandler = _OnBattleEndHandler;
                callBattleEscapeFailed = _OnBattleEscapeFailed;
                callBattleExit = _OnBattleExit;
                callWorldRunStart = _OnWorldRunStart;
                callWorldRunEnd = _OnWorldRunEnd;
                #endregion

                //register event
                #region Timer
                timerUpdate10ms = RegTimer(callTimeUpdate10ms, 0.011f);
                timerUpdate100ms = RegTimer(callTimeUpdate100ms, 0.101f);
                timerUpdate200ms = RegTimer(callTimeUpdate200ms, 0.201f);
                timerUpdate500ms = RegTimer(callTimeUpdate500ms, 0.501f);
                timerUpdate1000ms = RegTimer(callTimeUpdate1000ms, 1.001f);
                #endregion

                #region EMapType
                eventPlayerOpenTreeVault1 = RegEvent(EMapType.PlayerOpenTownBuild((int)MapBuildSubType.TownStorage), callPlayerOpenTreeVault);
                eventPlayerOpenTreeVault2 = RegEvent(EMapType.PlayerOpenTownBuild((int)MapBuildSubType.SchoolStorage), callPlayerOpenTreeVault);
                eventPlayerEquipCloth = RegEvent(EMapType.PlayerEquipCloth, callPlayerEquipCloth);
                eventPlayerInMonstArea = RegEvent(EMapType.PlayerInMonstArea, callPlayerInMonstArea);
                eventPlayerRoleEscapeInMap = RegEvent(EMapType.PlayerRoleEscapeInMap, callPlayerRoleEscapeInMap);
                eventPlayerRoleUpGradeBig = RegEvent(EMapType.PlayerRoleUpGradeBig, callPlayerRoleUpGradeBig);
                eventUpGradeAndCloseFateFeatureUI = RegEvent(EMapType.UpGradeAndCloseFateFeatureUI, callUpGradeAndCloseFateFeatureUI);
                eventUseHobbyProps = RegEvent(EMapType.UseHobbyProps, callUseHobbyProps);
                //eventFortuitousTrigger = RegEvent(EMapType.FortuitousTrigger, callFortuitousTrigger);
                #endregion

                #region EGameType
                //eventTownAuctionStart1 = RegEvent(EGameType.TownAuctionStart(1), callTownAuctionStart);
                //eventTownAuctionStart2 = RegEvent(EGameType.TownAuctionStart(2), callTownAuctionStart);
                //eventTownAuctionStart3 = RegEvent(EGameType.TownAuctionStart(3), callTownAuctionStart);
                //eventTownAuctionStart4 = RegEvent(EGameType.TownAuctionStart(4), callTownAuctionStart);
                //eventTownAuctionStart5 = RegEvent(EGameType.TownAuctionStart(5), callTownAuctionStart);
                //eventTownAuctionStart6 = RegEvent(EGameType.TownAuctionStart(6), callTownAuctionStart);
                //eventTownAuctionStart7 = RegEvent(EGameType.TownAuctionStart(7), callTownAuctionStart);
                //eventTownAuctionStart8 = RegEvent(EGameType.TownAuctionStart(8), callTownAuctionStart);
                //eventTownAuctionStart9 = RegEvent(EGameType.TownAuctionStart(9), callTownAuctionStart);
                //eventTownAuctionStart10 = RegEvent(EGameType.TownAuctionStart(10), callTownAuctionStart);
                eventOpenUIStart = RegEvent(EGameType.OpenUIStart, callOpenUIStart);
                eventOpenUIEnd = RegEvent(EGameType.OpenUIEnd, callOpenUIEnd);
                eventCloseUIStart = RegEvent(EGameType.CloseUIStart, callCloseUIStart);
                eventCloseUIEnd = RegEvent(EGameType.CloseUIEnd, callCloseUIEnd);
                eventInitWorld = RegEvent(EGameType.InitCreateGameWorld, callInitWorld);
                eventLoadSceneStart = RegEvent(EGameType.LoadSceneStart, callLoadSceneStart);
                eventLoadScene = RegEvent(EGameType.LoadScene, callLoadScene);
                eventIntoWorld = RegEvent(EGameType.IntoWorld, callIntoWorld);
                eventSave = RegEvent(EGameType.SaveData, callSave);
                eventOpenDrama = RegEvent(EGameType.OpenDrama, callOpenDrama);
                eventOpenNPCInfoUI = RegEvent(EGameType.OpenNPCInfoUI, callOpenNPCInfoUI);
                eventTaskAdd = RegEvent(EGameType.TaskAdd, callTaskAdd);
                eventTaskComplete = RegEvent(EGameType.TaskComplete, callTaskComplete);
                eventTaskFail = RegEvent(EGameType.TaskFail, callTaskFail);
                eventTaskGive = RegEvent(EGameType.TaskGive, callTaskGive);
                eventTaskOverl = RegEvent(EGameType.TaskOverl, callTaskOverl);
                eventUnitSetGrade = RegEvent(EGameType.UnitSetGrade, callUnitSetGrade);
                eventUnitSetHeartState = RegEvent(EGameType.UnitSetHeartState, callUnitSetHeartState);
                eventWorldRunStart = RegEvent(EGameType.WorldRunStart, callWorldRunStart);
                eventWorldRunEnd = RegEvent(EGameType.WorldRunEnd, callWorldRunEnd);
                #endregion

                #region EBattleType
                eventBattleUnitInit = RegEvent(EBattleType.UnitInit, callBattleUnitInit);
                eventBattleUnitHit = RegEvent(EBattleType.UnitHit, callBattleUnitHit);
                eventBattleUnitHitDynIntHandler = RegEvent(EBattleType.UnitHitDynIntHandler, callBattleUnitHitDynIntHandler);
                eventBattleUnitShieldHitDynIntHandler = RegEvent(EBattleType.UnitShieldHitDynIntHandler, callBattleUnitShieldHitDynIntHandler);
                eventBattleUnitUseProp = RegEvent(EBattleType.UnitUseProp, callBattleUnitUseProp);
                eventBattleUnitUseSkill = RegEvent(EBattleType.UnitUseSkill, callBattleUnitUseSkill);
                eventBattleUnitUseStep = RegEvent(EBattleType.UnitUseStep, callBattleUnitUseStep);
                eventBattleUnitDie = RegEvent(EBattleType.UnitDie, callBattleUnitDie);
                eventBattleUnitDieEnd = RegEvent(EBattleType.UnitDieEnd, callBattleUnitDieEnd);
                eventBattleUnitAddEffectStart = RegEvent(EBattleType.UnitAddEffectStart, callBattleUnitAddEffectStart);
                eventBattleUnitAddEffect = RegEvent(EBattleType.UnitAddEffect, callBattleUnitAddEffect);
                eventBattleUnitAddHP = RegEvent(EBattleType.UnitAddHP, callBattleUnitAddHP);
                eventBattleUnitUpdateProperty = RegEvent(EBattleType.UnitUpdateProperty, callBattleUnitUpdateProperty);
                eventBattleSetUnitType = RegEvent(EBattleType.SetUnitType, callBattleSetUnitType);
                eventBattleStart = RegEvent(EBattleType.BattleStart, callBattleStart);
                eventBattleEnd = RegEvent(EBattleType.BattleEnd, callBattleEnd);
                eventBattleEndFront = RegEvent(EBattleType.BattleEndFront, callBattleEndFront);
                eventBattleEndHandler = RegEvent(EBattleType.BattleEndHandler, callBattleEndHandler);
                eventBattleEscapeFailed = RegEvent(EBattleType.BattleEscapeFailed, callBattleEscapeFailed);
                eventBattleExit = RegEvent(EBattleType.BattleExit, callBattleExit);
                #endregion

                #region MonoEvents
                if (!monoUpdaterRegistered)
                {
                    ClassInjector.RegisterTypeInIl2Cpp<MonoUpdater>();
                    monoUpdaterRegistered = true;
                }
                monoUpdater = g.root.AddComponent<MonoUpdater>();
                // a month of the mods spread over frames (SliceNextMonth) goes on first, then OnMonoUpdate
                monoUpdater.UpdateFunc = () => { StepMonthFrame(); OnMonoUpdate(); };
                #endregion

                //debug
                //foreach (var e in g.timer.allTime)
                //{
                //    DebugHelper.WriteLine($"Timer({e.GetHashCode()}), loop={e.loop}, time={e.time}, stop={e.isStop}");
                //}
                //foreach (var e in g.events.allEvents)
                //{
                //    DebugHelper.WriteLine($"Id: {e.Key}");
                //    foreach (var ev in e.Value)
                //    {
                //        DebugHelper.WriteLine($"Call1({ev.call1?.GetHashCode()}), Call2({ev.call2?.GetHashCode()}), off={ev.isOff}");
                //    }
                //}
                //DebugHelper.Save();
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine(ex);
                throw;
            }
        }

        /// <summary>
        /// Unloads the mod: calls OnUnload and unregisters every timer and event.
        /// </summary>
        public void Destroy()
        {
            try
            {
                DebugHelper.WriteLine("Unload mod.");

                CallEvents("OnUnload");

                loadModFlg = true;
                loadSttFlg = true;

                //unregister event
                #region Timer
                UnregTimer(timerUpdate10ms);
                UnregTimer(timerUpdate100ms);
                UnregTimer(timerUpdate200ms);
                UnregTimer(timerUpdate500ms);
                UnregTimer(timerUpdate1000ms);
                #endregion

                #region EMapType
                UnregEvent(eventPlayerOpenTreeVault1);
                UnregEvent(eventPlayerOpenTreeVault2);
                UnregEvent(eventPlayerEquipCloth);
                UnregEvent(eventPlayerInMonstArea);
                UnregEvent(eventPlayerRoleEscapeInMap);
                UnregEvent(eventPlayerRoleUpGradeBig);
                UnregEvent(eventUpGradeAndCloseFateFeatureUI);
                UnregEvent(eventUseHobbyProps);
                //UnregEvent(eventFortuitousTrigger);
                #endregion

                #region EGameType
                //UnregEvent(eventTownAuctionStart1);
                //UnregEvent(eventTownAuctionStart2);
                //UnregEvent(eventTownAuctionStart3);
                //UnregEvent(eventTownAuctionStart4);
                //UnregEvent(eventTownAuctionStart5);
                //UnregEvent(eventTownAuctionStart6);
                //UnregEvent(eventTownAuctionStart7);
                //UnregEvent(eventTownAuctionStart8);
                //UnregEvent(eventTownAuctionStart9);
                //UnregEvent(eventTownAuctionStart10);
                UnregEvent(eventOpenUIStart);
                UnregEvent(eventOpenUIEnd);
                UnregEvent(eventCloseUIStart);
                UnregEvent(eventCloseUIEnd);
                UnregEvent(eventInitWorld);
                UnregEvent(eventLoadSceneStart);
                UnregEvent(eventLoadScene);
                UnregEvent(eventIntoWorld);
                UnregEvent(eventSave);
                UnregEvent(eventOpenDrama);
                UnregEvent(eventOpenNPCInfoUI);
                UnregEvent(eventTaskAdd);
                UnregEvent(eventTaskComplete);
                UnregEvent(eventTaskFail);
                UnregEvent(eventTaskGive);
                UnregEvent(eventTaskOverl);
                UnregEvent(eventUnitSetGrade);
                UnregEvent(eventUnitSetHeartState);
                UnregEvent(eventWorldRunStart);
                UnregEvent(eventWorldRunEnd);
                #endregion

                #region EBattleType
                UnregEvent(eventBattleUnitInit);
                UnregEvent(eventBattleUnitHit);
                UnregEvent(eventBattleUnitHitDynIntHandler);
                UnregEvent(eventBattleUnitShieldHitDynIntHandler);
                UnregEvent(eventBattleUnitUseProp);
                UnregEvent(eventBattleUnitUseSkill);
                UnregEvent(eventBattleUnitUseStep);
                UnregEvent(eventBattleUnitDie);
                UnregEvent(eventBattleUnitDieEnd);
                UnregEvent(eventBattleUnitAddEffectStart);
                UnregEvent(eventBattleUnitAddEffect);
                UnregEvent(eventBattleUnitAddHP);
                UnregEvent(eventBattleUnitUpdateProperty);
                UnregEvent(eventBattleSetUnitType);
                UnregEvent(eventBattleStart);
                UnregEvent(eventBattleEnd);
                UnregEvent(eventBattleEndFront);
                UnregEvent(eventBattleEndHandler);
                UnregEvent(eventBattleEscapeFailed);
                UnregEvent(eventBattleExit);
                #endregion

                #region MonoEvents
                ReleaseMonoUpdater();
                #endregion
            }
            catch (Exception ex)
            {
                // never out to the game: it would stop unloading the mods and load them again over this instance (the
                // configs and texts of the mods not loaded, every event registered twice)
                DebugHelper.WriteLine(ex);
            }
        }

        /// <summary>
        /// Stops the updater of this load. A save reloaded from the menu of the game: the game has destroyed its object
        /// already, and every use of it then throws, even comparing it with null ("Object was garbage collected in IL2CPP domain").
        /// </summary>
        private void ReleaseMonoUpdater()
        {
            var updater = monoUpdater;
            monoUpdater = null;
            if (ReferenceEquals(updater, null))
                return;
            try
            {
                updater.UpdateFunc = null;
                UnityEngine.Object.Destroy(updater);
            }
            catch (Exception ex) { DebugHelper.WriteLine($"MonoUpdater already destroyed by the game: {ex.Message}"); }
        }

        /// <summary>Runs one part of a sequence: its error is logged, the parts after it still run.</summary>
        private static void Guard(string what, Action act)
        {
            try { act(); }
            catch (Exception ex) { DebugHelper.WriteLine(new Exception($"【Error】{what}", ex)); }
        }

        /// <summary>
        /// Registers a looping game timer and returns it.
        /// </summary>
        private TimerMgr.CoroutineTime RegTimer(Action action, float period)
        {
            g.timer.Time(action, period, true);
            return g.timer.allTime.ToArray().Last();
        }

        /// <summary>
        /// Registers a game event listener and returns its entry.
        /// </summary>
        private EventsMgr.EventsData RegEvent(string id,  Action<ETypeData> action)
        {
            g.events.On(id, action, 0, true);
            return g.events.allEvents[id].ToArray().Last();
        }

        /// <summary>
        /// Stops and removes a timer.
        /// </summary>
        private void UnregTimer(TimerMgr.CoroutineTime timer)
        {
            if (timer == null)
                return;
            // one that cannot be removed does not leave the others registered
            try
            {
                timer.Stop();
                g.timer.allTime.Remove(timer);
            }
            catch (Exception ex) { DebugHelper.WriteLine(ex); }
        }

        /// <summary>
        /// Disables and removes an event listener.
        /// </summary>
        private void UnregEvent(EventsMgr.EventsData eItem)
        {
            if (eItem == null)
                return;
            try
            {
                eItem.isOff = true;
                foreach (var e in g.events.allEvents)
                {
                    if (e.Value.Contains(eItem))
                        e.Value.Remove(eItem);
                }
            }
            catch (Exception ex) { DebugHelper.WriteLine(ex); }
        }

        /// <summary>
        /// Invokes a ModMaster method by name via reflection, casting the Il2Cpp event data to T; logs duration and errors.
        /// </summary>
        private readonly System.Collections.Generic.Dictionary<string, (MethodInfo method, int paramCount, string trace)> callEventsMethods =
            new System.Collections.Generic.Dictionary<string, (MethodInfo method, int paramCount, string trace)>();

        private void CallEvents(string methodName)
        {
            CallEvents<Il2CppObjectBase>(methodName, null);
        }

        /// <summary>
        /// Invokes a ModMaster method by name via reflection, casting the Il2Cpp event data to T; logs duration and errors.
        /// </summary>
        private void CallEvents<T>(string methodName, Il2CppObjectBase e) where T : Il2CppObjectBase
        {
            try
            {
                var fine = ModLibConfigs.DebugMode >= Enum.DebugModeEnum.Fine;
                if (fine)
                    DebugHelper.WriteLine($"【Start】CallEvents<{typeof(T).Name}>({methodName})");
                var timeStart = fine ? Stopwatch.GetTimestamp() : 0L;
                // found once per name (the timers call this every 10 ms)
                if (!callEventsMethods.TryGetValue(methodName, out var m))
                {
                    var mi = this.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                    callEventsMethods[methodName] = m = (mi, mi.GetParameters().Length, $"game:{methodName}");
                }
                var trace = Helper.EventTraceHelper.Enter(m.trace);
                var profiled = Helper.ProfileHelper.Now();
                try
                {
                    if (m.paramCount == 0)
                    {
                        m.method.Invoke(this, null);
                    }
                    else
                    {
                        m.method.Invoke(this, new object[] { e?.TryCast<T>()/* ?? e*/ });
                    }
                }
                finally { Helper.EventTraceHelper.Exit(trace); Helper.ProfileHelper.Add(m.trace, profiled); }
                if (ModLibConfigs.DebugMode >= Enum.DebugModeEnum.Finest)
                {
                    var processTime = TimeSpan.FromSeconds((double)(Stopwatch.GetTimestamp() - timeStart) / Stopwatch.Frequency);
                    DebugHelper.WriteLine($"【{processTime.ToString(@"ss\.ff")}】CallEvents<{typeof(T).Name}>({methodName})");
                }
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine(new Exception($"【Error】CallEvents<{typeof(T).Name}>({methodName})", ex));
            }
        }

        /// <summary>
        /// Shows the reason of a known error (KnownErrorHelper: what is wrong and what to do) instead of the stack trace,
        /// in the small text dialog (TextInfo); the stack stays in the log, whose path ends the text.
        /// </summary>
        public static void ShowKnownError(string reason, string log)
        {
            // after the window of its type open now (another mod's notice, the error reports consent): never over it
            UICustom2.WhenFree(() =>
            {
                var ui = g.ui.OpenUISafe<UITextInfo>(UIType.TextInfo);
                ui.InitData(KnownErrorHelper.GetTitle(), $"{reason}\n\n{KnownErrorHelper.GetDetailsNote(log)}");
            });
        }

        /// <summary>
        /// Shows an exception in a long text dialog with a button opening the log.
        /// notice: note in red at the bottom of the dialog, centered above the buttons (error report sent or not, as the
        /// note of the S&amp;M configs), none when empty.
        /// </summary>
        public static void ShowException(Exception ex, string log, string notice = null)
        {
            // after the window of its type open now (another mod's window, the error reports consent): never over it
            UICustom1.WhenFree(() => OpenException(ex, log, notice));
        }

        private static void OpenException(Exception ex, string log, string notice)
        {
            var ui = g.ui.OpenUISafe<UITextInfoLong>(UIType.TextInfoLong);
            ui.InitData(GameTool.LS("libtxt999990017"), ex.GetAllInnnerExceptionStr(), GameTool.LS("libtxt999990018"), ActionHelper.TracedIl2Action(() => Process.Start("notepad.exe", log)), true);
            ui.ptextInfo.fontSize = 14;

            if (!string.IsNullOrEmpty(notice))
            {
                try
                {
                    var cover = new UICoverTextInfoLong(ui);
                    //last row, half a row up: the buttons of this dialog are lower than the ones of the S&M configs
                    cover.AddText(cover.Columns[cover.MidCol], cover.Rows[cover.LastRow] + UIHelper.GetUIDeltaY() / 2, notice).Format(Color.red, 17);
                }
                catch (Exception e)
                {
                    //never an error from the error dialog itself (it would show the dialog again): the note goes in the text
                    ui.ptextInfo.text = $"{notice}\n\n{ui.ptextInfo.text}";
                    MelonLoader.MelonLogger.Warning($"exception dialog note: {e.Message}");
                }
            }
        }

        /// <summary>
        /// Loads all Global cachable objects (ModChilds and Global events).
        /// </summary>
        public static void AddGlobalCaches()
        {
            //load
            CacheHelper.LoadGlobalCaches();
            //log
            DebugHelper.Save();
        }

        /// <summary>
        /// Loads Local cachable objects of the save, removes title-screen-only objects and sorts by order.
        /// </summary>
        public static void AddGameCaches()
        {
            //load
            CacheHelper.LoadGameCaches();
            //remove unuse cache
            CacheHelper.RemoveUnuseGlobalCaches();
            //order
            CacheHelper.Order();
            //log
            DebugHelper.Save();
        }

        /// <summary>
        /// Rebuilds the shared ParameterStore (units, buildings, towns, schools) and resets ModChild overrides.
        /// </summary>
        public void RefreshParameterStore()
        {
            ResetModChildParameterStore();
            // the DynInt wrappers of the month before are let go (GetDynProperty makes them again when asked)
            Enum.UnitDynPropertyEnum.ClearCache();
            ParameterStore = ParameterStore.CreateModMasterParameterStore();
        }

        /// <summary>
        /// Clears the ParameterStore override of every ModChild.
        /// </summary>
        public void ResetModChildParameterStore()
        {
            foreach (var e in EventHelper.GetModChilds())
            {
                e.SetParameterStore(null);
            }
        }

        /// <summary>
        /// Sets the ModLib configs (mod_configs.json).
        /// </summary>
        public void SetModMasterConfigs(ModConfigs mc)
        {
            ModLibConfigs = mc;
        }

        /// <summary>
        /// Runs the static constructors of all EnumObject types in an assembly so their instances exist.
        /// </summary>
        public static void LoadEnumObj(Assembly ass)
        {
            if (ass == null)
                return;
            var enumTypes = ass.GetLoadableTypes().Where(x => x.IsClass && x.IsSubclassOf(typeof(EnumObject))).OrderBy(x => x.FullName).ToList();
            foreach (var t in enumTypes)
            {
                RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                DebugHelper.WriteLine($"Load EObj: {t.FullName}");
            }
        }
    }
}