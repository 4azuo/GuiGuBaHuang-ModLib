// Only in the builds for MelonLoader 0.6+ (ModLib.ML07): the names of Il2CppInterop for the sources written for
// MelonLoader 0.5.4 (Unhollower). Il2CppInterop puts the game types in the namespace Il2Cpp (TMPro in Il2CppTMPro, the
// namespace EGameTypeData in Il2CppEGameTypeData...); the API of Unhollower kept its names in Il2CppInterop.Runtime.
// Rule for the shared sources: no full name with these namespaces (UnhollowerBaseLib.X, TMPro.X, EGameTypeData.X):
// a using at the top of the file and the short name, so both builds compile.
global using Il2Cpp;
global using Il2CppInterop.Runtime;
global using Il2CppInterop.Runtime.Injection;
global using Il2CppInterop.Runtime.InteropTypes;
global using Il2CppInterop.Runtime.InteropTypes.Arrays;
global using Il2CppTMPro;
global using Il2CppEGameTypeData;
global using Il2CppEBattleTypeData;

// the namespaces of the using directives of the shared sources (empty here: their types come from the global usings)
namespace UnhollowerBaseLib { internal static class NamespaceOfUnhollower { } }
namespace UnhollowerRuntimeLib { internal static class NamespaceOfUnhollower { } }
namespace TMPro { internal static class NamespaceOfIl2CppTMPro { } }
namespace EGameTypeData { internal static class NamespaceOfIl2CppEGameTypeData { } }
namespace EBattleTypeData { internal static class NamespaceOfIl2CppEBattleTypeData { } }
