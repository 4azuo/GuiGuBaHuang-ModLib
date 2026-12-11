using ModLib.Const;
using ModLib.Mod;
using ModLib.Object;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// The Fouru website (FPage), shared by the mods: ModLib signs in once as the client <c>tol/modlib</c> (device sign-in,
    /// FPage docs/12-API.md) and every mod calls the website through it (<see cref="PostJson"/>, header X-Fouru-Mod: the
    /// website checks the permissions of that mod). The player never types a password or a token in the game: the
    /// "Link account" button opens the /link page of the website with a code, the player allows it there.
    /// Keys: an access token of 24 h and a refresh token used once; ModLib changes both every day (at the title screen,
    /// after <see cref="REFRESH_AFTER_HOURS"/>, on 401 token_expired). Kept in the global cache of ModLib encrypted with
    /// Windows DPAPI (current Windows user). Title screen: the "Fouru website" button under the "Powered by ModLib" one.
    /// </summary>
    public static class FouruWebsiteHelper
    {
        /// <summary>The client of ModLib on the website (FPage packages/core/src/spaces.ts).</summary>
        public const string CLIENT_ID = "tol/modlib";

        /// <summary>Environment variable: another base URL of /api/integrate (development: http://127.0.0.1:8787/api/integrate).</summary>
        public const string API_BASE_ENV = "FOURU_API_BASE";

        /// <summary>Timeout of a call (ms).</summary>
        public const int TIMEOUT_MS = 15000;

        /// <summary>The keys are changed once they are this old (the access token lives 24 h).</summary>
        public const double REFRESH_AFTER_HOURS = 20;

        // texts (ModLib localText)
        public const string TXT_TITLE = "libtxt999990104";
        public const string TXT_INTRO = "libtxt999990105";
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

            /// <summary>Old enough to be changed (or over).</summary>
            public bool NeedsRefresh(long now) => now - IssuedAt >= (long)(REFRESH_AFTER_HOURS * 3600 * 1000) || now >= ExpiresAt;
        }

        public enum LinkState { Idle, Starting, Waiting, Failed }

        private static readonly object _lock = new object();
        private static readonly object _refreshLock = new object();
        private static Auth _auth;
        private static bool _authLoaded;
        private static bool _testSession;
        private static int _linkGen;
        private static volatile bool _openBrowser;

        /// <summary>The version of ModLib in the client header (set on the title screen).</summary>
        public static string ClientVersion { get; set; } = "0";

        /// <summary>Header X-Fouru-Client.</summary>
        public static string ClientHeader => CLIENT_ID + "@" + ClientVersion;

        /// <summary>Tests: another base URL (null: none).</summary>
        public static string ApiBaseOverride { get; set; }

        /// <summary>The base URL of /api/integrate (empty: the website is not open yet, no call).</summary>
        public static string ApiBase
        {
            get
            {
                var v = ApiBaseOverride;
                if (string.IsNullOrWhiteSpace(v))
                {
                    try { v = Environment.GetEnvironmentVariable(API_BASE_ENV); } catch { v = null; }
                }
                if (string.IsNullOrWhiteSpace(v)) v = ModLibConst.FOURU_API_BASE;
                return (v ?? string.Empty).Trim().TrimEnd('/');
            }
        }

        /// <summary>The username of the linked account ("" when not linked).</summary>
        public static string Username => IsLinked ? (ModTitleEvent.Instance?.WebsiteUser ?? string.Empty) : string.Empty;

        /// <summary>An account is linked.</summary>
        public static bool IsLinked => GetAuth() != null;

        /// <summary>Calls allowed by the player (off: no call; a mod can still show or copy what it would send).</summary>
        public static bool SyncOn => ModTitleEvent.Instance?.WebsiteSyncOn ?? true;

        /// <summary>A call can be made: on, the website open, an account linked.</summary>
        public static bool CanSync => SyncOn && ApiBase.Length > 0 && IsLinked;

        /// <summary>The state of the link being made (window).</summary>
        public static LinkState State { get; private set; }
        public static string UserCode { get; private set; }
        public static string VerifyUrl { get; private set; }
        public static string VerifyUrlComplete { get; private set; }

        /// <summary>The text key of the last problem (failed link, account signed out by the website); null: none.</summary>
        public static string ProblemKey { get; private set; }

        private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        // ------------------------------------------------------------------ keys

        /// <summary>The keys (read once from the global cache).</summary>
        public static Auth GetAuth()
        {
            lock (_lock)
            {
                if (!_authLoaded)
                {
                    _authLoaded = true;
                    var stored = ModTitleEvent.Instance?.WebsiteAuth;
                    if (!string.IsNullOrEmpty(stored))
                    {
                        try { _auth = JsonConvert.DeserializeObject<Auth>(Unprotect(stored)); }
                        catch (Exception ex)
                        {
                            // another Windows user, or a copied file: not readable here
                            DebugHelper.WriteLine($"Fouru website: the stored keys cannot be read ({ex.Message}): link again");
                            _auth = null;
                        }
                    }
                }
                return _auth;
            }
        }

        /// <summary>New keys (null: signed out), written now, encrypted.</summary>
        private static void SetAuth(Auth auth, string username)
        {
            lock (_lock)
            {
                _authLoaded = true;
                _auth = auth;
                if (_testSession) return;
                var cache = ModTitleEvent.Instance;
                if (cache == null) return;
                cache.WebsiteAuth = string.Empty;
                if (auth != null)
                {
                    try { cache.WebsiteAuth = Protect(JsonConvert.SerializeObject(auth)); }
                    catch (Exception ex) { DebugHelper.WriteLine($"Fouru website: the keys are kept for this session only ({ex.Message})"); }
                }
                cache.WebsiteUser = auth == null ? string.Empty : (username ?? cache.WebsiteUser ?? string.Empty);
                CacheHelper.SaveGlobalCache(cache);
            }
            DebugHelper.WriteLine(auth == null ? "Fouru website: signed out" : $"Fouru website: keys changed (account {username})");
        }

        /// <summary>The sync on / off of the player, saved now.</summary>
        public static void SetSyncOn(bool on)
        {
            var cache = ModTitleEvent.Instance;
            if (cache == null || cache.WebsiteSyncOn == on) return;
            cache.WebsiteSyncOn = on;
            CacheHelper.SaveGlobalCache(cache);
            DebugHelper.WriteLine($"Fouru website: sync {(on ? "on" : "off")}");
        }

        /// <summary>Tests: a session with an access token, in memory only (nothing saved, no refresh).</summary>
        public static void SetTestSession(string apiBase, string accessToken, string username = "test")
        {
            lock (_lock)
            {
                _testSession = true;
                ApiBaseOverride = apiBase;
                var now = Now();
                _authLoaded = true;
                _auth = new Auth { Access = accessToken, Refresh = string.Empty, IssuedAt = now, ExpiresAt = now + 24L * 3600 * 1000 };
            }
        }

        /// <summary>Tests: back to the stored keys.</summary>
        public static void ClearTestSession()
        {
            lock (_lock)
            {
                _testSession = false;
                ApiBaseOverride = null;
                _authLoaded = false;
                _auth = null;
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
        public static bool EnsureFresh()
        {
            var auth = GetAuth();
            if (auth == null) return false;
            if (_testSession || !auth.NeedsRefresh(Now())) return true;
            return Refresh(auth);
        }

        private static bool Refresh(Auth used)
        {
            lock (_refreshLock)
            {
                var current = GetAuth();
                if (current == null) return false;
                if (!ReferenceEquals(current, used)) return true; // changed by another call meanwhile
                if (string.IsNullOrEmpty(current.Refresh)) return false;
                var r = Send("device/refresh", JsonConvert.SerializeObject(new { refresh_token = current.Refresh }), null, null);
                if (r.Status == 200)
                {
                    var next = ReadTokenReply(r.Body, out var user);
                    if (next != null)
                    {
                        SetAuth(next, user ?? ModTitleEvent.Instance?.WebsiteUser);
                        return true;
                    }
                }
                if (r.Status == 400 || r.Status == 401)
                {
                    // token_reused, invalid_grant: taken back by the website (or used twice): link again
                    DebugHelper.WriteLine($"Fouru website: the keys were refused ({r.Error ?? r.Status.ToString()})");
                    ProblemKey = TXT_ERR_SIGNED_OUT;
                    SetAuth(null, null);
                }
                return false;
            }
        }

        /// <summary>The title screen: the keys changed now on a thread when they are old.</summary>
        public static void RefreshOnStart()
        {
            var auth = GetAuth();
            if (auth == null || ApiBase.Length == 0 || !auth.NeedsRefresh(Now())) return;
            Task.Run(() =>
            {
                try { EnsureFresh(); }
                catch (Exception ex) { DebugHelper.WriteLine(ex); }
            });
        }

        // ------------------------------------------------------------------ calls

        /// <summary>
        /// POST of a JSON body to ApiBase + <paramref name="path"/> (e.g. "tol/v1/characters/sync") as the player, for the
        /// mod <paramref name="modClient"/> ("tol/myriad-races@1.0.0": header X-Fouru-Mod, the website checks its
        /// permissions). The keys are changed first when old, and once more on 401 token_expired. Blocking: call it on a
        /// thread (Task.Run) and apply the reply on the main thread. Status 0: no answer, or no call (CanSync false).
        /// </summary>
        public static Reply PostJson(string path, string json, string modClient = null)
        {
            if (!CanSync || !EnsureFresh()) return new Reply();
            var auth = GetAuth();
            if (auth == null) return new Reply();
            var r = Send(path, json, auth.Access, modClient);
            if (r.Status == 401 && r.Error == "token_expired" && Refresh(auth) && GetAuth() is Auth next)
                r = Send(path, json, next.Access, modClient);
            else if (r.Status == 401 && !_testSession)
            {
                DebugHelper.WriteLine($"Fouru website: the account was signed out by the website ({r.Error})");
                ProblemKey = TXT_ERR_SIGNED_OUT;
                SetAuth(null, null);
            }
            return r;
        }

        /// <summary>One POST (no refresh): the client header, the token when given.</summary>
        private static Reply Send(string path, string json, string bearer, string modClient)
        {
            var url = ApiBase + "/" + (path ?? string.Empty).TrimStart('/');
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Timeout = TIMEOUT_MS;
                req.Headers["X-Fouru-Client"] = ClientHeader;
                if (!string.IsNullOrEmpty(modClient)) req.Headers["X-Fouru-Mod"] = modClient;
                if (!string.IsNullOrEmpty(bearer)) req.Headers["Authorization"] = "Bearer " + bearer;
                var bytes = Encoding.UTF8.GetBytes(json ?? "{}");
                using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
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
                DebugHelper.WriteLine($"Fouru website: no answer from {url}: {ex.Message}");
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
        public static void StartLink()
        {
            ProblemKey = null;
            if (ApiBase.Length == 0)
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
        public static void CancelLink()
        {
            Interlocked.Increment(ref _linkGen);
            if (State != LinkState.Failed) State = LinkState.Idle;
            UserCode = VerifyUrl = VerifyUrlComplete = null;
        }

        private static bool Current(int gen) => Volatile.Read(ref _linkGen) == gen;

        private static void FailLink(int gen, string key)
        {
            if (!Current(gen)) return;
            ProblemKey = key;
            State = LinkState.Failed;
            UserCode = null;
        }

        private static void RunLink(int gen)
        {
            var start = Send("device", "{}", null, null);
            if (!Current(gen)) return;
            if (start.Status != 200 && start.Status != 201)
            {
                DebugHelper.WriteLine($"Fouru website: no link code (HTTP {start.Status} {start.Error})");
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
            DebugHelper.WriteLine($"Fouru website: link code {UserCode}, waiting for the player");
            while (Current(gen) && DateTime.UtcNow < deadline)
            {
                for (var waited = 0; waited < interval * 1000 && Current(gen); waited += 250)
                    Thread.Sleep(250);
                if (!Current(gen)) return;
                var t = Send("device/token", JsonConvert.SerializeObject(new { device_code = deviceCode }), null, null);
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
                        if (t.Status != 0) { DebugHelper.WriteLine($"Fouru website: link refused (HTTP {t.Status} {t.Error})"); FailLink(gen, TXT_ERR_OTHER); return; }
                        break; // no answer this time: asked again
                }
            }
            FailLink(gen, TXT_ERR_EXPIRED);
        }

        /// <summary>Signs out here now, and on the website on a thread (its keys stop working there too).</summary>
        public static void SignOut()
        {
            CancelLink();
            var auth = GetAuth();
            SetAuth(null, null);
            ProblemKey = null;
            State = LinkState.Idle;
            if (auth != null && !_testSession) SignOutOnWebsite(auth);
        }

        private static void SignOutOnWebsite(Auth auth)
        {
            if (ApiBase.Length == 0) return;
            Task.Run(() =>
            {
                try
                {
                    var r = Send("account/signout", "{}", auth.Access, null);
                    if (r.Status == 401 && r.Error == "token_expired" && !string.IsNullOrEmpty(auth.Refresh))
                    {
                        var fresh = Send("device/refresh", JsonConvert.SerializeObject(new { refresh_token = auth.Refresh }), null, null);
                        var next = fresh.Status == 200 ? ReadTokenReply(fresh.Body, out _) : null;
                        if (next != null) r = Send("account/signout", "{}", next.Access, null);
                    }
                    DebugHelper.WriteLine($"Fouru website: signed out on the website (HTTP {r.Status})");
                }
                catch (Exception ex) { DebugHelper.WriteLine(ex); }
            });
        }

        /// <summary>Change account: signed out, then a new link.</summary>
        public static void ChangeAccount()
        {
            SignOut();
            StartLink();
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

        // ------------------------------------------------------------------ title screen and window

        /// <summary>The "Fouru website" button of the title screen (null: none). Tests.</summary>
        public static UIItemButton TitleButton { get; private set; }

        /// <summary>The window (null: closed) and its items. Tests.</summary>
        public static UICustom1 Window { get; private set; }
        public static UIItemText StatusText { get; private set; }
        public static UIItemButton LinkButton { get; private set; }
        public static UIItemButton ChangeButton { get; private set; }
        public static UIItemButton SignOutButton { get; private set; }
        public static UIItemToggle SyncToggle { get; private set; }

        private static TimerCoroutine _windowTimer;
        private static string _shownStatus;

        /// <summary>
        /// Title screen: the "Fouru website" button under the "Powered by ModLib" one, on its bottom edge (centre
        /// <paramref name="x"/>, <paramref name="y"/>: under its text), and the keys changed when old.
        /// </summary>
        public static void AddTitleButton(UICover<UILogin> ui, float x, float y, Transform parent, string modLibVersion)
        {
            ClientVersion = string.IsNullOrEmpty(modLibVersion) ? "0" : modLibVersion;
            TitleButton = ui.AddButton(x, y, () => OpenWindow(), GameTool.LS(TXT_TITLE), ui.UI.btnPaperChange);
            TitleButton.Align(TextAnchor.MiddleCenter).Format(Color.white, 15);
            TitleButton.Size(200, 30).SetParentTransform(parent);
            RefreshOnStart();
        }

        /// <summary>The text of the state: linked, waiting for the player (the code), a problem, not linked.</summary>
        public static string StatusLine()
        {
            switch (State)
            {
                case LinkState.Starting: return GameTool.LS(TXT_STARTING);
                case LinkState.Waiting: return string.Format(GameTool.LS(TXT_WAITING), VerifyUrl ?? string.Empty, UserCode ?? string.Empty);
            }
            var problem = ProblemKey == null ? string.Empty : GameTool.LS(ProblemKey) + "\n";
            if (ApiBase.Length == 0) return GameTool.LS(TXT_ERR_NOT_OPEN);
            return problem + (IsLinked ? string.Format(GameTool.LS(TXT_LINKED), Username) : GameTool.LS(TXT_NOT_LINKED));
        }

        /// <summary>
        /// The window of the website: what it is, the account linked, Link account / Change account / Sign out, sync on /
        /// off; its own button is Cancel (also stops a link being made). <paramref name="onClosed"/>: after it closed.
        /// </summary>
        public static void OpenWindow(Action onClosed = null)
        {
            UICustom1.WhenFree(() =>
            {
                Window = new UICustom1(GameTool.LS(TXT_TITLE), GameTool.LS(TXT_CANCEL), () => CloseWindow(onClosed));
                try { BuildWindow(Window); }
                catch (Exception ex) { DebugHelper.WriteLine(ex); }
                _shownStatus = null;
                UpdateWindow();
                if (_windowTimer != null) g.timer.Stop(_windowTimer);
                _windowTimer = g.timer.Frame(ActionHelper.TracedIl2Action(UpdateWindow), 1, true);
            });
        }

        private static void CloseWindow(Action onClosed)
        {
            if (State == LinkState.Starting || State == LinkState.Waiting) CancelLink();
            if (State == LinkState.Failed) State = LinkState.Idle;
            Window = null;
            if (_windowTimer != null) { g.timer.Stop(_windowTimer); _windowTimer = null; }
            onClosed?.Invoke();
        }

        private static bool WindowOpen()
        {
            try { return Window != null && Window.UI != null && Window.UI.gameObject != null && Window.UI.gameObject.activeInHierarchy; }
            catch { return false; }
        }

        /// <summary>Every frame while the window is open: the browser opened for a new code, the state, the buttons.</summary>
        private static void UpdateWindow()
        {
            if (_openBrowser)
            {
                _openBrowser = false;
                var url = VerifyUrlComplete ?? VerifyUrl;
                if (!string.IsNullOrEmpty(url))
                {
                    // UseShellExecute: the default browser (false by default on .NET 6, the MelonLoader 0.6+ build)
                    try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch (Exception ex) { DebugHelper.WriteLine($"Fouru website: the browser was not opened ({ex.Message})"); }
                }
            }
            if (!WindowOpen())
            {
                if (Window != null) CloseWindow(null);
                return;
            }
            var status = StatusLine();
            if (status != _shownStatus)
            {
                _shownStatus = status;
                StatusText?.Set(status);
                var busy = State == LinkState.Starting || State == LinkState.Waiting;
                var linked = IsLinked;
                var open = ApiBase.Length > 0;
                LinkButton?.Active(open && !busy && !linked);
                ChangeButton?.Active(open && !busy && linked);
                SignOutButton?.Active(!busy && linked);
            }
        }

        private static void BuildWindow(UICustom1 ui)
        {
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
            var y = top - 30f;
            Line(y, GameTool.LS(TXT_INTRO), 16, 90f);
            y -= 95f;
            StatusText = Line(y, StatusLine(), 17, 60f);
            StatusText.Format(new Color(0.15f, 0.30f, 0.15f), 17);
            y -= 65f;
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
        }
    }
}
