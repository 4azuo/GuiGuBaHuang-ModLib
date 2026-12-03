using HarmonyLib;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

[assembly: MelonInfo(typeof(GGBH_MOD_ML07.ModMain), "GGBH_MOD_ML07", "1.0.0", "ModLib")]
[assembly: MelonGame("guigugame", "guigubahuang")]

namespace GGBH_MOD_ML07
{
    /// <summary>
    /// The loader of the game's code mods for MelonLoader 0.6+ (.NET 6, Il2CppInterop): the same work as Mods\GGBH_MOD.dll,
    /// which the game ships for its MelonLoader 0.5.4. The game sends the event "GameCMDMelonLoader" (EGameTypeData
    /// .CMDMelonLoader): "LoadDll" [dll path, mod namespace] for each DLL in ModCode\dll of each mod, then "InitModMain"
    /// [the namespaces of the enabled mods]: the instance of "<namespace>.ModMain" is made and its Init() called (Destroy()
    /// of the previous one when the mod list is loaded again).
    /// Differences: a DLL built for MelonLoader 0.5.4 (it references UnhollowerBaseLib) is skipped with a warning, it
    /// cannot run here; GGBH_ML07_DLL_OVERRIDE (folders separated by ';', for tests) gives DLLs used instead of the ones of
    /// the same name sent by the game.
    /// </summary>
    public class ModMain : MelonMod
    {
        private class ModItem
        {
            public string Namespace;
            public readonly List<Assembly> Assemblies = new List<Assembly>();
            public object ModMainBase;
            public bool IsLoad;
        }

        private static readonly Dictionary<string, ModItem> allMod = new Dictionary<string, ModItem>();
        private static readonly Dictionary<string, Assembly> loadedByName = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        private static int initModMgrHashCode;
        private static string[] overrideDirs;
        internal static MelonLogger.Instance Log;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            overrideDirs = (Environment.GetEnvironmentVariable("GGBH_ML07_DLL_OVERRIDE") ?? "")
                .Split(';').Where(d => d.Trim().Length > 0 && Directory.Exists(d.Trim())).Select(d => d.Trim()).ToArray();
            foreach (var d in overrideDirs) Log.Msg($"DLL override folder: {d}");
            // a mod DLL references another mod DLL (a mod references ModLib): the one already loaded
            AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
            {
                var name = new AssemblyName(a.Name).Name;
                return name != null && loadedByName.TryGetValue(name, out var asm) ? asm : null;
            };
            // same marker file as GGBH_MOD (scripts/game/run-game.ps1 -UntilModLoaded)
            File.WriteAllText(Path.Combine(MelonLoader.Utils.MelonEnvironment.MelonLoaderDirectory, "GGBH_MOD_LOAD_COMPLETE.txt"), "");
        }

        internal static void OnGameCMDMelonLoader(ETypeData e)
        {
            // never throw back into the game (GGBH_MOD throws a NullReferenceException for each command without values)
            try
            {
                var val = e?.TryCast<CMDMelonLoader>();
                if (val == null) return;
                var values = val.values == null ? new List<string>()
                    : Enumerable.Range(0, val.values.Length).Select(i => val.values[i]?.ToString()).ToList();
                if (val.cmd == "LoadDll")
                {
                    if (values.Count >= 2 && values[0] != null && values[1] != null) LoadDll(values[0], values[1]);
                    else Log.Msg($"LoadDll ignored: [{string.Join(", ", values.Select(v => v ?? "null"))}]");
                }
                else if (val.cmd == "InitModMain")
                    InitModMain(values.Where(v => v != null).ToList());
            }
            catch (Exception ex) { Log.Error($"GameCMDMelonLoader: {ex}"); }
        }

