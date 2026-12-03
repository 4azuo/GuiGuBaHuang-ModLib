using System;
using System.Collections.Generic;
using System.Threading;

namespace ModLib.Helper
{
    /// <summary>
    /// "Fail to save the game": the game writes every data block (g.data.*) to JSON and one of them cannot be written
    /// (e.g. InvalidCastException Int32 -> String: a value of another type in a list of strings), but its log never says
    /// which. When a save of the game fails (any save: ModLib's and the player's, DataMgr.SaveData patched once), the blocks
    /// are written again on the main thread, after the save, and the JSON path of the bad value goes to the ModLib log
    /// ("SaveDiagnostics: ..."), e.g. "buildSchool: allBuild.xxx.npcIn[3]". Only the path and the error are logged, never
    /// the data (written to TextWriter.Null). The probe stops the game for a moment (about 1 s on a save of year 5): at most
    /// one every <see cref="MinProbeIntervalMs"/>; a save failing again meanwhile logs the failures of the last probe.
    /// </summary>
    public static class SaveDiagnosticsHelper
    {
        /// <summary>A data block that cannot be written: its name, the JSON path where it fails, the error.</summary>
        public class Failure
        {
            public string Block { get; set; }
            public string Path { get; set; }
            public string Error { get; set; }
            public override string ToString() => $"{Block}: path '{Path}': {Error}";
        }

        /// <summary>Minimum time between two probes asked by failed saves (ms).</summary>
        public static int MinProbeIntervalMs { get; set; } = 5 * 60 * 1000;

        /// <summary>The failures found by the last probe (empty: every block can be written).</summary>
        public static List<Failure> LastFailures { get; private set; } = new List<Failure>();

        /// <summary>Probes run since the game started (asked by failed saves or called directly).</summary>
        public static int ProbeCount { get; private set; }

        /// <summary>Probes asked by failed saves but skipped (a probe ran less than MinProbeIntervalMs before).</summary>
        public static int SkippedProbeCount { get; private set; }

        /// <summary>Duration of the last probe (ms).</summary>
        public static long LastProbeMs { get; private set; }

        /// <summary>Results of saves of the game seen (each save of the game: ModLib's, the player's, the game's own).</summary>
        public static int NativeSaveResults => Volatile.Read(ref _nativeSaveResults);

        /// <summary>Result of the last save of the game seen (null: none yet).</summary>
        public static bool? LastNativeSaveSucceeded
        {
            get
            {
                var v = Volatile.Read(ref _lastNative);
                return v == 0 ? (bool?)null : v == 1;
            }
        }

        private static int _nativeSaveResults;
        private static int _lastNative;            // 0 none, 1 success, 2 failure
        private static int _probeAsked;
        private static long _probeSession = -1;
        private static long _lastAutoProbeAt = long.MinValue;
        private static bool _patched;

        /// <summary>DataMgr.SaveData is patched: every save of the game reports its result (else only the saves of ModLib do).</summary>
        public static bool IsPatched { get; private set; }
        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();

        private static List<KeyValuePair<string, Il2CppSystem.Object>> Blocks() => new List<KeyValuePair<string, Il2CppSystem.Object>>
        {
            new KeyValuePair<string, Il2CppSystem.Object>("globle", g.data.globle),
            new KeyValuePair<string, Il2CppSystem.Object>("world", g.data.world),
            new KeyValuePair<string, Il2CppSystem.Object>("obj", g.data.obj),
            new KeyValuePair<string, Il2CppSystem.Object>("grid", g.data.grid),
            new KeyValuePair<string, Il2CppSystem.Object>("map", g.data.map),
            new KeyValuePair<string, Il2CppSystem.Object>("terr", g.data.terr),
            new KeyValuePair<string, Il2CppSystem.Object>("unit", g.data.unit),
            new KeyValuePair<string, Il2CppSystem.Object>("unitLog", g.data.unitLog),
            new KeyValuePair<string, Il2CppSystem.Object>("unitDie", g.data.unitDie),
            new KeyValuePair<string, Il2CppSystem.Object>("buildSchool", g.data.buildSchool),
            new KeyValuePair<string, Il2CppSystem.Object>("buildTown", g.data.buildTown),
            new KeyValuePair<string, Il2CppSystem.Object>("buildHonorHill", g.data.buildHonorHill),
            new KeyValuePair<string, Il2CppSystem.Object>("buildHonorVillage", g.data.buildHonorVillage),
            new KeyValuePair<string, Il2CppSystem.Object>("buildCommon", g.data.buildCommon),
        };

