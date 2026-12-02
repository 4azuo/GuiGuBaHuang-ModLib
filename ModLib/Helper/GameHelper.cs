using EGameTypeData;
using ModLib.Attributes;
using System;
using System.Linq;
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

        /// <summary>
        /// Result-aware save queue (lazy). Overlapping <see cref="SaveGame()"/> calls coalesce; completion
        /// callbacks are attached to the request that owns them (in-flight vs follow-up).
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
                                EventHelper.CallGameEvent<SaveData>(EGameType.SaveData);
                                g.data.SaveData(ActionHelper.TracedIl2Action<bool>(b => onDone?.Invoke(b)));
                            },
                            scheduleIdlePulse: act =>
                            {
                                var delay = ModLib.Mod.ModDelayEvent.Instance;
                                if (delay != null)
                                    delay.DelayEvent(delay, act, 300);
                                else
                                    act?.Invoke();
                            },
                            log: msg => DebugHelper.WriteLine(msg));
                    }
                    return _saves;
                }
            }
        }

        /// <summary>True while a coordinator save or native <see cref="DataMgr.isSaveData"/> is active, or a follow-up is queued.</summary>
        public static bool IsSaveInProgress => Saves.IsBusy;

        /// <summary>Epoch of coordinator-owned saves (increments when a save starts). Use with <see cref="ObserveSaveSince"/>.</summary>
        public static int SaveEpoch => Saves.Epoch;

        /// <summary>Result of the last completed coordinator save; null if none yet.</summary>
        public static bool? LastSaveSucceeded => Saves.LastSucceeded;

        /// <summary>
        /// Saves the current game progress. Backward-compatible: ignores the native success flag.
        /// Prefer <see cref="SaveGame(Action{bool})"/> when the caller must stop on failure.
        /// </summary>
        public static void SaveGame() => SaveGame(null);

        /// <summary>
        /// Saves the current game progress and invokes <paramref name="onComplete"/> with the native success flag
        /// for this request (or for the coalesced follow-up if a save was already running).
        /// A second <c>g.data.SaveData</c> while one is writing fails (FileNotFoundException on CacheDataTemp) and
        /// hangs the game: overlapping calls wait and share one follow-up save.
        /// </summary>
        public static void SaveGame(Action<bool> onComplete) => Saves.RequestSave(onComplete);

        /// <summary>
        /// Invokes <paramref name="onResult"/> when saves are idle. If <paramref name="requireSave"/>, a coordinator
        /// save started after <paramref name="epochBefore"/> must have succeeded; a failed save since then yields false.
        /// </summary>
        public static void ObserveSaveSince(int epochBefore, bool requireSave, Action<bool> onResult) =>
            Saves.ObserveSaveSince(epochBefore, requireSave, onResult);

        /// <summary>Runs <paramref name="act"/> when no save is in progress (does not require success).</summary>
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