        private static void LoadDll(string path, string ns)
        {
            try
            {
                foreach (var d in overrideDirs)
                {
                    var o = Path.Combine(d, Path.GetFileName(path));
                    if (File.Exists(o)) { Log.Msg($"LoadDll {path} -> {o}"); path = o; break; }
                }
                // a library MelonLoader brings (Newtonsoft.Json, Mono.Cecil, MonoMod...): its build for .NET 6, not the one
                // of the mod (made for the .NET Framework of MelonLoader 0.5.4)
                var own = Path.Combine(MelonLoader.Utils.MelonEnvironment.OurRuntimeDirectory, Path.GetFileName(path));
                if (File.Exists(own)) path = own;
                var old = MelonBuildCheck.BuiltForMelonLoader054(path);
                if (old != null)
                {
                    Log.Warning($"Skipped {path} ({ns}): built for MelonLoader 0.5.4 ({old}), a build for MelonLoader 0.6+ is needed");
                    return;
                }
                if (!allMod.ContainsKey(ns)) allMod[ns] = new ModItem { Namespace = ns };
                var name = AssemblyName.GetAssemblyName(path).Name;
                // loaded before (by a mod, or by MelonLoader: Harmony, MonoMod, Newtonsoft.Json...): that one
                var asm = loadedByName.TryGetValue(name, out var had) ? had
                    : AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
                if (asm != null)
                    Log.Msg($"LoadDll {Path.GetFileName(path)} ({ns}): already loaded ({asm.Location})");
                else
                {
                    asm = Assembly.LoadFrom(path);
                    Log.Msg($"LoadDll {Path.GetFileName(path)} ({ns})");
                }
                loadedByName[name] = asm;
                if (!allMod[ns].Assemblies.Contains(asm)) allMod[ns].Assemblies.Add(asm);
            }
            catch (Exception ex)
            {
                Log.Error($"LoadDll {path} ({ns}): {ex}");
            }
        }

        private static void InitModMain(List<string> enabled)
        {
            if (initModMgrHashCode == g.mod.GetHashCode())
                return;
            initModMgrHashCode = g.mod.GetHashCode();
            foreach (var item in allMod.Values)
            {
                if (item.ModMainBase == null || !item.IsLoad) continue;
                try
                {
                    item.IsLoad = false;
                    Log.Msg($"DestroyModMain: {item.Namespace}");
                    item.ModMainBase.GetType().GetMethod("Destroy")?.Invoke(item.ModMainBase, new object[0]);
                    item.ModMainBase = null;
                }
                catch (Exception ex) { Log.Error(ex.ToString()); }
            }
            foreach (var item in allMod.Values)
            {
                if (!enabled.Contains(item.Namespace)) continue;
                if (item.ModMainBase == null && !item.IsLoad)
                {
                    item.IsLoad = true;
                    foreach (var asm in item.Assemblies)
                    {
                        if (asm.GetType(item.Namespace + ".ModMain") == null) continue;
                        item.ModMainBase = asm.CreateInstance(item.Namespace + ".ModMain");
                        if (item.ModMainBase != null) break;
                    }
                    if (item.ModMainBase == null) Log.Warning($"No type {item.Namespace}.ModMain");
                }
                if (item.ModMainBase == null) continue;
                try
                {
                    Log.Msg($"InitModMain: {item.Namespace}");
                    item.ModMainBase.GetType().GetMethod("Init")?.Invoke(item.ModMainBase, new object[0]);
                }
                catch (Exception ex) { Log.Error($"InitModMain {item.Namespace}: {(ex as TargetInvocationException)?.InnerException ?? ex}"); }
            }
        }
    }

    /// <summary>Listens to "GameCMDMelonLoader" on each new events manager of the game (as GGBH_MOD).</summary>
    [HarmonyPatch(typeof(EventsMgr), nameof(EventsMgr.Init))]
    public static class Patch_EventsMgr_Init
    {
        private static Il2CppSystem.Action<ETypeData> call;
        private static int lastEventHashCode;

        [HarmonyPostfix]
        private static void Postfix()
        {
            if (lastEventHashCode == g.events.GetHashCode()) return;
            lastEventHashCode = g.events.GetHashCode();
            call ??= (Action<ETypeData>)ModMain.OnGameCMDMelonLoader;
            g.events.Off("GameCMDMelonLoader", call);
            g.events.On("GameCMDMelonLoader", call, 0, false);
        }
    }
}
