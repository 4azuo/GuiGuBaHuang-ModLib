using MelonLoader;
using ModLib.Attributes;
using ModLib.Enum;
using ModLib.Mod;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ModLib.Helper
{
    /// <summary>
    /// Sends the exceptions logged by DebugHelper.WriteLine(Exception) to the mod where the error happened, only when the
    /// player allowed it (ModTitleEvent.CrashReportConsent): to its BugSplat database and / or to its own HTTPS address.
    /// Each mod using ModLib sets where in its ModConf/crash_reports.json (no file: its errors are not sent):
    ///   { "Database": "my-bugsplat-db", "Endpoint": "https://my.site/api/crash", "ModName": "My mod", "LogLines": 200 }
    /// (one of Database / Endpoint is enough). The Endpoint gets one POST of a JSON report (BuildEndpointPayload); the
    /// mod's own server receives and handles it.
    /// The mod of an error: the first MOD_&lt;modId&gt; assembly in the stack of the exception (innermost first), then in
    /// the stack of the code that logged it.
    /// Sent: the exception text with its stack (Callstack.txt), the last lines of the mod log (log.txt; the user folder,
    /// Windows account and player id replaced), the mod/ModLib/game versions, the loaded mod ids, the language and an
    /// anonymous random id. Not sent: saves, the Steam account.
    /// Protocol of BugSplat's .NET Standard client: getCrashUploadUrl -> PUT zip -> commitS3CrashUpload.
    /// Endpoint: POST application/json, no redirect followed, any 2xx = received.
    /// </summary>
    [ActionCat("CrashReport")]
    public static class CrashReportHelper
    {
        /// <summary>Settings file of a mod, in its ModConf folder.</summary>
        public const string CONF_FILE = "crash_reports.json";
        /// <summary>
        /// Version of what is sent / of the consent text: increase it when it changes, the players are asked again
        /// (1: exception only, 2: + log, database of each mod).
        /// </summary>
        public const int CONSENT_VERSION = 2;
        /// <summary>Default number of log lines sent.</summary>
        public const int DEFAULT_LOG_LINES = 200;
        /// <summary>Most log text sent (the end is kept).</summary>
        public const int MAX_LOG_CHARS = 64 * 1024;
        /// <summary>Name of the log inside the uploaded zip.</summary>
        public const string LOG_FILE = "log.txt";

        /// <summary>Settings of a mod (ModConf/crash_reports.json).</summary>
        public class ModSettings
        {
            /// <summary>BugSplat database (https://&lt;database&gt;.bugsplat.com); null: no BugSplat.</summary>
            public string Database { get; set; }
            /// <summary>
            /// HTTPS address of the mod's own server receiving the reports (POST JSON, BuildEndpointPayload); null: none.
            /// Shown to the player (its host) in the consent dialog; another host asks the player again.
            /// </summary>
            public string Endpoint { get; set; }
            /// <summary>Name shown to the player in the consent dialog and sent as BugSplat application name.</summary>
            public string ModName { get; set; }
            /// <summary>Number of the last lines of the mod log sent (0: no log).</summary>
            public int LogLines { get; set; } = DEFAULT_LOG_LINES;
            /// <summary>Also receives the errors of the game while a scene loads whose stack names no mod (GameErrorHelper; default: no).</summary>
            public bool GameErrors { get; set; }
        }

        private static Dictionary<string, ModSettings> _mods;
        private static readonly Dictionary<string, string> _versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Mods sending reports (mod id -> settings): the loaded mods with a valid database in their
        /// ModConf/crash_reports.json, read once. Tests may replace the entries.
        /// </summary>
        public static Dictionary<string, ModSettings> Mods
        {
            get
            {
                if (_mods == null)
                    _mods = LoadModSettings();
                return _mods;
            }
        }

        /// <summary>Reads ModConf/crash_reports.json of the loaded mods again.</summary>
        public static void ReloadModSettings() { _mods = null; }

        private static Dictionary<string, ModSettings> LoadModSettings()
        {
            var rs = new Dictionary<string, ModSettings>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in g.mod.allModPaths)
            {
                if (!g.mod.IsLoadMod(mod.t1))
                    continue;
                try
                {
                    var file = ConfHelper.GetConfFilePath(mod.t1, CONF_FILE);
                    if (!File.Exists(file))
                        continue;
                    var s = JsonConvert.DeserializeObject<ModSettings>(File.ReadAllText(file));
                    s.Database = s.Database?.Trim();
                    if (!IsValidDatabase(s.Database))
                        s.Database = null;
                    s.Endpoint = s.Endpoint?.Trim();
                    if (!string.IsNullOrEmpty(s.Endpoint) && !IsValidEndpoint(s.Endpoint))
                    {
                        DebugHelper.WriteLine($"{CONF_FILE} of {mod.t1}: Endpoint {s.Endpoint} refused (https only)");
                        s.Endpoint = null;
                    }
                    if (s.Database == null && string.IsNullOrEmpty(s.Endpoint))
                        continue;
                    if (string.IsNullOrWhiteSpace(s.ModName))
                        s.ModName = mod.t1;
                    rs[mod.t1] = s;
                }
                catch (Exception ex)
                {
                    DebugHelper.WriteLine($"{CONF_FILE} of {mod.t1} invalid: {ex.Message}");
                }
            }
            return rs;
        }

        /// <summary>Version of a mod sent with its reports (call it at init; default: the ModLib version).</summary>
        public static void SetModVersion(string modId, string version)
        {
            if (!string.IsNullOrEmpty(modId))
                _versions[modId] = version;
        }

        /// <summary>
        /// What the player answered for: the consent version and the mods sending reports. Another key (new mod with a
        /// database, new consent version) = asked again.
        /// </summary>
        public static string ConsentKey => $"v{CONSENT_VERSION}:{string.Join(",", Mods.Select(x => ConsentPart(x.Key, x.Value)).OrderBy(x => x))}";

        /// <summary>
        /// A mod in the consent key: its id, and the host of its Endpoint ("id@host": a mod that sends to another server
        /// asks the player again; a mod of BugSplat only keeps the key of former versions).
        /// </summary>
        public static string ConsentPart(string modId, ModSettings s)
        {
            var host = EndpointHost(s?.Endpoint);
            return host == null ? modId.ToLower() : $"{modId.ToLower()}@{host}";
        }

        /// <summary>Names of the mods sending reports, each with where it sends (BugSplat, the host of its Endpoint), for the consent dialog.</summary>
        public static List<string> ModNames => Mods.Values.Select(DisplayName).OrderBy(x => x).ToList();

        /// <summary>"My mod (BugSplat, my.site)": the name of a mod and where its reports go.</summary>
        public static string DisplayName(ModSettings s)
        {
            var to = new List<string>();
            if (IsValidDatabase(s.Database)) to.Add("BugSplat");
            var host = EndpointHost(s.Endpoint);
            if (host != null) to.Add(host);
            return to.Count == 0 ? s.ModName : $"{s.ModName} ({string.Join(", ", to)})";
        }

        /// <summary>An Endpoint: https (http only to this machine, for tests).</summary>
        public static bool IsValidEndpoint(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return false;
            if (!string.IsNullOrEmpty(u.UserInfo)) return false;
            return u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && (u.IsLoopback || u.Host == "localhost"));
        }

        /// <summary>The host of a valid Endpoint (lower case, with its port when not the default one); null otherwise.</summary>
        public static string EndpointHost(string url)
        {
            if (!IsValidEndpoint(url)) return null;
            var u = new Uri(url.Trim());
            return u.IsDefaultPort ? u.Host.ToLowerInvariant() : $"{u.Host.ToLowerInvariant()}:{u.Port}";
        }
        /// <summary>BugSplat crash type of a .NET exception (ExceptionTypeId.DotNetStandard).</summary>
        public const int DOTNET_CRASH_TYPE_ID = 18;
        /// <summary>At most this many distinct errors are sent per game session.</summary>
        public const int MAX_REPORTS_PER_SESSION = 5;
        /// <summary>BugSplat application name of the reports (the version is ModLib's).</summary>
        public const string APP_NAME = "GuiGuBaHuang-ModLib";
        /// <summary>Name of the exception text inside the uploaded zip (read by BugSplat).</summary>
        public const string CALLSTACK_FILE = "Callstack.txt";

        private static readonly Regex DATABASE_NAME = new Regex(@"^[A-Za-z0-9_\-]{1,64}$");
        private static readonly HashSet<string> _reported = new HashSet<string>();

        /// <summary>Result of the last send ("sent", "error: ..."), for the log / tests.</summary>
        public static string LastResult { get; private set; } = string.Empty;

        /// <summary>Error of the first try of the last send when it was retried (empty: first try sent), for the tests.</summary>
        public static string LastFirstTryError { get; private set; } = string.Empty;

        /// <summary>
        /// Tests only (autotest of a mod, e.g. TT-06): base URL used instead of https://&lt;database&gt;.bugsplat.com, e.g. a local
        /// mock server. Null: BugSplat.
        /// </summary>
        public static string ServerUrlOverride { get; set; }

        /// <summary>
        /// Tests only (autotest of a mod, e.g. TT-06): address the Endpoint reports are POSTed to instead of the Endpoint of the
        /// mod, e.g. MockBugSplatServer.EndpointUrl (http allowed to this machine only). The consent stays the one of the
        /// Endpoint of the mod. Null: the Endpoint of the mod.
        /// </summary>
        public static string EndpointOverride { get; set; }

        /// <summary>Tests only: forgets the errors already sent this session and the last result.</summary>
        public static void ResetSession()
        {
            lock (_reported)
                _reported.Clear();
            LastResult = string.Empty;
        }

        /// <summary>Base URL of the BugSplat database (or ServerUrlOverride).</summary>
        public static string GetServerUrl(string database)
        {
            return string.IsNullOrEmpty(ServerUrlOverride) ? $"https://{database}.bugsplat.com" : ServerUrlOverride.TrimEnd('/');
        }

        /// <summary>A loaded mod sends reports: the player can be asked.</summary>
        public static bool IsEnabled => Mods.Count > 0;

        /// <summary>Reports are sent: the player said yes to this consent key (version + mods).</summary>
        public static bool IsAllowed => IsEnabled && ModTitleEvent.Instance?.CrashReportConsent == CrashReportConsentEnum.Allowed &&
            ModTitleEvent.Instance.CrashReportConsentKey == ConsentKey;

        /// <summary>The player has to be asked: never answered, or answered for another version / other mods.</summary>
        public static bool NeedsAsking => IsEnabled && ModTitleEvent.Instance != null &&
            (ModTitleEvent.Instance.CrashReportConsent == CrashReportConsentEnum.NotAsked || ModTitleEvent.Instance.CrashReportConsentKey != ConsentKey);

        /// <summary>A BugSplat database name (letters, digits, '-', '_'): it becomes a host name.</summary>
        public static bool IsValidDatabase(string database)
        {
            return !string.IsNullOrEmpty(database) && DATABASE_NAME.IsMatch(database);
        }

        /// <summary>
        /// Sends the exception in the background when allowed; each distinct error once per session, at most
        /// MAX_REPORTS_PER_SESSION. Never throws.
        /// Returns true when the error goes to the mod (BugSplat and / or its Endpoint): sent now (in the background) or
        /// already sent this session.
        /// </summary>
        public static bool Report(Exception e, string callerInfo)
        {
            try
            {
                if (e == null || !IsAllowed)
                    return false;
                //the mod of the error: its database receives the report (no mod with a database: not sent)
                var modId = FindModOfAssemblies(GetStackAssemblies(e), Mods.Keys)
                    ?? (Mods.ContainsKey(ModMaster.ModObj.ModId) ? ModMaster.ModObj.ModId : null);
                if (modId == null)
                    return false;
                return Send(modId, DebugHelper.GetErrorKey(e), $"{e.GetType().Name}: {e.Message}", e.ToString(), callerInfo);
            }
            catch (Exception ex)
            {
                LastResult = $"error: {ex.Message}";
                MelonLogger.Warning($"[CrashReport] not sent: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Sends an error of the game known by its text only (GameErrorHelper), under the same rules as Report: to the mod
        /// named in its stack (MOD_&lt;modId&gt;), else to every mod with GameErrors. Never throws.
        /// </summary>
        public static bool ReportGameError(string description, string callstack, string callerInfo)
        {
            try
            {
                if (string.IsNullOrEmpty(callstack) || !IsAllowed)
                    return false;
                var rs = false;
                foreach (var modId in FindModsOfGameError(callstack, Mods))
                    rs |= Send(modId, $"{modId}|{GetGameErrorKey(description, callstack)}", description, callstack, callerInfo);
                return rs;
            }
            catch (Exception ex)
            {
                LastResult = $"error: {ex.Message}";
                MelonLogger.Warning($"[CrashReport] not sent: {ex.Message}");
                return false;
            }
        }

        /// <summary>The mods an error text goes to: the first MOD_&lt;modId&gt; of the text among them, else those with GameErrors.</summary>
        public static List<string> FindModsOfGameError(string text, IDictionary<string, ModSettings> mods)
        {
            var named = FindModOfAssemblies(Regex.Matches(text ?? string.Empty, @"MOD_[A-Za-z0-9]+").Cast<Match>().Select(x => x.Value), mods.Keys);
            return named != null ? new List<string> { named } : mods.Where(x => x.Value.GameErrors).Select(x => x.Key).ToList();
        }

        /// <summary>Identity of an error text: its description and its first stack line (without the IL offset).</summary>
        public static string GetGameErrorKey(string description, string callstack)
        {
            var at = (callstack ?? string.Empty).Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.StartsWith("at ") || x.Contains(" ("));
            return $"{description}|{Regex.Replace(at ?? string.Empty, @"\s*\[0x.*$", string.Empty)}";
        }

        /// <summary>Sends one report in the background (each key once per session, at most MAX_REPORTS_PER_SESSION).</summary>
        private static bool Send(string modId, string key, string description, string callstack, string callerInfo)
        {
            try
            {
                lock (_reported)
                {
                    if (_reported.Contains(key))
                        return true;
                    if (_reported.Count >= MAX_REPORTS_PER_SESSION)
                        return false;
                    _reported.Add(key);
                }
                var settings = Mods[modId];
                //game data is read here, on the main thread: the upload thread must not touch Il2Cpp objects
                var report = new CrashReport
                {
                    Database = settings.Database,
                    Endpoint = settings.Endpoint,
                    AppName = settings.ModName,
                    AppVersion = _versions.TryGetValue(modId, out var v) ? v : ModMaster.ModObj.Version,
                    User = GetAnonymousId(),
                    Description = description,
                    Callstack = callstack,
                    Log = settings.LogLines > 0 ? ReadLogTail(DebugHelper.GetDebugFilePath(), settings.LogLines, GetPrivateValues()) : null,
                    Attributes = new Dictionary<string, string>
                    {
                        ["modId"] = modId,
                        ["modLibVersion"] = ModMaster.ModObj.Version,
                        ["caller"] = callerInfo ?? string.Empty,
                        ["gameVersion"] = UnityEngine.Application.version,
                        ["mods"] = string.Join(",", GetLoadedModIds()),
                        ["language"] = ModTitleEvent.GetTranslateLanguage() ?? "default",
                    },
                };
                Task.Run(async () =>
                {
                    LastResult = await SendAllAsync(report).ConfigureAwait(false);
                    if (LastResult == "sent")
                        MelonLogger.Msg($"[CrashReport] sent: {report.Description}");
                    else
                        MelonLogger.Warning($"[CrashReport] not sent: {LastResult}");
                });
                return true;
            }
            catch (Exception ex)
            {
                LastResult = $"error: {ex.Message}";
                MelonLogger.Warning($"[CrashReport] not sent: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Line shown above the exception in the error dialog: reported to BugSplat, or not sent (the player reports it
        /// to the mod author: ModLib is used by many authors, no fixed page).
        /// </summary>
        public static string GetReportNotice(bool reported)
        {
            return GameTool.LS(reported ? "libtxt999990023" : "libtxt999990024");
        }

        private static IEnumerable<string> GetLoadedModIds()
        {
            var rs = new List<string>();
            foreach (var mod in g.mod.allModPaths)
            {
                if (g.mod.IsLoadMod(mod.t1))
                    rs.Add(mod.t1);
            }
            return rs;
        }

        private static string GetAnonymousId()
        {
            var title = ModTitleEvent.Instance;
            if (title == null)
                return string.Empty;
            if (string.IsNullOrEmpty(title.CrashReportUserId))
            {
                title.CrashReportUserId = Guid.NewGuid().ToString("N");
                CacheHelper.SaveGlobalCache(title);
            }
            return title.CrashReportUserId;
        }

        /// <summary>
        /// Assembly names of the frames of the exceptions (innermost first), then of the code logging the error.
        /// </summary>
        public static IEnumerable<string> GetStackAssemblies(Exception e)
        {
            var chain = new List<Exception>();
            for (var x = e; x != null; x = x.InnerException) chain.Insert(0, x);
            var traces = chain.Select(x => new System.Diagnostics.StackTrace(x, false)).ToList();
            traces.Add(new System.Diagnostics.StackTrace(1, false));
            foreach (var t in traces)
            {
                foreach (var f in t.GetFrames() ?? new System.Diagnostics.StackFrame[0])
                {
                    string name = null;
                    try { name = f.GetMethod()?.DeclaringType?.Assembly.GetName().Name; } catch { }
                    if (name != null) yield return name;
                }
            }
        }

        /// <summary>The mod of the first assembly "MOD_&lt;modId&gt;" whose mod id is in modIds; null when none.</summary>
        public static string FindModOfAssemblies(IEnumerable<string> assemblies, IEnumerable<string> modIds)
        {
            var ids = modIds.ToList();
            foreach (var a in assemblies)
            {
                if (a == null || !a.StartsWith("MOD_", StringComparison.OrdinalIgnoreCase))
                    continue;
                var id = ids.FirstOrDefault(x => string.Equals(x, a.Substring(4), StringComparison.OrdinalIgnoreCase));
                if (id != null)
                    return id;
            }
            return null;
        }

        /// <summary>Private values replaced in the log (value -> placeholder): game data folder, user folder, Windows account, player id.</summary>
        private static List<KeyValuePair<string, string>> GetPrivateValues()
        {
            var rs = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>(SaveCleanupHelper.GameDataPath, "<game data>"),
                new KeyValuePair<string, string>(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<user folder>"),
                new KeyValuePair<string, string>(Environment.UserName, "<user>"),
            };
            try
            {
                if (GameHelper.IsInGame())
                    rs.Add(new KeyValuePair<string, string>(g.world.playerUnit.GetUnitId(), "<player>"));
            }
            catch { }
            return rs;
        }

        /// <summary>
        /// Replaces the private values (with '\' or '/' as path separator, any case) by their placeholder, the longest
        /// first (the user folder is inside the game data path). Values shorter than 3 characters are kept.
        /// </summary>
        public static string SanitizeLog(string text, IEnumerable<KeyValuePair<string, string>> privateValues)
        {
            if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
            foreach (var kv in privateValues.Where(x => !string.IsNullOrEmpty(x.Key) && x.Key.Trim().Length >= 3).OrderByDescending(x => x.Key.Length))
            {
                foreach (var variant in new[] { kv.Key, kv.Key.Replace('\\', '/'), kv.Key.Replace("\\", "\\\\") }.Distinct())
                    text = Regex.Replace(text, Regex.Escape(variant), kv.Value.Replace("$", "$$"), RegexOptions.IgnoreCase);
            }
            return text;
        }

        /// <summary>The last lines of a text, at most maxChars characters (the end kept).</summary>
        public static string TailLines(string text, int lines, int maxChars = MAX_LOG_CHARS)
        {
            if (string.IsNullOrEmpty(text) || lines <= 0) return string.Empty;
            var all = text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            var tail = string.Join("\n", all.Skip(Math.Max(0, all.Length - lines)));
            return tail.Length > maxChars ? tail.Substring(tail.Length - maxChars) : tail;
        }

        /// <summary>The last lines of the log file (shared read: the game writes it), sanitized; empty when unreadable.</summary>
        public static string ReadLogTail(string file, int lines, IEnumerable<KeyValuePair<string, string>> privateValues)
        {
            try
            {
                if (!File.Exists(file)) return string.Empty;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    //the end of the file only (a log of a day can be big)
                    const int MAX_READ = 1024 * 1024;
                    if (fs.Length > MAX_READ) fs.Seek(-MAX_READ, SeekOrigin.End);
                    using (var r = new StreamReader(fs, Encoding.UTF8))
                        return SanitizeLog(TailLines(r.ReadToEnd(), lines), privateValues);
                }
            }
            catch { return string.Empty; }
        }

        /// <summary>Report data, read on the main thread.</summary>
        public class CrashReport
        {
            /// <summary>BugSplat database (null: not sent to BugSplat).</summary>
            public string Database { get; set; }
            /// <summary>HTTPS address of the mod's server (null: none).</summary>
            public string Endpoint { get; set; }
            /// <summary>Application name: the mod's name (crash_reports.json ModName).</summary>
            public string AppName { get; set; } = APP_NAME;
            /// <summary>Version of the mod (SetModVersion), else the ModLib version.</summary>
            public string AppVersion { get; set; }
            /// <summary>Anonymous random id of the player.</summary>
            public string User { get; set; }
            /// <summary>One line: exception type and message.</summary>
            public string Description { get; set; }
            /// <summary>Exception.ToString() (Callstack.txt).</summary>
            public string Callstack { get; set; }
            /// <summary>Last lines of the mod log, sanitized (log.txt; none when empty).</summary>
            public string Log { get; set; }
            /// <summary>Context: mod id, caller, game version, loaded mods, language.</summary>
            public Dictionary<string, string> Attributes { get; set; } = new Dictionary<string, string>();
        }

        /// <summary>The uploaded zip (UTF-8 texts): Callstack.txt with the exception, log.txt with the log when not empty.</summary>
        public static byte[] BuildZip(string callstack, string log = null)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    void Add(string name, string text)
                    {
                        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                        using (var w = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                            w.Write(text ?? string.Empty);
                    }
                    Add(CALLSTACK_FILE, callstack);
                    if (!string.IsNullOrEmpty(log))
                        Add(LOG_FILE, log);
                }
                return ms.ToArray();
            }
        }

        /// <summary>URL of step 1 (asks BugSplat for the presigned upload URL).</summary>
        public static string GetUploadUrlRequest(CrashReport r, int zipSize)
        {
            return $"{GetServerUrl(r.Database)}/api/getCrashUploadUrl" +
                $"?database={Uri.EscapeDataString(r.Database)}" +
                $"&appName={Uri.EscapeDataString(r.AppName ?? string.Empty)}" +
                $"&appVersion={Uri.EscapeDataString(r.AppVersion ?? string.Empty)}" +
                $"&crashPostSize={zipSize}";
        }

        /// <summary>Fields of step 3 (commitS3CrashUpload), in the order of BugSplat's client.</summary>
        public static List<KeyValuePair<string, string>> GetCommitFields(CrashReport r, string s3Key, string md5)
        {
            return new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("database", r.Database),
                new KeyValuePair<string, string>("appName", r.AppName ?? string.Empty),
                new KeyValuePair<string, string>("appVersion", r.AppVersion ?? string.Empty),
                new KeyValuePair<string, string>("description", r.Description ?? string.Empty),
                new KeyValuePair<string, string>("user", r.User ?? string.Empty),
                new KeyValuePair<string, string>("crashTypeId", DOTNET_CRASH_TYPE_ID.ToString()),
                new KeyValuePair<string, string>("s3Key", s3Key),
                new KeyValuePair<string, string>("md5", md5 ?? string.Empty),
                new KeyValuePair<string, string>("attributes", JsonConvert.SerializeObject(r.Attributes ?? new Dictionary<string, string>())),
            };
        }

        /// <summary>The "url" of the getCrashUploadUrl answer; throws with BugSplat's "message" when missing.</summary>
        public static string ParseUploadUrl(string json)
        {
            var o = JObject.Parse(json);
            var url = o.Value<string>("url");
            if (string.IsNullOrEmpty(url))
                throw new InvalidOperationException($"no upload url: {o.Value<string>("message") ?? json}");
            return url;
        }

        /// <summary>Version of the JSON sent to an Endpoint.</summary>
        public const int ENDPOINT_PAYLOAD_VERSION = 1;

        /// <summary>
        /// The JSON POSTed to an Endpoint: {"v":1, "modId", "appName", "appVersion", "user" (anonymous random id),
        /// "description", "callstack", "log", "attributes": {modId, modLibVersion, caller, gameVersion, mods, language},
        /// "time" (unix seconds, UTC)}.
        /// </summary>
        public static string BuildEndpointPayload(CrashReport r, long? time = null)
        {
            var attributes = r.Attributes ?? new Dictionary<string, string>();
            return JsonConvert.SerializeObject(new Dictionary<string, object>
            {
                ["v"] = ENDPOINT_PAYLOAD_VERSION,
                ["modId"] = attributes.TryGetValue("modId", out var id) ? id : string.Empty,
                ["appName"] = r.AppName ?? string.Empty,
                ["appVersion"] = r.AppVersion ?? string.Empty,
                ["user"] = r.User ?? string.Empty,
                ["description"] = r.Description ?? string.Empty,
                ["callstack"] = r.Callstack ?? string.Empty,
                ["log"] = r.Log ?? string.Empty,
                ["attributes"] = attributes,
                ["time"] = time ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            });
        }

        /// <summary>
        /// Sends a report to every place of its mod (BugSplat, Endpoint). "sent" when every one received it, else the
        /// errors ("bugsplat: error: ..." / "endpoint: error: ..."). Never throws.
        /// </summary>
        public static async Task<string> SendAllAsync(CrashReport r)
        {
            var results = new List<string>();
            if (IsValidDatabase(r.Database)) results.Add("bugsplat: " + await SendAsync(r).ConfigureAwait(false));
            if (IsValidEndpoint(r.Endpoint)) results.Add("endpoint: " + await SendEndpointAsync(r).ConfigureAwait(false));
            if (results.Count == 0) return "error: no place to send";
            return results.All(x => x.EndsWith(": sent")) ? "sent" : string.Join("; ", results.Where(x => !x.EndsWith(": sent")));
        }

        /// <summary>
        /// Uploads a report to the Endpoint of its mod: one POST of BuildEndpointPayload (application/json, no redirect
        /// followed: a POST is not sent on), one retry after a network error or a 5xx (none after a 4xx: 413 too big, 429
        /// too many...). "sent" (any 2xx) or "error: ...", never throws.
        /// </summary>
        public static async Task<string> SendEndpointAsync(CrashReport r)
        {
            var payload = BuildEndpointPayload(r);
            var target = string.IsNullOrEmpty(EndpointOverride) ? r.Endpoint : EndpointOverride;
            var result = await SendEndpointOnceAsync(target, payload).ConfigureAwait(false);
            //a 4xx is the answer of the server (too big, refused, too many): not sent again
            if (result != "sent" && !IsClientError(result))
            {
                try { MelonLogger.Warning($"[CrashReport] endpoint: first try failed, retrying: {result}"); } catch { /*no MelonLoader (unit tests)*/ }
                await Task.Delay(2000).ConfigureAwait(false);
                var retry = await SendEndpointOnceAsync(target, payload).ConfigureAwait(false);
                result = retry == "sent" ? "sent" : $"{retry} (first try: {result})";
            }
            return result;
        }

        /// <summary>A result "error: 4xx ..." (the server refused the report): no retry.</summary>
        public static bool IsClientError(string result) => Regex.IsMatch(result ?? string.Empty, @"^error: 4\d\d\b");

        private static async Task<string> SendEndpointOnceAsync(string endpoint, string payload)
        {
            try
            {
                if (!IsValidEndpoint(endpoint)) return "error: not an https address";
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) })
                {
                    client.DefaultRequestHeaders.ConnectionClose = true;
                    //the versions are in the payload (attributes.modLibVersion)
                    client.DefaultRequestHeaders.UserAgent.ParseAdd(APP_NAME);
                    using (var content = new StringContent(payload, new UTF8Encoding(false), "application/json"))
                    {
                        var res = await client.PostAsync(endpoint.Trim(), content).ConfigureAwait(false);
                        if (!res.IsSuccessStatusCode)
                            return $"error: {(int)res.StatusCode} {TailLines(await res.Content.ReadAsStringAsync().ConfigureAwait(false), 3, 300)}";
                    }
                }
                return "sent";
            }
            catch (Exception ex)
            {
                var inner = ex;
                while (inner.InnerException != null) inner = inner.InnerException;
                return $"error: {ex.Message}{(inner != ex ? $" ({inner.GetType().Name}: {inner.Message})" : string.Empty)}";
            }
        }

        /// <summary>
        /// Uploads a report (3 requests). Returns "sent" or "error: ...", never throws. No game object is used: it runs
        /// on a worker thread (and in the unit tests).
        /// </summary>
        public static async Task<string> SendAsync(CrashReport r)
        {
            //one retry: a network glitch must not lose the report (the game's Mono HttpClient also fails in
            //WebConnectionStream.EndWrite when the answer comes before it completed the write of the body: seen with a
            //local server only, TT-06)
            var result = await SendOnceAsync(r).ConfigureAwait(false);
            LastFirstTryError = result == "sent" ? string.Empty : result;
            if (result != "sent")
            {
                MelonLogger.Warning($"[CrashReport] first try failed, retrying: {result}");
                await Task.Delay(2000).ConfigureAwait(false);
                var retry = await SendOnceAsync(r).ConfigureAwait(false);
                result = retry == "sent" ? "sent" : $"{retry} (first try: {result})";
            }
            return result;
        }

        private static async Task<string> SendOnceAsync(CrashReport r)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var zip = BuildZip(r.Callstack, r.Log);
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) })
                {
                    //a new connection per request (3 requests to 2 hosts: nothing to gain from a pooled one)
                    client.DefaultRequestHeaders.ConnectionClose = true;
                    //1. presigned upload url
                    var res1 = await client.GetAsync(GetUploadUrlRequest(r, zip.Length)).ConfigureAwait(false);
                    var body1 = await res1.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!res1.IsSuccessStatusCode)
                        throw new HttpRequestException($"getCrashUploadUrl {(int)res1.StatusCode}: {body1}");
                    var uploadUrl = ParseUploadUrl(body1);

                    //2. zip -> S3
                    var put = new HttpRequestMessage(HttpMethod.Put, uploadUrl) { Content = new ByteArrayContent(zip) };
                    put.Headers.Accept.ParseAdd("application/octet-stream");
                    var res2 = await client.SendAsync(put).ConfigureAwait(false);
                    if (!res2.IsSuccessStatusCode)
                        throw new HttpRequestException($"upload {(int)res2.StatusCode}");
                    var md5 = res2.Headers.TryGetValues("ETag", out var etags) ? etags.FirstOrDefault()?.Trim('"') : string.Empty;

                    //3. commit
                    using (var form = new MultipartFormDataContent())
                    {
                        foreach (var f in GetCommitFields(r, uploadUrl, md5))
                            form.Add(new StringContent(f.Value, Encoding.UTF8), f.Key);
                        var res3 = await client.PostAsync($"{GetServerUrl(r.Database)}/api/commitS3CrashUpload", form).ConfigureAwait(false);
                        if (!res3.IsSuccessStatusCode)
                            throw new HttpRequestException($"commitS3CrashUpload {(int)res3.StatusCode}: {await res3.Content.ReadAsStringAsync().ConfigureAwait(false)}");
                    }
                }
                return "sent";
            }
            catch (Exception ex)
            {
                //where it failed: the innermost exception and its first frames (the message alone is often generic)
                var inner = ex;
                while (inner.InnerException != null) inner = inner.InnerException;
                var at = string.Join(" < ", (inner.StackTrace ?? string.Empty).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Take(3));
                return $"error: {ex.Message}{(inner != ex ? $" ({inner.GetType().Name}: {inner.Message})" : string.Empty)} [{at}]";
            }
        }
    }
}
