using Microsoft.VisualStudio.TestTools.UnitTesting;
using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnitTests
{
    /// <summary>
    /// "Fail to save the game" (InvalidCastException Int32 -> String): a string or an object written into saved data of
    /// the game through a setter or an indexer of Unhollower is stored with no write barrier of the incremental GC; the GC
    /// can collect it while the game still points to it, and every save fails from then on (proven in game: a heart art
    /// slot written by Dao of Creation held an Int32[] 27 s later). Such writes go through ModLib Il2CppWriteHelper.
    /// This test reads the IL of the mods of the test output (ModLib.dll, MOD_*.dll) and fails on any of them left:
    /// a setter of a field of a saved data class of the game (Data*, Data*/...) taking a string or an object, or an item of
    /// an Il2Cpp array written. The setters of the game's own methods (their code has the barrier) are allowed.
    /// </summary>
    [TestClass]
    public class GameWriteScanTests
    {
        /// <summary>Writes made on purpose (caller full name, start): the investigation tool that reproduces the bug.</summary>
        public static readonly string[] Allowed = { "MOD_nE7UL2.AutoTest.Scenarios.Tool.TI08_ArrayWriteBarrier" };

        private static readonly string[] ArrayTypes = { "UnhollowerBaseLib.Il2CppArrayBase`1", "UnhollowerBaseLib.Il2CppStringArray", "UnhollowerBaseLib.Il2CppReferenceArray`1" };

        [TestMethod, Description("No string / object written into saved data of the game without the GC write barrier (use ModLib Il2CppWriteHelper)")]
        public void NoUnsafeWritesIntoGameData()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            var dlls = Directory.GetFiles(dir, "*.dll").Where(f => Path.GetFileName(f) == "ModLib.dll" || Path.GetFileName(f).StartsWith("MOD_")).ToList();
            Check.True(dlls.Count > 0, "mod assemblies in the test output", dir);
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(TestSetup.GameManaged);
            resolver.AddSearchDirectory(Path.GetDirectoryName(TestSetup.GameManaged));
            resolver.AddSearchDirectory(dir);
            var problems = new List<string>();
            var calls = 0;
            var fieldSetters = new Dictionary<string, bool>();
            foreach (var dll in dlls)
            {
                using (var module = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = resolver }))
                {
                    foreach (var type in module.GetTypes())
                        foreach (var method in type.Methods.Where(m => m.HasBody))
                            foreach (var ins in method.Body.Instructions)
                            {
                                if ((ins.OpCode.Code != Code.Call && ins.OpCode.Code != Code.Callvirt) || !(ins.Operand is MethodReference mr)) continue;
                                var caller = $"{type.FullName}::{method.Name}";
                                if (Allowed.Any(a => caller.StartsWith(a))) continue;
                                var what = UnsafeWrite(mr, fieldSetters);
                                if (what == null) continue;
                                calls++;
                                problems.Add($"{Path.GetFileName(dll)}: {caller} writes {what}");
                            }
                }
            }
            Check.Info($"{dlls.Count} assemblies read: {string.Join(", ", dlls.Select(Path.GetFileName))}");
            Check.None(problems, "writes into saved data of the game without the GC write barrier (use Il2CppWriteHelper)", calls);
        }

        /// <summary>What the call writes when it is an unsafe write, else null.</summary>
        private static string UnsafeWrite(MethodReference mr, Dictionary<string, bool> fieldSetters)
        {
            var declaring = mr.DeclaringType.GetElementType().FullName;
            // an item of an Il2Cpp array (any array of the game: the indexer stores the pointer as it is)
            if (mr.Name == "set_Item" && ArrayTypes.Contains(declaring))
                return $"an item of {mr.DeclaringType.FullName}";
            if (!mr.Name.StartsWith("set_") || mr.Parameters.Count != 1) return null;
            if ((mr.DeclaringType.Scope?.Name ?? "").Replace(".dll", "") != "Assembly-CSharp") return null;
            // saved data of the game: the classes Data* (DataUnit, DataProps...) and their nested classes
            var top = mr.DeclaringType;
            while (top.DeclaringType != null) top = top.DeclaringType;
            if (!top.Name.StartsWith("Data")) return null;
            var pt = mr.Parameters[0].ParameterType;
            if (pt.IsValueType || pt.IsGenericParameter || pt.FullName == "System.Void") return null;
            // a field of the game (Unhollower stores it directly) or a property of the game (its own code: safe)
            var key = mr.FullName;
            if (!fieldSetters.TryGetValue(key, out var isField))
            {
                isField = true;
                try
                {
                    var md = mr.Resolve();
                    if (md?.HasBody == true && md.Body.Instructions.Any(i => i.Operand is MethodReference c && c.Name == "il2cpp_runtime_invoke")) isField = false;
                }
                catch (AssemblyResolutionException) { }
                fieldSetters[key] = isField;
            }
            return isField ? $"{mr.DeclaringType.FullName}.{mr.Name.Substring(4)} ({pt.Name})" : null;
        }
    }
}
