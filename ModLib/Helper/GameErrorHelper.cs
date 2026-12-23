using MelonLoader;
using ModLib.Attributes;
using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// Errors thrown inside the game while it loads a scene: no code of a mod catches them, so DebugHelper never sees them,
    /// and the loading screen stays forever. They are read where they are written: the errors of MelonLoader (0.6+: "During
    /// invoking native->managed trampoline") and the exceptions of Unity (Application.logMessageReceived), noted in the log
    /// and handed to CrashReportHelper (same consent; a mod named in the stack, else the mods asking for them:
    /// "GameErrors" of crash_reports.json). Every other error of the game or of another mod is left out.
    /// </summary>
    [ActionCat("GameError")]
    public static class GameErrorHelper
    {
        private static readonly Regex SCENE_LOAD = new Regex(@"LoadSceneAsync|\bMapWorldMgr[.:]Init\b|\bWorldMgr[.:]IntoWorld\b", RegexOptions.Compiled);
        private static readonly Regex EXCEPTION = new Regex(@"(?:[\w]+\.)*(\w*Exception): ?([^\r\n]*)", RegexOptions.Compiled);

        private static bool _hooked;
        private static bool _busy;
        private static Application.LogCallback _unityCallback;

        /// <summary>The last error taken (its description), for the tests.</summary>
        public static string LastError { get; private set; } = string.Empty;

        /// <summary>The text of an exception thrown while a scene loads.</summary>
        public static bool IsSceneLoadError(string text)
        {
            return !string.IsNullOrEmpty(text) && SCENE_LOAD.IsMatch(text) && EXCEPTION.IsMatch(text);
        }

        /// <summary>"NullReferenceException: message" of an error text; the first line when it names no exception.</summary>
        public static string GetDescription(string text)
        {
            var m = EXCEPTION.Match(text ?? string.Empty);
            return m.Success ? $"{m.Groups[1].Value}: {m.Groups[2].Value.Trim()}" : (text ?? string.Empty).Split('\n')[0].Trim();
        }

        /// <summary>Listens to the errors of MelonLoader and of Unity (once).</summary>
        public static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            try { MelonLogger.ErrorCallbackHandler += (section, text) => OnError(text, "MelonLoader"); }
            catch (Exception ex) { DebugHelper.WriteLine($"GameError: MelonLoader errors not read: {ex.Message}"); }
            try
            {
                _unityCallback = (Action<string, string, LogType>)((message, stack, type) =>
                {
                    if (type == LogType.Exception) OnError($"{message}\n{stack}", "Unity");
                });
                Application.add_logMessageReceived(_unityCallback);
            }
            catch (Exception ex) { DebugHelper.WriteLine($"GameError: Unity exceptions not read: {ex.Message}"); }
        }

        /// <summary>An error written by MelonLoader / Unity: noted and reported when a scene was loading. Never throws.</summary>
        public static void OnError(string text, string source)
        {
            if (_busy || !IsSceneLoadError(text)) return;
            _busy = true;
            try
            {
                LastError = GetDescription(text);
                DebugHelper.WriteLine($"【Error of the game while a scene loads】({source})");
                DebugHelper.WriteLine(text);
                DebugHelper.Save();
                CrashReportHelper.ReportGameError(LastError, text, $"game ({source})");
            }
            catch { /*the error of the game stays in its own log*/ }
            finally { _busy = false; }
        }
    }
}
