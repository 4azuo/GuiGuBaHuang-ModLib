using ModLib.Mod;
using ModLib.Object;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// An account of the player on a website, declared by the mod that uses it (2.4.8; ModLib names no website): its name,
    /// the address of its API, its sign-in client and headers. ModLib makes the link with the device sign-in of the website
    /// (POST device, the player allows the code on its /link page in the browser, POST device/token), keeps the keys
    /// (encrypted with Windows DPAPI for the current Windows user, in the global cache of ModLib, one entry per website id),
    /// changes them when old (POST device/refresh: an access token and a refresh token used once) and makes the calls of
    /// the mods (<see cref="PostJson"/>). The player never types a password or a token in the game.
    /// <para>
    /// Declared once by the mods that use it: <c>WebAccount.Register(new WebAccount { Id = "mysite", Name = ..., ApiBase = ...,
    /// ClientId = ... })</c>; a second declaration of the same id answers the first one, so the mods share one link. A mod
    /// links the account when the player uses one of its features that needs it (<see cref="RequireLink(LinkRequest)"/>:
    /// no window of the game) and may show the account page in the Websites window (<see cref="OpenWindow"/>).
    /// </para>
    /// </summary>
    public class WebAccount
    {
        // ------------------------------------------------------------------ declaration (set by the mod)

        /// <summary>Unique id of the website (the key of its keys in the global cache, the id of its page): "mysite".</summary>
        public string Id { get; set; }
        /// <summary>Its name, shown to the player (called each time: translated texts of the mod).</summary>
        public Func<string> Name { get; set; }
        /// <summary>A few words about the website on its account page (null: none).</summary>
        public Func<string> Intro { get; set; }
        /// <summary>The address of its API, before the paths below (e.g. "https://example.com/api/integrate"); empty: the
        /// website is not open yet (no call, no link).</summary>
        public string ApiBase { get; set; } = string.Empty;
        /// <summary>An environment variable that replaces ApiBase when set (development server); null: none.</summary>
        public string ApiBaseEnv { get; set; }
        /// <summary>The sign-in client of the website (its id of the game).</summary>
        public string ClientId { get; set; }
        /// <summary>The version sent after the client id ("&lt;client&gt;@&lt;version&gt;"; default: the version of ModLib).</summary>
        public string ClientVersion { get; set; }
        /// <summary>The header of the client on every call (null: none).</summary>
        public string ClientHeaderName { get; set; } = "X-Client";
        /// <summary>The header naming the mod that calls (PostJson modClient; null: none).</summary>
        public string ModHeaderName { get; set; } = "X-Mod";
        /// <summary>The paths of the device sign-in and of the sign-out, after ApiBase.</summary>
        public string DevicePath { get; set; } = "device";
        public string TokenPath { get; set; } = "device/token";
        public string RefreshPath { get; set; } = "device/refresh";
        public string SignOutPath { get; set; } = "account/signout";
        /// <summary>The keys are changed once they are this old.</summary>
        public double RefreshAfterHours { get; set; } = 20;
        /// <summary>Timeout of a call (ms).</summary>
        public int TimeoutMs { get; set; } = 15000;
        /// <summary>Order of its page in the Websites window (smaller first).</summary>
        public int Order { get; set; }
        /// <summary>The keys of the one website of ModLib 2.4.6 - 2.4.7 (ModTitleEvent.WebsiteAuth) are this account's: taken
        /// over once, so a player linked before does not link again.</summary>
        public bool TakesOldKeys { get; set; }

        // ------------------------------------------------------------------ texts (ModLib localText, the name of the website in {0})

        public const string TXT_DEFAULT_NAME = "libtxt999990104";
        public const string TXT_DEFAULT_INTRO = "libtxt999990105";
        public const string TXT_NOT_LINKED = "libtxt999990106";
        public const string TXT_LINKED = "libtxt999990107";
        public const string TXT_LINK = "libtxt999990108";
        public const string TXT_CHANGE = "libtxt999990109";
        public const string TXT_CANCEL = "libtxt999990110";
        public const string TXT_SIGN_OUT = "libtxt999990111";
        public const string TXT_WAITING = "libtxt999990112";
        public const string TXT_SYNC_ON = "libtxt999990113";
        public const string TXT_SAFETY = "libtxt999990114";
        public const string TXT_STARTING = "libtxt999990115";
        public const string TXT_ERR_DENIED = "libtxt999990116";
        public const string TXT_ERR_EXPIRED = "libtxt999990117";
        public const string TXT_ERR_NO_ANSWER = "libtxt999990118";
        public const string TXT_ERR_NOT_OPEN = "libtxt999990119";
        public const string TXT_ERR_SIGNED_OUT = "libtxt999990120";
        public const string TXT_ERR_OTHER = "libtxt999990121";
        public const string TXT_TIP_BROWSER = "libtxt999990124";
        public const string TXT_TIP_LINKED = "libtxt999990125";

        // ------------------------------------------------------------------ registry

        private static readonly List<WebAccount> _accounts = new List<WebAccount>();

        /// <summary>
        /// Declares a website account (once per id; no game type touched: safe in a static field). Its page is added to the
        /// Websites window when the window lists the websites. A second declaration of the same id answers the first account
        /// (the mods share it). Null: no id.
        /// </summary>
        public static WebAccount Register(WebAccount account)
        {
            if (account == null || string.IsNullOrWhiteSpace(account.Id)) return null;
            lock (_accounts)
            {
                var known = _accounts.FirstOrDefault(x => x.Id == account.Id);
                if (known != null) return known;
                _accounts.Add(account);
            }
            return account;
        }

        /// <summary>A declared account (null: none).</summary>
        public static WebAccount Get(string id)
        {
            lock (_accounts) return _accounts.FirstOrDefault(x => x.Id == id);
        }

        /// <summary>The declared accounts.</summary>
        public static List<WebAccount> All()
        {
            lock (_accounts) return _accounts.ToList();
        }

        // ------------------------------------------------------------------ objects

        /// <summary>The answer of a call: the HTTP status (0: no answer or no call), the body (null: none), its "error".</summary>
        public class Reply
        {
            public int Status { get; set; }
            public string Body { get; set; }
            public string Error { get; set; }
        }

        /// <summary>The keys of the account (kept encrypted, never shown).</summary>
        public class Auth
        {
            public string Access { get; set; }
            public string Refresh { get; set; }
            /// <summary>Unix ms: when they were given.</summary>
            public long IssuedAt { get; set; }
            /// <summary>Unix ms: the end of the access token.</summary>
            public long ExpiresAt { get; set; }

            /// <summary>Old enough to be changed (<paramref name="hours"/> old), or over.</summary>
            public bool NeedsRefresh(long now, double hours = 20) => now - IssuedAt >= (long)(hours * 3600 * 1000) || now >= ExpiresAt;
        }

        //what is kept, encrypted, in the global cache (ModTitleEvent.WebAccounts)
        private class Stored
        {
            public Auth Auth { get; set; }
            public string User { get; set; }
        }

        public enum LinkState { Idle, Starting, Waiting, Failed }

        /// <summary>
        /// What a mod gives when one of its features needs the account (<see cref="RequireLink(LinkRequest)"/>): the page of
        /// the website to show once linked and what to do at each step. ModLib only makes the link; what the player is told
        /// is the mod's choice (a default tip of the game when a callback is not given).
        /// </summary>
        public class LinkRequest
        {
            /// <summary>A page of the website shown once linked (a path such as "/characters"), added to the /link page as
            /// next=...; null: the website's own page after a link.</summary>
            public string Next { get; set; }
            /// <summary>The /link page opened in the browser by ModLib (false: the mod opens or shows <c>url</c> in OnWaiting).</summary>
            public bool OpenBrowser { get; set; } = true;
            /// <summary>The link waits for the player: the page (with the code and next) and the code; null: a default tip.</summary>
            public Action<string, string> OnWaiting { get; set; }
            /// <summary>Linked (now, or already): the username, on the main thread; where the feature goes on.</summary>
            public Action<string> OnLinked { get; set; }
            /// <summary>Not linked: the text key of the reason (TXT_ERR_*, or <see cref="REASON_STOPPED"/>); null: a default tip.</summary>
            public Action<string> OnFailed { get; set; }
            /// <summary>A default tip once linked (false: none).</summary>
            public bool TipWhenLinked { get; set; } = true;
        }

        /// <summary>The reason given to OnFailed when the link stopped without an answer (cancelled, the page left).</summary>
        public const string REASON_STOPPED = "stopped";

        // ------------------------------------------------------------------ state

        private readonly object _lock = new object();
        private readonly object _refreshLock = new object();
        private Auth _auth;
        private string _user;
        private bool _authLoaded;
        private bool _testSession;
        private int _linkGen;
        private volatile bool _openBrowser;

        /// <summary>Tests: another address of the API (null: none).</summary>
        public string ApiBaseOverride { get; set; }

        /// <summary>The state of the link being made.</summary>
        public LinkState State { get; private set; }
        public string UserCode { get; private set; }
        public string VerifyUrl { get; private set; }
        public string VerifyUrlComplete { get; private set; }

        /// <summary>The text key of the last problem (failed link, account signed out by the website); null: none.</summary>
        public string ProblemKey { get; private set; }

        private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>Its name now (the default text when the mod gave none).</summary>
        public string DisplayName()
        {
            try { var n = Name?.Invoke(); if (!string.IsNullOrEmpty(n)) return n; }
            catch (Exception ex) { DebugHelper.WriteLine(ex); }
            return GameTool.LS(TXT_DEFAULT_NAME);
        }

        //a text of ModLib with the name of the website in {0} (and more values after)
        private string T(string key, params object[] values) =>
            string.Format(GameTool.LS(key), new object[] { DisplayName() }.Concat(values ?? new object[0]).ToArray());

        /// <summary>The address of the API now (the override of the tests, the environment variable, the declaration).</summary>
        public string BaseUrl()
        {
            var v = ApiBaseOverride;
            if (string.IsNullOrWhiteSpace(v) && !string.IsNullOrEmpty(ApiBaseEnv))
            {
                try { v = Environment.GetEnvironmentVariable(ApiBaseEnv); } catch { v = null; }
            }
            if (string.IsNullOrWhiteSpace(v)) v = ApiBase;
            return (v ?? string.Empty).Trim().TrimEnd('/');
        }

        /// <summary>The website can be called (an address given).</summary>
        public bool IsOpen => BaseUrl().Length > 0;

        /// <summary>The value of the client header ("&lt;client&gt;@&lt;version&gt;").</summary>
        public string ClientHeader => (ClientId ?? string.Empty) + "@" + (string.IsNullOrEmpty(ClientVersion) ? ModLibVersion() : ClientVersion);

        //the version of ModLib (a game object: read only when the mod gave no ClientVersion)
        private static string ModLibVersion() => ModMaster.ModObj?.Version ?? "0";

        /// <summary>The username of the linked account ("" when not linked).</summary>
        public string Username => IsLinked ? (_user ?? string.Empty) : string.Empty;

        /// <summary>An account is linked.</summary>
        public bool IsLinked => GetAuth() != null;

        /// <summary>Calls allowed by the player (off: no call; a mod can still show or copy what it would send).</summary>
        public bool SyncOn
        {
            get
            {
                var off = ModTitleEvent.Instance?.WebAccountsSyncOff;
                return off == null || !off.Contains(Id);
            }
        }

        /// <summary>A call can be made: on, the website open, an account linked.</summary>
        public bool CanSync => SyncOn && IsOpen && IsLinked;

        // ------------------------------------------------------------------ keys

        /// <summary>The keys (read once from the global cache; the keys of ModLib 2.4.6 - 2.4.7 taken over when declared so).</summary>
        public Auth GetAuth()
        {
            lock (_lock)
            {
                if (!_authLoaded)
                {
                    _authLoaded = true;
                    var cache = ModTitleEvent.Instance;
                    string stored = null;
                    if (cache?.WebAccounts != null) cache.WebAccounts.TryGetValue(Id, out stored);
                    if (!string.IsNullOrEmpty(stored))
                    {
                        try
                        {
                            var s = JsonConvert.DeserializeObject<Stored>(Unprotect(stored));
                            _auth = s?.Auth;
                            _user = s?.User ?? string.Empty;
                        }
                        catch (Exception ex)
                        {
                            // another Windows user, or a copied file: not readable here
                            DebugHelper.WriteLine($"Website account {Id}: the stored keys cannot be read ({ex.Message}): link again");
                            _auth = null;
                        }
                    }
                    else if (TakesOldKeys && cache != null && !string.IsNullOrEmpty(cache.WebsiteAuth))
                    {
                        try
                        {
                            _auth = JsonConvert.DeserializeObject<Auth>(Unprotect(cache.WebsiteAuth));
                            _user = cache.WebsiteUser ?? string.Empty;
                            if (!cache.WebsiteSyncOn) SetSyncOn(false);
                            DebugHelper.WriteLine($"Website account {Id}: the keys of ModLib 2.4.7 taken over");
                        }
                        catch (Exception ex) { DebugHelper.WriteLine($"Website account {Id}: the old keys cannot be read ({ex.Message})"); _auth = null; }
                        cache.WebsiteAuth = string.Empty;
                        cache.WebsiteUser = string.Empty;
                        Save(cache);
                    }
                }
                return _auth;
            }
        }

        //new keys (null: signed out), written now, encrypted
        private void SetAuth(Auth auth, string username)
        {
            lock (_lock)
            {
                _authLoaded = true;
                _auth = auth;
                _user = auth == null ? string.Empty : (username ?? _user ?? string.Empty);
                if (_testSession) return;
                Save(ModTitleEvent.Instance);
            }
            DebugHelper.WriteLine(auth == null ? $"Website account {Id}: signed out" : $"Website account {Id}: keys changed (account {username})");
        }

        private void Save(ModTitleEvent cache)
        {
            if (cache == null) return;
            if (cache.WebAccounts == null) cache.WebAccounts = new Dictionary<string, string>();
            cache.WebAccounts.Remove(Id);
            if (_auth != null)
            {
                try { cache.WebAccounts[Id] = Protect(JsonConvert.SerializeObject(new Stored { Auth = _auth, User = _user })); }
                catch (Exception ex) { DebugHelper.WriteLine($"Website account {Id}: the keys are kept for this session only ({ex.Message})"); }
            }
            CacheHelper.SaveGlobalCache(cache);
        }

        /// <summary>The sync on / off of the player, saved now.</summary>
        public void SetSyncOn(bool on)
        {
            var cache = ModTitleEvent.Instance;
            if (cache == null || SyncOn == on) return;
            if (cache.WebAccountsSyncOff == null) cache.WebAccountsSyncOff = new List<string>();
            if (on) cache.WebAccountsSyncOff.Remove(Id);
            else cache.WebAccountsSyncOff.Add(Id);
            CacheHelper.SaveGlobalCache(cache);
            DebugHelper.WriteLine($"Website account {Id}: sync {(on ? "on" : "off")}");
        }

        /// <summary>Tests: a session with an access token, in memory only (nothing saved, no refresh).</summary>
        public void SetTestSession(string apiBase, string accessToken, string username = "test")
        {
            lock (_lock)
            {
                _testSession = true;
                ApiBaseOverride = apiBase;
                var now = Now();
                _authLoaded = true;
                _user = username;
                _auth = new Auth { Access = accessToken, Refresh = string.Empty, IssuedAt = now, ExpiresAt = now + 24L * 3600 * 1000 };
            }
        }

        /// <summary>Tests: back to the stored keys.</summary>
        public void ClearTestSession()
        {
            lock (_lock)
            {
                _testSession = false;
                ApiBaseOverride = null;
                _authLoaded = false;
                _auth = null;
                _user = null;
            }
        }

        /// <summary>The keys of a token answer (device/token, device/refresh); null: not one.</summary>
        public static Auth ReadTokenReply(string body, out string username)
        {
            username = null;
            if (string.IsNullOrEmpty(body)) return null;
            var o = JObject.Parse(body);
            var access = (string)o["access_token"];
            var refresh = (string)o["refresh_token"];
            if (string.IsNullOrEmpty(access)) return null;
            username = (string)o["user"]?["username"];
            var expiresIn = (long?)o["expires_in"] ?? 86400;
            var now = Now();
            return new Auth { Access = access, Refresh = refresh ?? string.Empty, IssuedAt = now, ExpiresAt = now + expiresIn * 1000 };
        }

        /// <summary>
        /// Changes the keys when they are old (blocking). False: no keys any more, or no answer (the old ones kept).
        /// One refresh at a time: a refresh token is used once, a second use makes the website sign the account out.
        /// </summary>
        public bool EnsureFresh()
        {
            var auth = GetAuth();
            if (auth == null) return false;
            if (_testSession || !auth.NeedsRefresh(Now(), RefreshAfterHours)) return true;
            return Refresh(auth);
        }

        private bool Refresh(Auth used)
        {
            lock (_refreshLock)
            {
                var current = GetAuth();
                if (current == null) return false;
                if (!ReferenceEquals(current, used)) return true; // changed by another call meanwhile
                if (string.IsNullOrEmpty(current.Refresh)) return false;
                var r = Send(RefreshPath, JsonConvert.SerializeObject(new { refresh_token = current.Refresh }), null, null);
                if (r.Status == 200)
                {
                    var next = ReadTokenReply(r.Body, out var user);
                    if (next != null)
                    {
                        SetAuth(next, user ?? _user);
                        return true;
                    }
                }
                if (r.Status == 400 || r.Status == 401)
                {
                    // token_reused, invalid_grant: taken back by the website (or used twice): link again
                    DebugHelper.WriteLine($"Website account {Id}: the keys were refused ({r.Error ?? r.Status.ToString()})");
                    ProblemKey = TXT_ERR_SIGNED_OUT;
                    SetAuth(null, null);
                }
                return false;
            }
        }

        /// <summary>The keys changed now on a thread when they are old (e.g. on the title screen).</summary>
        public void RefreshOnStart()
        {
            var auth = GetAuth();
            if (auth == null || !IsOpen || !auth.NeedsRefresh(Now(), RefreshAfterHours)) return;
            Task.Run(() =>
            {
                try { EnsureFresh(); }
                catch (Exception ex) { DebugHelper.WriteLine(ex); }
            });
        }

        // ------------------------------------------------------------------ calls

        /// <summary>
        /// POST of a JSON body to the API + <paramref name="path"/> as the player, for the mod <paramref name="modClient"/>
        /// (the mod header: the website checks its permissions). The keys are changed first when old, and once more on 401
        /// token_expired. Blocking: call it on a thread (Task.Run) and apply the reply on the main thread. Status 0: no
        /// answer, or no call (CanSync false).
        /// </summary>
        public Reply PostJson(string path, string json, string modClient = null) => CallJson("POST", path, json, modClient);

        /// <summary>GET of <paramref name="path"/> as the player (2.4.8; as PostJson: blocking, on a thread).</summary>
        public Reply GetJson(string path, string modClient = null) => CallJson("GET", path, null, modClient);

        /// <summary>PATCH of a JSON body as the player (2.4.8; as PostJson).</summary>
        public Reply PatchJson(string path, string json, string modClient = null) => CallJson("PATCH", path, json, modClient);

        /// <summary>DELETE of <paramref name="path"/> as the player (2.4.8; as PostJson).</summary>
        public Reply DeleteJson(string path, string modClient = null) => CallJson("DELETE", path, null, modClient);

        /// <summary>
        /// A call of the API as the player with the HTTP <paramref name="method"/> (GET, POST, PUT, PATCH, DELETE) and a JSON
        /// body (null: none; GET never sends one): the keys changed when old, and once more on 401 token_expired. Blocking.
        /// </summary>
        public Reply CallJson(string method, string path, string json, string modClient = null) => Call(method, path, json, null, null, modClient);

        /// <summary>
        /// A call of the API as the player with a body of bytes (an image, a file: PUT image/png...), as CallJson (keys
        /// changed when old, once more on 401 token_expired; blocking: on a thread). 2.4.8.
        /// </summary>
        public Reply CallBytes(string method, string path, byte[] body, string contentType, string modClient = null) =>
            Call(method, path, null, body ?? new byte[0], string.IsNullOrEmpty(contentType) ? "application/octet-stream" : contentType, modClient);

        private Reply Call(string method, string path, string json, byte[] raw, string contentType, string modClient)
        {
            if (!CanSync || !EnsureFresh()) return new Reply();
            var auth = GetAuth();
            if (auth == null) return new Reply();
            var r = Send(path, json, auth.Access, modClient, method, raw, contentType);
            if (r.Status == 401 && r.Error == "token_expired" && Refresh(auth) && GetAuth() is Auth next)
                r = Send(path, json, next.Access, modClient, method, raw, contentType);
            else if (r.Status == 401 && !_testSession)
            {
                DebugHelper.WriteLine($"Website account {Id}: the account was signed out by the website ({r.Error})");
                ProblemKey = TXT_ERR_SIGNED_OUT;
                SetAuth(null, null);
            }
            return r;
        }

        /// <summary>One call (no refresh; POST by default): the client header, the token when given.</summary>
        private Reply Send(string path, string json, string bearer, string modClient, string method = "POST", byte[] raw = null, string contentType = null)
        {
            var url = BaseUrl() + "/" + (path ?? string.Empty).TrimStart('/');
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = string.IsNullOrEmpty(method) ? "POST" : method.ToUpperInvariant();
                req.Timeout = TimeoutMs;
                if (!string.IsNullOrEmpty(ClientHeaderName)) req.Headers[ClientHeaderName] = ClientHeader;
                if (!string.IsNullOrEmpty(modClient) && !string.IsNullOrEmpty(ModHeaderName)) req.Headers[ModHeaderName] = modClient;
                if (!string.IsNullOrEmpty(bearer)) req.Headers["Authorization"] = "Bearer " + bearer;
                if (raw != null && req.Method != "GET" && req.Method != "HEAD")
                {
                    req.ContentType = contentType;
                    req.ContentLength = raw.Length;
                    using (var s = req.GetRequestStream()) s.Write(raw, 0, raw.Length);
                }
                else if (req.Method != "GET" && req.Method != "HEAD" && (json != null || req.Method == "POST"))
                {
                    req.ContentType = "application/json";
                    var bytes = Encoding.UTF8.GetBytes(json ?? "{}");
                    using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                }
                HttpWebResponse res;
                try { res = (HttpWebResponse)req.GetResponse(); }
                catch (WebException wex) when (wex.Response is HttpWebResponse hr) { res = hr; }
                using (res)
                using (var reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                {
                    var reply = new Reply { Status = (int)res.StatusCode, Body = reader.ReadToEnd() };
                    reply.Error = ReadError(reply.Body);
                    return reply;
                }
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"Website account {Id}: no answer from {url}: {ex.Message}");
                return new Reply();
            }
        }

        /// <summary>The "error" of a JSON answer (null: none).</summary>
        public static string ReadError(string body)
        {
            if (string.IsNullOrEmpty(body) || body.TrimStart()[0] != '{') return null;
            try { return (string)JObject.Parse(body)["error"]; }
            catch { return null; }
        }

        // ------------------------------------------------------------------ link (device sign-in)

        /// <summary>Starts a link: a code from the website, its /link page opened in the browser, then waits for the player.</summary>
        public void StartLink()
        {
            ProblemKey = null;
            if (!IsOpen)
            {
                State = LinkState.Failed;
                ProblemKey = TXT_ERR_NOT_OPEN;
                return;
            }
            var gen = Interlocked.Increment(ref _linkGen);
            UserCode = VerifyUrl = VerifyUrlComplete = null;
            State = LinkState.Starting;
            Task.Run(() =>
            {
                try { RunLink(gen); }
                catch (Exception ex)
                {
                    DebugHelper.WriteLine(ex);
                    FailLink(gen, TXT_ERR_NO_ANSWER);
                }
            });
        }

        /// <summary>Stops a link being made (the code on the website runs out by itself).</summary>
        public void CancelLink()
        {
            Interlocked.Increment(ref _linkGen);
            if (State != LinkState.Failed) State = LinkState.Idle;
            UserCode = VerifyUrl = VerifyUrlComplete = null;
        }

        private bool Current(int gen) => Volatile.Read(ref _linkGen) == gen;

        private void FailLink(int gen, string key)
        {
            if (!Current(gen)) return;
            ProblemKey = key;
            State = LinkState.Failed;
            UserCode = null;
        }

        private void RunLink(int gen)
        {
            var start = Send(DevicePath, "{}", null, null);
            if (!Current(gen)) return;
            if (start.Status != 200 && start.Status != 201)
            {
                DebugHelper.WriteLine($"Website account {Id}: no link code (HTTP {start.Status} {start.Error})");
                FailLink(gen, start.Status == 0 ? TXT_ERR_NO_ANSWER : TXT_ERR_OTHER);
                return;
            }
            var o = JObject.Parse(start.Body);
            var deviceCode = (string)o["device_code"];
            var interval = Math.Max(1, (int?)o["interval"] ?? 5);
            var deadline = DateTime.UtcNow.AddSeconds((int?)o["expires_in"] ?? 600);
            UserCode = (string)o["user_code"];
            VerifyUrl = (string)o["verification_uri"];
            VerifyUrlComplete = (string)o["verification_uri_complete"] ?? VerifyUrl;
            State = LinkState.Waiting;
            _openBrowser = true;
            DebugHelper.WriteLine($"Website account {Id}: link code {UserCode}, waiting for the player");
            while (Current(gen) && DateTime.UtcNow < deadline)
            {
                for (var waited = 0; waited < interval * 1000 && Current(gen); waited += 250)
                    Thread.Sleep(250);
                if (!Current(gen)) return;
                var t = Send(TokenPath, JsonConvert.SerializeObject(new { device_code = deviceCode }), null, null);
                if (!Current(gen)) return;
                if (t.Status == 200)
                {
                    var auth = ReadTokenReply(t.Body, out var user);
                    if (auth == null) { FailLink(gen, TXT_ERR_OTHER); return; }
                    var old = GetAuth();
                    SetAuth(auth, user);
                    if (old != null && !_testSession) SignOutOnWebsite(old);
                    UserCode = null;
                    State = LinkState.Idle;
                    return;
                }
                switch (t.Error)
                {
                    case "authorization_pending": break;
                    case "slow_down": interval += 5; break;
                    case "access_denied": FailLink(gen, TXT_ERR_DENIED); return;
                    case "expired_token": FailLink(gen, TXT_ERR_EXPIRED); return;
                    default:
                        if (t.Status != 0) { DebugHelper.WriteLine($"Website account {Id}: link refused (HTTP {t.Status} {t.Error})"); FailLink(gen, TXT_ERR_OTHER); return; }
                        break; // no answer this time: asked again
                }
            }
            FailLink(gen, TXT_ERR_EXPIRED);
        }

        /// <summary>Signs out here now, and on the website on a thread (its keys stop working there too).</summary>
        public void SignOut()
        {
            CancelLink();
            var auth = GetAuth();
            SetAuth(null, null);
            ProblemKey = null;
            State = LinkState.Idle;
            if (auth != null && !_testSession) SignOutOnWebsite(auth);
        }

        private void SignOutOnWebsite(Auth auth)
        {
            if (!IsOpen || string.IsNullOrEmpty(SignOutPath)) return;
            Task.Run(() =>
            {
                try
                {
                    var r = Send(SignOutPath, "{}", auth.Access, null);
                    if (r.Status == 401 && r.Error == "token_expired" && !string.IsNullOrEmpty(auth.Refresh))
                    {
                        var fresh = Send(RefreshPath, JsonConvert.SerializeObject(new { refresh_token = auth.Refresh }), null, null);
                        var next = fresh.Status == 200 ? ReadTokenReply(fresh.Body, out _) : null;
                        if (next != null) r = Send(SignOutPath, "{}", next.Access, null);
                    }
                    DebugHelper.WriteLine($"Website account {Id}: signed out on the website (HTTP {r.Status})");
                }
                catch (Exception ex) { DebugHelper.WriteLine(ex); }
            });
        }

        /// <summary>Change account: signed out, then a new link.</summary>
        public void ChangeAccount()
        {
            SignOut();
            StartLink();
        }

        // ------------------------------------------------------------------ link without a window

        //the requests waiting for the account, answered on the main thread
        private readonly List<LinkRequest> _waiting = new List<LinkRequest>();
        private TimerCoroutine _linkTimer;
        private bool _waitingTold;

        /// <summary>
        /// For a feature of a mod that needs the account, when the player uses it (call it from an action of the player,
        /// never from a monthly or background event: it opens the browser). Linked: OnLinked now, true. Not linked: a link
        /// starts without any window of the game (or joins the one being made): the /link page of the website (the player
        /// signs in or creates an account there and allows the code), OnWaiting, then OnLinked or OnFailed on the main
        /// thread; false. The website not open: OnFailed(TXT_ERR_NOT_OPEN), false.
        /// </summary>
        public bool RequireLink(LinkRequest request)
        {
            request = request ?? new LinkRequest();
            if (IsLinked)
            {
                Answer(request, true);
                return true;
            }
            if (!IsOpen)
            {
                Fail(request, TXT_ERR_NOT_OPEN);
                return false;
            }
            lock (_waiting) _waiting.Add(request);
            if (State == LinkState.Waiting)
                Wait(request); // a link already waits for the player: this request told too
            else if (State != LinkState.Starting)
            {
                _waitingTold = false;
                StartLink();
            }
            if (_linkTimer == null)
                _linkTimer = g.timer.Frame(ActionHelper.TracedIl2Action(WatchLink), 1, true);
            return false;
        }

        /// <summary>The short form: OnLinked without the username, the default tips.</summary>
        public bool RequireLink(Action onLinked) => RequireLink(new LinkRequest { OnLinked = onLinked == null ? (Action<string>)null : _ => onLinked() });

        /// <summary>The /link page of a code with the page to show next (pure: unit tests).</summary>
        public static string LinkPage(string verifyUrl, string next)
        {
            if (string.IsNullOrEmpty(verifyUrl) || string.IsNullOrWhiteSpace(next)) return verifyUrl;
            return verifyUrl + (verifyUrl.Contains("?") ? "&" : "?") + "next=" + Uri.EscapeDataString(next.Trim());
        }

        //every frame while a link of RequireLink is made: the requests told once the code is known, then answered
        private void WatchLink()
        {
            if (State == LinkState.Waiting && !_waitingTold)
            {
                _waitingTold = true;
                _openBrowser = false; // opened here, by the requests (each with its next page), not by the page
                List<LinkRequest> now;
                lock (_waiting) now = _waiting.ToList();
                foreach (var r in now) Wait(r);
            }
            if (State == LinkState.Starting || State == LinkState.Waiting)
                return;
            if (_linkTimer != null) { g.timer.Stop(_linkTimer); _linkTimer = null; }
            List<LinkRequest> done;
            lock (_waiting)
            {
                done = _waiting.ToList();
                _waiting.Clear();
            }
            var linked = IsLinked && State != LinkState.Failed;
            foreach (var r in done)
            {
                if (linked) Answer(r, false);
                else Fail(r, ProblemKey ?? REASON_STOPPED);
            }
        }

        //a request told that the link waits for the player (its page opened when asked)
        private void Wait(LinkRequest r)
        {
            var url = LinkPage(VerifyUrlComplete ?? VerifyUrl, r.Next);
            try
            {
                if (r.OpenBrowser) WebsiteHelper.OpenUrl(url);
                if (r.OnWaiting != null) r.OnWaiting(url, UserCode ?? string.Empty);
                else Tip(T(TXT_TIP_BROWSER, UserCode ?? string.Empty));
            }
            catch (Exception ex) { DebugHelper.WriteLine(ex); }
        }

        private void Answer(LinkRequest r, bool already)
        {
            try
            {
                if (!already && r.TipWhenLinked) Tip(T(TXT_TIP_LINKED, Username));
                r.OnLinked?.Invoke(Username);
            }
            catch (Exception ex) { DebugHelper.WriteLine(ex); }
        }

        private void Fail(LinkRequest r, string reasonKey)
        {
            try
            {
                if (r.OnFailed != null) r.OnFailed(reasonKey);
                else if (reasonKey != REASON_STOPPED) Tip(T(reasonKey));
            }
            catch (Exception ex) { DebugHelper.WriteLine(ex); }
        }

        //a tip of the game (a line that fades, no window)
        private void Tip(string text)
        {
            DebugHelper.WriteLine($"Website account {Id}: {text}");
            try { UITipItem.AddTip(text); }
            catch (Exception ex) { DebugHelper.WriteLine(ex); }
        }

        // ------------------------------------------------------------------ DPAPI

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DataBlob pDataIn, string szDataDescr, ref DataBlob pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr, ref DataBlob pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;
        //the entropy of the keys since ModLib 2.4.6 (kept: the keys stored then still read)
        private static readonly byte[] ENTROPY = Encoding.UTF8.GetBytes("ModLib.FouruWebsite.v1");

        /// <summary>Encrypts a text for the current Windows user (DPAPI): base64.</summary>
        public static string Protect(string text) => Convert.ToBase64String(Dpapi(Encoding.UTF8.GetBytes(text), true));

        /// <summary>Decrypts a text of <see cref="Protect"/> (throws when it is not readable by this Windows user).</summary>
        public static string Unprotect(string base64) => Encoding.UTF8.GetString(Dpapi(Convert.FromBase64String(base64), false));

        private static byte[] Dpapi(byte[] data, bool protect)
        {
            var input = new DataBlob();
            var entropy = new DataBlob();
            var output = new DataBlob();
            try
            {
                input.cbData = data.Length;
                input.pbData = Marshal.AllocHGlobal(data.Length);
                Marshal.Copy(data, 0, input.pbData, data.Length);
                entropy.cbData = ENTROPY.Length;
                entropy.pbData = Marshal.AllocHGlobal(ENTROPY.Length);
                Marshal.Copy(ENTROPY, 0, entropy.pbData, ENTROPY.Length);
                var ok = protect
                    ? CryptProtectData(ref input, "ModLib", ref entropy, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref output);
                if (!ok) throw new InvalidOperationException($"DPAPI error {Marshal.GetLastWin32Error()}");
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally
            {
                if (input.pbData != IntPtr.Zero) Marshal.FreeHGlobal(input.pbData);
                if (entropy.pbData != IntPtr.Zero) Marshal.FreeHGlobal(entropy.pbData);
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }

        // ------------------------------------------------------------------ its page in the Websites window

        /// <summary>The window while its page is shown (null: not shown) and its items. Tests.</summary>
        public UICustom1 Window { get; private set; }
        public UIItemText StatusText { get; private set; }
        public UIItemButton LinkButton { get; private set; }
        public UIItemButton ChangeButton { get; private set; }
        public UIItemButton SignOutButton { get; private set; }
        public UIItemToggle SyncToggle { get; private set; }

        private TimerCoroutine _pageTimer;
        private string _shownStatus;

        private bool _pageRegistered;

        /// <summary>Its page declared in the Websites window (once; WebsiteHelper.All).</summary>
        internal void EnsurePage()
        {
            if (_pageRegistered) return;
            _pageRegistered = true;
            WebsiteHelper.Register(new WebsiteHelper.Site
            {
                Id = Id,
                Name = DisplayName,
                Sub = () => IsLinked ? Username : GameTool.LS(TXT_NOT_LINKED),
                Build = BuildPage,
                Leave = LeavePage,
                Order = Order,
            });
        }

        /// <summary>The text of the state: linked, waiting for the player (the code), a problem, not linked.</summary>
        public string StatusLine()
        {
            switch (State)
            {
                case LinkState.Starting: return GameTool.LS(TXT_STARTING);
                case LinkState.Waiting: return string.Format(GameTool.LS(TXT_WAITING), VerifyUrl ?? string.Empty, UserCode ?? string.Empty);
            }
            var problem = ProblemKey == null ? string.Empty : T(ProblemKey) + "\n";
            if (!IsOpen) return T(TXT_ERR_NOT_OPEN);
            return problem + (IsLinked ? string.Format(GameTool.LS(TXT_LINKED), Username) : GameTool.LS(TXT_NOT_LINKED));
        }

        /// <summary>
        /// The Websites window on its page: what it is, the account linked, Link account / Change account / Sign out, sync on
        /// / off; the window's own button is Cancel (also stops a link being made). <paramref name="onClosed"/>: after it closed.
        /// </summary>
        public void OpenWindow(Action onClosed = null) => WebsiteHelper.OpenWindow(Id, onClosed);

        //its page left (another page, the window closed): a link being made stopped, the items dropped
        private void LeavePage()
        {
            if (State == LinkState.Starting || State == LinkState.Waiting) CancelLink();
            if (State == LinkState.Failed) State = LinkState.Idle;
            Window = null;
            StatusText = null;
            LinkButton = ChangeButton = SignOutButton = null;
            SyncToggle = null;
            if (_pageTimer != null) { g.timer.Stop(_pageTimer); _pageTimer = null; }
        }

        private bool PageShown()
        {
            try { return Window != null && Window.UI != null && Window.UI.gameObject != null && Window.UI.gameObject.activeInHierarchy; }
            catch { return false; }
        }

        //every frame while its page is shown: the browser opened for a new code, the state, the buttons
        private void UpdatePage()
        {
            if (_openBrowser)
            {
                _openBrowser = false;
                WebsiteHelper.OpenUrl(VerifyUrlComplete ?? VerifyUrl);
            }
            if (!PageShown())
            {
                LeavePage();
                return;
            }
            var status = StatusLine();
            if (status != _shownStatus)
            {
                _shownStatus = status;
                StatusText?.Set(status);
                var busy = State == LinkState.Starting || State == LinkState.Waiting;
                var linked = IsLinked;
                LinkButton?.Active(IsOpen && !busy && !linked);
                ChangeButton?.Active(IsOpen && !busy && linked);
                SignOutButton?.Active(!busy && linked);
            }
        }

        private void BuildPage(UICustom1 ui)
        {
            Window = ui;
            float left = ui.MinWidth + 30f, right = ui.MaxWidth - 30f, top = ui.MinHeight - 20f;
            var width = right - left;
            var cx = (left + right) / 2f;
            var brown = new Color(0.35f, 0.24f, 0.13f);
            UIItemText Line(float y0, string text, int size, float height)
            {
                var t = ui.AddText(cx, y0, text);
                t.Align(TextAnchor.MiddleLeft, VerticalWrapMode.Overflow, HorizontalWrapMode.Wrap).Format(brown, size);
                t.Item.rectTransform.sizeDelta = new Vector2(width, height);
                return t;
            }
            var y = top - 20f;
            Line(y, DisplayName(), 20, 30f).Format(brown, 20, FontStyle.Bold);
            y -= 60f;
            string intro = null;
            try { intro = Intro?.Invoke(); } catch (Exception ex) { DebugHelper.WriteLine(ex); }
            Line(y, string.IsNullOrEmpty(intro) ? T(TXT_DEFAULT_INTRO) : intro, 16, 80f);
            y -= 85f;
            StatusText = Line(y, StatusLine(), 17, 60f);
            StatusText.Format(new Color(0.15f, 0.30f, 0.15f), 17);
            y -= 60f;
            var bw = 200f;
            LinkButton = ui.AddButton(cx - bw * 0.6f, y, StartLink, GameTool.LS(TXT_LINK));
            LinkButton.Align(TextAnchor.MiddleCenter);
            LinkButton.Size(bw, 40f);
            ChangeButton = ui.AddButton(cx - bw * 0.6f, y, ChangeAccount, GameTool.LS(TXT_CHANGE));
            ChangeButton.Align(TextAnchor.MiddleCenter);
            ChangeButton.Size(bw, 40f);
            SignOutButton = ui.AddButton(cx + bw * 0.6f, y, SignOut, GameTool.LS(TXT_SIGN_OUT));
            SignOutButton.Align(TextAnchor.MiddleCenter);
            SignOutButton.Size(bw, 40f);
            y -= 55f;
            SyncToggle = ui.AddToggle(left + 15f, y, SyncOn);
            SyncToggle.SetWork(new UIItemWork { ChangeAct = ActionHelper.WTracedAction<UIItemBase, object>((a, v) => SetSyncOn(v is bool b && b)) });
            ui.AddText(left + 40f + width / 2f, y, GameTool.LS(TXT_SYNC_ON)).Align(TextAnchor.MiddleLeft).Format(brown, 16)
                .Item.rectTransform.sizeDelta = new Vector2(width, 26f);
            y -= 60f;
            Line(y, GameTool.LS(TXT_SAFETY), 14, 70f);
            _shownStatus = null;
            UpdatePage();
            if (_pageTimer != null) g.timer.Stop(_pageTimer);
            _pageTimer = g.timer.Frame(ActionHelper.TracedIl2Action(UpdatePage), 1, true);
        }
    }
}
