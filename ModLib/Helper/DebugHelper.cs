using ModLib.Attributes;
using ModLib.Mod;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace ModLib.Helper
{
    /// <summary>
    /// Helper for debug logging and error tracking.
    /// Manages log file creation, writing, and exception handling with timestamps.
    /// </summary>
    [ActionCat("Debug")]
    public static class DebugHelper
    {
        /// <summary>
        /// Current log buffer that accumulates messages before saving to file.
        /// </summary>
        public static readonly StringBuilder CurLog = new StringBuilder();
        
        /// <summary>
        /// Collection of all exceptions that have been logged.
        /// </summary>
        public static readonly IList<Exception> Exceptions = new List<Exception>();

        /// <summary>
        /// Gets or sets whether debug mode is enabled. When true, shows exception dialogs.
        /// </summary>
        public static bool IsDebugMode { get; set; } = true;

        private static readonly object _logLock = new object();
        private static readonly ErrorRepeat _repeats = new ErrorRepeat();
        private static readonly ConcurrentQueue<Action> _fromThreads = new ConcurrentQueue<Action>();
        private static int _mainThreadId;
        private static string _lastFileName;

        /// <summary>Log text kept in memory when the file cannot be written (locked, disk full); dropped beyond this.</summary>
        private const int MAX_UNSAVED = 4 * 1024 * 1024;

        /// <summary>The thread of the game (ModMaster.Init calls it): the others never touch the objects of the game here.</summary>
        internal static void SetMainThread() => _mainThreadId = Thread.CurrentThread.ManagedThreadId;

        /// <summary>True on the thread of the game (or before ModLib is loaded).</summary>
        public static bool IsMainThread => _mainThreadId == 0 || Thread.CurrentThread.ManagedThreadId == _mainThreadId;

        /// <summary>The exceptions logged by other threads: written, reported and shown now (every 10 ms, main thread).</summary>
        internal static void FlushThreadErrors()
        {
            while (_fromThreads.TryDequeue(out var write)) write();
        }

        /// <summary>
        /// Gets the debug log filename with date and player ID.
        /// </summary>
        /// <returns>The debug log filename</returns>
        public static string GetDebugFileName()
        {
            // another thread: the objects of the game are not read there, the file of the last write
            if (!IsMainThread)
                return _lastFileName ?? $"debug-{DateTime.Now:yyyyMMdd}.log";
            if (GameHelper.IsInGame())
            {
                return _lastFileName = $"{g.world.playerUnit.GetUnitId()}_debug-{DateTime.Now:yyyyMMdd}.log";
            }
            else
            {
                return _lastFileName = $"debug-{DateTime.Now:yyyyMMdd}.log"; //temp
            }
        }

        /// <summary>
        /// Gets the debug log folder path in LocalApplicationData.
        /// Creates the directory if it doesn't exist.
        /// </summary>
        /// <returns>Path to the debug log folder</returns>
        public static string GetDebugFolderName()
        {
            var p = $"{SaveCleanupHelper.GameDataPath}\\mod\\{ModMaster.ModObj.ModId}\\";
            if (!Directory.Exists(p))
                Directory.CreateDirectory(p);
            return p;
        }

        /// <summary>
        /// Gets the full path to the debug log file.
        /// </summary>
        /// <returns>Complete path to the debug log file</returns>
        public static string GetDebugFilePath()
        {
            return Path.Combine(GetDebugFolderName(), GetDebugFileName());
        }

        /// <summary>
        /// Saves the current log buffer to disk and clears it. Never throws: a log that cannot be written (file locked, disk
        /// full) is kept for the next time and does not stop the caller (a save, the error handling of an event).
        /// </summary>
        public static void Save()
        {
            lock (_logLock)
            {
                if (CurLog.Length == 0)
                    return;
                try
                {
                    File.AppendAllText(GetDebugFilePath(), CurLog.ToString());
                    CurLog.Clear();
                }
                catch (Exception)
                {
                    if (CurLog.Length > MAX_UNSAVED)
                        CurLog.Clear();
                }
            }
        }

        /// <summary>
        /// Writes a message at a specific position in the log buffer.
        /// </summary>
        /// <param name="pos">Position to insert the message</param>
        /// <param name="msg">Message to write</param>
        /// <returns>The new length of the log buffer</returns>
        public static int WriteAt(int pos, string msg = "")
        {
            lock (_logLock)
            {
                CurLog.Insert(pos, msg);
                return CurLog.Length;
            }
        }

        /// <summary>
        /// Writes a message to the log buffer with a newline.
        /// </summary>
        /// <param name="msg">Message to write</param>
        /// <param name="addTime">Whether to prepend timestamp (default: true)</param>
        /// <returns>Position before the newline</returns>
        public static int WriteLine(string msg = "", bool addTime = true)
        {
            if (addTime && !string.IsNullOrEmpty(msg))
                msg = $"{Now()} {msg}";
            lock (_logLock)
            {
                CurLog.Append(msg);
                var lastPos = CurLog.Length;
                CurLog.AppendLine();
                return lastPos;
            }
        }

        /// <summary>
        /// Writes a message to the log buffer without a newline.
        /// </summary>
        /// <param name="msg">Message to write</param>
        /// <param name="addTime">Whether to prepend timestamp (default: true)</param>
        /// <returns>The new length of the log buffer</returns>
        public static int Write(string msg = "", bool addTime = true)
        {
            if (addTime && !string.IsNullOrEmpty(msg))
                msg = $"{Now()} {msg}";
            lock (_logLock)
            {
                CurLog.Append(msg);
                return CurLog.Length;
            }
        }

        private static readonly HashSet<string> _ignoredErrors = new HashSet<string>();

        /// <summary>
        /// Logs an exception of a [ErrorIgnore] handler without the in-game dialog. Each distinct error (source +
        /// message + first stack line) is written once per session: these handlers run every 200 ms - 1 s.
        /// </summary>
        public static void WriteIgnoredError(string source, Exception e)
        {
            var key = $"{source}|{GetErrorKey(e)}";
            lock (_ignoredErrors)
            {
                if (!_ignoredErrors.Add(key))
                    return;
            }
            WriteLine($"【Error (ignored, logged once)】{source}");
            WriteLine($"{e.GetAllInnnerExceptionStr()}");
            Save();
        }

        /// <summary>
        /// Logs an exception with caller information and saves immediately.
        /// Shows exception dialog if debug mode is enabled. Never throws: it is called from the catch of every event, an
        /// error here would stop the handlers after it. The same error coming again and again is only counted
        /// (ErrorRepeat). From another thread it is written by the main thread (the dialog is a UI of Unity).
        /// </summary>
        /// <param name="e">The exception to log</param>
        /// <param name="memberName">Calling member name (auto-populated)</param>
        /// <param name="filePath">Calling file path (auto-populated)</param>
        /// <param name="lineNumber">Calling line number (auto-populated)</param>
        public static void WriteLine(Exception e,
                [CallerMemberName] string memberName = "",
                [CallerFilePath] string filePath = "",
                [CallerLineNumber] int lineNumber = 0)
        {
            if (e == null)
                return;
            if (!IsMainThread)
            {
                _fromThreads.Enqueue(() => WriteLine(e, memberName, filePath, lineNumber));
                return;
            }
            try
            {
                WriteException(e, memberName, filePath, lineNumber);
            }
            catch (Exception ex)
            {
                try { MelonLoader.MelonLogger.Warning($"error not logged: {ex.Message}\n{e}"); } catch { }
            }
        }

        private static void WriteException(Exception e, string memberName, string filePath, int lineNumber)
        {
            if (Exceptions.Contains(e))
                return;
            switch (_repeats.Note(GetErrorKey(e), DateTime.Now, out var times))
            {
                case ErrorRepeat.Act.Skip:
                    return;
                case ErrorRepeat.Act.Count:
                    WriteLine($"【Error】 {times} times: {GetErrorKey(e)}");
                    return;
            }
            Exceptions.Add(e);
            WriteLine($"ModLib-Version: {ModMaster.ModObj.Version}");
            WriteLine($"Caller-Info: {filePath}:{memberName}:(line {lineNumber})");
            WriteLine($"{e.GetAllInnnerExceptionStr()}");

            //known cause (bad install...): the player gets the reason and what to do, no error report (not a bug)
            var known = KnownErrorHelper.Find(e);
            if (known != null)
            {
                var reason = KnownErrorHelper.GetReason(known);
                WriteLine($"【Known error】{known.Kind}: {reason}");
                Save();
                if (IsDebugMode)
                    ModMaster.ShowKnownError(reason, GetDebugFilePath());
                return;
            }
            Save();

            //sent only when the player allowed it (ModTitleEvent.CrashReportConsent)
            var reported = CrashReportHelper.Report(e, $"{Path.GetFileName(filePath)}:{memberName}:(line {lineNumber})");

            if (IsDebugMode)
                ModMaster.ShowException(e, GetDebugFilePath(), CrashReportHelper.GetReportNotice(reported));
        }

        /// <summary>
        /// Identity of an error: type, message and first stack line of the innermost exception (same error = same key).
        /// </summary>
        public static string GetErrorKey(Exception e)
        {
            var inner = e;
            while (inner?.InnerException != null) inner = inner.InnerException;
            return $"{inner?.GetType().Name}|{inner?.Message}|{inner?.StackTrace?.Split('\n').FirstOrDefault()}";
        }

        /// <summary>
        /// Gets the current timestamp string with optional in-game date.
        /// </summary>
        /// <returns>Formatted timestamp, includes game date if in game</returns>
        private static string Now()
        {
            // the date of the game only on its own thread: an object of Il2Cpp read from another one can crash the process
            if (IsMainThread)
            {
                try
                {
                    var run = GameHelper.IsInGame() ? g.world.run : null;
                    if (run != null)
                        return $"[{DateTime.Now:HH:mm:ss.fff} ({(run.roundMonth / 12) + 1:0000}/{(run.roundMonth % 12) + 1:00}/{run.roundDay + 1:00})]";
                }
                catch (Exception) { /* the world is being loaded or left */ }
            }
            return $"[{DateTime.Now:HH:mm:ss.fff}]";
        }
    }
}