        /// <summary>
        /// Writes every data block of the game to JSON as the game saves it (main thread, not while the game saves; the JSON
        /// is discarded); returns the blocks that fail with the JSON path of the bad value.
        /// </summary>
        public static List<Failure> Probe()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rs = new List<Failure>();
            foreach (var b in Blocks())
            {
                if (b.Value == null) continue;
                Il2CppNewtonsoft.Json.JsonTextWriter w = null;
                try
                {
                    w = new Il2CppNewtonsoft.Json.JsonTextWriter(Il2CppSystem.IO.TextWriter.Null);
                    Il2CppNewtonsoft.Json.JsonSerializer.CreateDefault().Serialize(w, b.Value);
                }
                catch (Exception ex)
                {
                    string path = null;
                    try { path = w?.Path; } catch { }
                    rs.Add(new Failure { Block = b.Key, Path = path, Error = ex.Message?.Split('\n')[0] });
                }
            }
            ProbeCount++;
            LastProbeMs = sw.ElapsedMilliseconds;
            LastFailures = rs;
            return rs;
        }

        /// <summary>The result of a save of the game (any thread): a failure asks for a probe at the next Tick.</summary>
        public static void NoteSaveResult(bool success)
        {
            Interlocked.Increment(ref _nativeSaveResults);
            Volatile.Write(ref _lastNative, success ? 1 : 2);
            if (!success) Interlocked.Exchange(ref _probeAsked, 1);
        }

        /// <summary>Main thread (ModDelayEvent, every 10 ms): runs the probe asked by a failed save.</summary>
        public static void Tick()
        {
            if (Volatile.Read(ref _probeAsked) == 0) return;
            var session = GameHelper.GameSession;
            if (_probeSession == -1) _probeSession = session;
            if (session != _probeSession)
            {
                // the failed save was of a game left: not this one
                Interlocked.Exchange(ref _probeAsked, 0);
                _probeSession = -1;
                return;
            }
            if (DataMgr.isSaveData || !GameHelper.IsInGame()) return;
            Interlocked.Exchange(ref _probeAsked, 0);
            _probeSession = -1;
            try
            {
                var now = Clock.ElapsedMilliseconds;
                if (_lastAutoProbeAt != long.MinValue && now - _lastAutoProbeAt < MinProbeIntervalMs)
                {
                    SkippedProbeCount++;
                    DebugHelper.WriteLine($"SaveDiagnostics: a save of the game failed again (probe skipped: last one {(now - _lastAutoProbeAt) / 1000} s ago); last failures: " +
                        (LastFailures.Count == 0 ? "none" : string.Join("; ", LastFailures)));
                    return;
                }
                _lastAutoProbeAt = now;
                var rs = Probe();
                if (rs.Count == 0)
                    DebugHelper.WriteLine($"SaveDiagnostics: a save of the game failed, but every data block can be written now ({LastProbeMs} ms)");
                foreach (var f in rs)
                    DebugHelper.WriteLine($"SaveDiagnostics: a save of the game failed: {f} ({LastProbeMs} ms)");
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"SaveDiagnostics: probe: {ex.Message}");
            }
        }

        /// <summary>DataMgr.SaveData patched once: every save of the game (the player's too) reports its result here.</summary>
        public static void Patch()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                var m = HarmonyLib.AccessTools.Method(typeof(DataMgr), nameof(DataMgr.SaveData), new[] { typeof(Il2CppSystem.Action<bool>) });
                if (m == null) { DebugHelper.WriteLine("SaveDiagnostics: DataMgr.SaveData(Action<bool>) not found"); return; }
                new HarmonyLib.Harmony("ModLib.SaveDiagnostics").Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(SaveDiagnosticsHelper), nameof(SaveDataPrefix)));
                IsPatched = true;
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"SaveDiagnostics: patch of DataMgr.SaveData: {ex.Message}");
            }
        }

        /// <summary>The callback of the save wrapped: its result is noted first, then the caller's callback runs.</summary>
        private static void SaveDataPrefix(ref Il2CppSystem.Action<bool> __0)
        {
            try
            {
                var caller = __0;
                __0 = (Il2CppSystem.Action<bool>)(ok =>
                {
                    try { NoteSaveResult(ok); } catch { }
                    caller?.Invoke(ok);
                });
            }
            catch
            {
                // the save goes on with its own callback
            }
        }
    }
}
