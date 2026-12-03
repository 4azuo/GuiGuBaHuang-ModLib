using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

/// <summary>
/// Only in the builds for MelonLoader 0.6+ (compiled into each project of ModLib.ML07 by Directory.Build.props: the
/// loader GGBH_MOD_ML07 and ModLib use it): a mod DLL built for the game's MelonLoader 0.5.4 cannot run with
/// Il2CppInterop. Such a DLL references UnhollowerBaseLib / UnhollowerRuntimeLib, or a type of the game outside the
/// namespaces of Il2CppInterop (a type of Assembly-CSharp in the global namespace, "UILogDesc", is "Il2Cpp.UILogDesc"
/// here); a DLL that does not use the game (Newtonsoft.Json...) is fine.
/// </summary>
internal static class MelonBuildCheck
{
    private static readonly string[] GameAssemblies = { "Assembly-CSharp", "Assembly-CSharp-firstpass" };

    /// <summary>The reason a DLL was built for MelonLoader 0.5.4, null when it can run here (or cannot be read).</summary>
    public static string BuiltForMelonLoader054(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            using var pe = new PEReader(fs);
            if (!pe.HasMetadata) return null;
            var md = pe.GetMetadataReader();
            foreach (var h in md.AssemblyReferences)
            {
                var name = md.GetString(md.GetAssemblyReference(h).Name);
                if (name.StartsWith("Unhollower", StringComparison.OrdinalIgnoreCase)) return $"it references {name}";
            }
            foreach (var h in md.TypeReferences)
            {
                var tr = md.GetTypeReference(h);
                if (tr.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;
                var asm = md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name);
                if (Array.IndexOf(GameAssemblies, asm) < 0) continue;
                var ns = md.GetString(tr.Namespace);
                if (!ns.StartsWith("Il2Cpp", StringComparison.Ordinal))
                    return $"it uses the game type {(ns.Length > 0 ? ns + "." : "")}{md.GetString(tr.Name)} of MelonLoader 0.5.4";
            }
            return null;
        }
        catch { return null; }
    }
}
