using EGameTypeData;
using ModLib.Attributes;
using System;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// Helper for game state queries and operations.
    /// Provides utilities for checking game state, saving, and accessing game data.
    /// </summary>
    [ActionCat("Game")]
    public static class GameHelper
    {
        private static readonly object SavesGate = new object();
        private static SaveRequestCoordinator _saves;
        private static readonly System.Diagnostics.Stopwatch SaveClock = System.Diagnostics.Stopwatch.StartNew();
        private static long _gameSession;
        private static bool _inModLibSaveCall;

        /// <summary>
        /// True while the g.data.SaveData of a ModLib save runs (main thread): ModLib raised the SaveData event just before,
        /// so the one the game raises inside its SaveData does not run OnSave again (ModMaster._OnSave).
        /// </summary>
        public static bool IsModLibSaveCall => _inModLibSaveCall;

        /// <summary>Increments each time a game is loaded (or created): the saves and their callbacks belong to one game.</summary>
        public static long GameSession => Interlocked.Read(ref _gameSession);

        /// <summary>A game is being loaded (ModMaster.OnLoadGameBefore): queued saves and waiting callbacks of the previous game are dropped.</summary>
        public static void NoteGameLoading() => Interlocked.Increment(ref _gameSession);

        /// <summary>
        /// Result-aware save queue (lazy): one save of the game at a time, overlapping <see cref="SaveGame()"/> calls share
        /// one follow-up, callbacks get the result of the save that owns them. Driven by <see cref="TickSaves"/>
        /// (ModDelayEvent, main thread). A failed save asks <see cref="SaveDiagnosticsHelper"/> for the path of the bad data.
        /// </summary>
        public static SaveRequestCoordinator Saves
        {
            get
            {
                lock (SavesGate)
                {
                    if (_saves == null)
                    {
                        _saves = new SaveRequestCoordinator(
                            isNativeSaving: () => DataMgr.isSaveData,
                            startNativeSave: onDone =>
                            {
                                // the mods save first (OnSave: a month spread over frames finished, caches), then the game;
                                // the SaveData event the game raises again inside its SaveData is not run a second time
                                EventHelper.CallGameEvent<SaveData>(EGameType.SaveData);
                                _inModLibSaveCall = true;
                                try { g.data.SaveData(ActionHelper.TracedIl2Action<bool>(b => { if (!SaveDiagnosticsHelper.IsPatched) SaveDiagnosticsHelper.NoteSaveResult(b); onDone?.Invoke(b); })); }
                                finally { _inModLibSaveCall = false; }
                            },
                            nowMs: () => SaveClock.ElapsedMilliseconds,
                            log: msg => DebugHelper.WriteLine(msg),
                            session: () => Interlocked.Read(ref _gameSession),
                            canStartFollowUp: IsInGame);
                    }
                    return _saves;
                }
            }
        }

        /// <summary>Main thread, every 10 ms (ModDelayEvent): results of the saves, follow-ups, observers, diagnostics.</summary>
        public static void TickSaves()
        {
            SaveRequestCoordinator saves;
            lock (SavesGate) saves = _saves;
            saves?.Tick();
            SaveDiagnosticsHelper.Patch();
            SaveDiagnosticsHelper.Tick();
            RewardLuckHelper.Patch();
            EquipRepairHelper.Patch();
            GameErrorHelper.Hook();
        }

        /// <summary>A save of ModLib is running or queued, or the game is saving (<see cref="DataMgr.isSaveData"/>).</summary>
        public static bool IsSaveInProgress => Saves.IsBusy;

        /// <summary>Epoch of the saves of ModLib (increments when one starts). Use with <see cref="ObserveSaveSince"/>.</summary>
        public static int SaveEpoch => Saves.Epoch;

        /// <summary>Result of the last save of ModLib (a timeout is a failure); null if none yet.</summary>
        public static bool? LastSaveSucceeded => Saves.LastSucceeded;

        /// <summary>
        /// Saves the current game progress (the result is ignored; <see cref="SaveGame(Action{bool})"/> to know it).
        /// </summary>
        public static void SaveGame() => SaveGame(null);

        /// <summary>
        /// Saves the current game progress; <paramref name="onComplete"/> gets the result of this save, or of the shared
        /// follow-up save when one was already running (a second g.data.SaveData while one is writing fails with a
        /// FileNotFoundException on CacheDataTemp and hangs the game). Called back on the main thread.
        /// </summary>
        public static void SaveGame(Action<bool> onComplete)
        {
            SaveDiagnosticsHelper.Patch();
            Saves.RequestSave(onComplete);
        }

        /// <summary>
        /// <paramref name="onResult"/> runs (main thread) once no save is running or queued: true when every save of ModLib
        /// started after <paramref name="epochBefore"/> succeeded and, with <paramref name="requireSave"/>, at least one did.
        /// </summary>
        public static void ObserveSaveSince(int epochBefore, bool requireSave, Action<bool> onResult) =>
            Saves.ObserveSaveSince(epochBefore, requireSave, onResult);

        /// <summary>Runs <paramref name="act"/> (main thread) once no save is running or queued (success not required).</summary>
        public static void WhenSaveIdle(Action act) => Saves.WhenIdle(act);

        /// <summary>Cancels a queued follow-up save (not an in-flight native write).</summary>
        public static void CancelPendingSave(bool invokeCallbacksAsFailure = true) =>
            Saves.CancelFollowUp(invokeCallbacksAsFailure);

        /// <summary>
        /// Gets the current game difficulty level.
        /// </summary>
        /// <returns>The game difficulty level</returns>
        public static GameLevelType GetGameLevel()
        {
            return g.data.dataWorld.data.gameLevel;
        }

        /// <summary>
        /// Gets a code representing the current in-game date (YYYYMMDD format).
        /// </summary>
        /// <returns>Date code string</returns>
        public static string GetDayCode()
        {
            return $"{(g.world?.run?.roundMonth / 12) + 1:0000}{(g.world?.run?.roundMonth % 12) + 1:00}{g.world?.run?.roundDay + 1:00}";
        }

        /// <summary>
        /// Checks if a mask screen overlay is currently displayed.
        /// </summary>
        /// <returns>True if mask screen is active</returns>
        public static bool IsMaskScreen()
        {
            return g.ui.HasUI(UIType.Mask) || g.ui.HasUI(UIType.MaskNotClick);
        }

        /// <summary>
        /// Checks if any loading screen is currently displayed.
        /// </summary>
        /// <returns>True if loading screen is active</returns>
        public static bool IsLoadingScreenOrMask() => IsLoadingScreen() || IsMaskScreen();

        /// <summary>
        /// The world map is up and quiet (2.4.0): in a game, no battle, the map shown, no loading / mask screen, no drama
        /// open or about to open (DramaHelper). A drama of a mod opened then is seen (one opened under the loading window
        /// of a battle's end was lost: Taoist's coma, autotest TB-10). <paramref name="busy"/>: what else the mod waits for.
        /// </summary>
        public static bool IsMapIdle(Func<bool> busy = null)
        {
            try
            {
                return IsInGame() && !IsInBattlle() && g.ui.HasUI(UIType.MapMain) && !IsLoadingScreen() && !IsMaskScreen()
                    && DramaHelper.GetOpenDrama() == null && !(busy?.Invoke() ?? false);
            }
            catch { return false; }
        }

        public static bool IsLoadingScreen()
        {
            return g.ui.HasUI(UIType.Loading) ||
                g.ui.HasUI(UIType.LoadingBar) ||
                g.ui.HasUI(UIType.LoadingBig) ||
                g.ui.HasUI(UIType.LoadingBigCacheFix) ||
                g.ui.HasUI(UIType.LoadingCreateGame);
        }

        /// <summary>
        /// Checks if the mod menu screen is currently displayed.
        /// </summary>
        /// <returns>True if mod menu is active</returns>
        public static bool IsModScreen()
        {
            return g.ui.HasUI(UIType.ModMain);
        }

        /// <summary>
        /// Checks if the login screen is currently displayed.
        /// </summary>
        /// <returns>True if login screen is active</returns>
        public static bool IsLoginScreen()
        {
            return g.ui.HasUI(UIType.Login);
        }

        /// <summary>
        /// Checks if the player is in an active game (world loaded with valid player).
        /// </summary>
        /// <returns>True if in game</returns>
        public static bool IsInGame()
        {
            return (g.world?.isIntoWorld).Is(true) == 1 && g.world?.playerUnit?.GetUnitId() != null;
        }

        /// <summary>
        /// Checks if the player is currently in battle.
        /// </summary>
        /// <returns>True if in battle</returns>
        public static bool IsInBattlle()
        {
            return IsInGame() && (g.world?.battle?.isBattle).Is(true) == 1;
        }

        /// <summary>
        /// Checks if the game world is currently running (not paused).
        /// </summary>
        /// <returns>True if world is running</returns>
        public static bool IsWorldRunning()
        {
            return IsInGame() && (g.world?.run?.isRunning).Is(true) == 1;
        }

        /// <summary>
        /// Gets the current in-game year.
        /// </summary>
        /// <returns>Current year</returns>
        public static int GetGameYear()
        {
            return (g.world.run.roundMonth / 12) + 1;
        }

        /// <summary>
        /// Gets the current in-game month (1-12).
        /// </summary>
        /// <returns>Current month</returns>
        public static int GetGameMonth()
        {
            return (g.world.run.roundMonth % 12) + 1;
        }

        /// <summary>
        /// Gets the current in-game day.
        /// </summary>
        /// <returns>Current day</returns>
        public static int GetGameDay()
        {
            return g.world.run.roundDay + 1;
        }

        /// <summary>
        /// Gets the current in-game time as an integer (YYYYMMDD format).
        /// </summary>
        /// <returns>Time integer</returns>
        public static int GetGameTime()
        {
            return GetGameDay() + GetGameMonth() * 100 + GetGameYear() * 10000;
        }

        /// <summary>
        /// Gets the total number of months elapsed in the game.
        /// </summary>
        /// <returns>Total months</returns>
        public static int GetGameTotalMonth()
        {
            return g.world.run.roundMonth;
        }

        /// <summary>
        /// Gets the player's main storage building.
        /// </summary>
        /// <returns>The storage building, or null if not found</returns>
        public static MapBuildTownStorage GetStorage()
        {
            var storageTown = g.world.build.GetBuilds(MapTerrainType.Town).ToArray().FirstOrDefault(x => x.gridData.areaBaseID == 1);
            return storageTown?.GetBuildSub<MapBuildTownStorage>();
        }

        /// <summary>
        /// Gets all items stored in the player's main storage.
        /// </summary>
        /// <returns>List of stored items</returns>
        public static Il2CppSystem.Collections.Generic.List<DataProps.PropsData> GetStorageItems()
        {
            var storageTown = g.world.build.GetBuilds(MapTerrainType.Town).ToArray().FirstOrDefault(x => x.gridData.areaBaseID == 1);
            return storageTown?.GetBuildSub<MapBuildTownStorage>().data.propData.allProps;
        }

        /// <summary>
        /// Sets the game speed multiplier.
        /// </summary>
        /// <param name="multiplier">Speed multiplier (0 = paused, 1 = normal, >1 = faster)</param>
        public static void SpeedGame(float multiplier)
        {
            Time.timeScale = multiplier;
        }

        private static float oldSpeed = 1;
        
        /// <summary>
        /// Pauses the game by setting time scale to 0.
        /// Saves the current speed for restoring later.
        /// </summary>
        public static void PauseGame()
        {
            oldSpeed = Time.timeScale;
            SpeedGame(0);
        }

        /// <summary>
        /// Resumes the game by restoring the previous speed.
        /// </summary>
        public static void UnPauseGame()
        {
            SpeedGame(oldSpeed);
        }

        private static float? _volumeBeforeMute;

        /// <summary>True when the game is muted (Unity's master volume at 0).</summary>
        public static bool IsMuted => AudioListener.volume == 0f;

        /// <summary>
        /// Mutes the game: Unity's master volume (AudioListener.volume, global, kept across scenes) at 0; the volume
        /// before is kept for <see cref="Unmute"/>. Not saved: the game's own sound settings are unchanged, and the next
        /// start has the sound back. Calling it again while muted does nothing.
        /// </summary>
        public static void Mute()
        {
            var v = AudioListener.volume;
            if (v == 0f) return;
            _volumeBeforeMute = v;
            AudioListener.volume = 0f;
        }

        /// <summary>The volume of before <see cref="Mute"/> back (1 when unknown).</summary>
        public static void Unmute()
        {
            AudioListener.volume = _volumeBeforeMute ?? 1f;
            _volumeBeforeMute = null;
        }

        /// <summary>
        /// Toggles between paused and running states.
        /// </summary>
        public static void ChangeGameSpeed()
        {
            if (Time.timeScale == 0)
            {
                UnPauseGame();
            }
            else
            {
                oldSpeed = Time.timeScale;
                SpeedGame(0);
            }
        }
    }
}