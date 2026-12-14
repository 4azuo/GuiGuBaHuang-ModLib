using ModLib.Attributes;
using ModLib.Mod;
using ModLib.Object;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Helper
{
    /// <summary>
    /// Signed mods (docs/guide/10-Signing.md): the files of a mod signed by its author, checked by five independent checks
    /// at each start, in the background:
    ///   Files  (offline): the SHA-256 of the files of the mod against the manifest ModSignature.json of its folder, and the
    ///          signature ModSignature.sig of that manifest against the keys kept from the last check of the key source;
    ///   Source (HTTPS):  the key source of the author, fetched again at each start (SIGNATURE_KEY_URL of the entry class:
    ///          a JSON of the keys, the Workshop items, the revoked keys and versions); its domain is pinned the first time;
    ///   Steam  (HTTPS):  the publisher of the Steam Workshop item the mod is loaded from (Steam answers it, not the mod),
    ///          pinned the first time, and whether the item is one the author lists;
    ///   Code   (running): the DLL the game loaded is the signed one, and no other mod patched (Harmony) the code of the mod
    ///          or the checks of ModLib; scanned again every few seconds during the whole game;
    ///   Peers  (offline / Steam): the mods a mod declares it trusts (SIGNATURE_TRUSTS: their public key or Steam publisher,
    ///          written in the code of the declaring mod, so a copy of the peer cannot change them), checked for it.
    /// A mod declares its key source with a constant of its entry class:
    ///   namespace MOD_&lt;id&gt; { public class ModMain ... { public const string SIGNATURE_KEY_URL = "https://.../&lt;id&gt;.json"; } }
    /// The mods that did not pass show on the screen during the whole game (a small text in a corner), the problems in a
    /// window when the game starts, and the result of each check of a mod in its check window (its title button, whose icon
    /// tells the verdict: TitleScreenKit). Nothing is blocked: the checks tell the player, they cannot stop a copy whose every check was changed
    /// (the code of the mod, the URL, the keys are all in its folder); the Steam publisher is the part a copy cannot change.
    /// </summary>
    [ActionCat("Signature")]
    public static class ModSignatureHelper
    {
        /// <summary>Constants (string) of the entry class of a mod.</summary>
        public const string CONST_KEY_URL = "SIGNATURE_KEY_URL", CONST_NAME = "SIGNATURE_NAME";
        /// <summary>
        /// Constant (string) of the entry class: the mods this mod trusts, and how to know them:
        ///   "&lt;modId&gt;=key:&lt;base64url public key&gt;,steam:&lt;SteamID64 of the publisher&gt;; &lt;modId&gt;=..."
        /// (';' or new lines between the mods, ',' between the anchors of a mod; one anchor is enough).
        /// </summary>
        public const string CONST_TRUSTS = "SIGNATURE_TRUSTS";
        /// <summary>The patches of the running code are scanned again this often (ms).</summary>
        public const int PATCH_SCAN_MS = 10000;
        /// <summary>The manifest and its signature, at the root of the folder of the mod (Mod_&lt;id&gt;).</summary>
        public const string MANIFEST_FILE = "ModSignature.json", SIGNATURE_FILE = "ModSignature.sig";
        /// <summary>What was seen of a mod (domain of the key source, its keys, Steam publisher), in its global cache folder.</summary>
        public const string PIN_FILE = "signature.pin.json";
        /// <summary>Steam app of the game: its Workshop items are in steamapps/workshop/content/&lt;app&gt;/&lt;item&gt;.</summary>
        public const string STEAM_APP_ID = "1468810";
        public const string STEAM_DETAILS_URL = "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";
        public const string STEAM_PROFILE_URL = "https://steamcommunity.com/profiles/{0}/?xml=1";
        /// <summary>Timeout of a call (ms).</summary>
        public const int TIMEOUT_MS = 10000;
        /// <summary>The window of the problems waits for the checks this long at most after the game started (ms).</summary>
        public const int WARN_WAIT_MS = 20000;
        /// <summary>The largest key source / Steam answer read (bytes).</summary>
        public const int MAX_ANSWER = 256 * 1024;
        /// <summary>
        /// Environment variable of the machine of an author ("1"): a mod signed once and now unsigned (a build being made) is not
        /// warned. Set on the machine of the author only: it changes nothing for the players.
        /// </summary>
        public const string DEV_ENV = "MODLIB_SIGNATURE_DEV";

        /// <summary>The machine of an author (DEV_ENV set).</summary>
        public static bool IsDevMachine => Environment.GetEnvironmentVariable(DEV_ENV) == "1";

        public enum FilesStatus { Unsigned, Pending, Valid, NoKey, Tampered, BadSignature, WrongMod, Malformed, SignatureRemoved, VersionRevoked, KeyRevoked }
        public enum SourceStatus { NotDeclared, Pending, Verified, Unreachable, NotHttps, BadSource, Unsigned, UnknownKey, KeyRevoked, VersionRevoked, BadSignature, DomainChanged, NoKeys }
        public enum SteamStatus { NotWorkshop, Pending, Listed, Published, NotListed, PublisherChanged, Unreachable }
        /// <summary>Code: NotChecked (no manifest, or a DLL loaded from memory: the patches are still scanned).</summary>
        public enum RuntimeStatus { Pending, Intact, NotChecked, AssemblyChanged, Patched }
        /// <summary>A peer: NotDeclared (the caller did not declare it), Missing (not loaded), Unknown (no anchor could tell: a local unsigned mod).</summary>
        public enum PeerStatus { NotDeclared, Pending, Genuine, Missing, Fake, Unknown, Unreachable }

        /// <summary>How a mod knows a mod it trusts (SIGNATURE_TRUSTS).</summary>
        public class Anchor
        {
            /// <summary>Public keys (base64url modulus): the peer is signed by one of them.</summary>
            public List<string> Keys { get; set; } = new List<string>();
            /// <summary>SteamID64: the Workshop item of the peer is published by one of them.</summary>
            public List<string> Publishers { get; set; } = new List<string>();
            public bool IsEmpty => Keys.Count == 0 && Publishers.Count == 0;
        }

        /// <summary>A mod trusted by a mod, and its result.</summary>
        public class Peer
        {
            public string ModId { get; set; }
            public Anchor Anchor { get; set; }
            public string Folder { get; set; }
            public bool Loaded { get; set; }
            public PeerStatus Status { get; set; } = PeerStatus.Pending;
            public string Detail { get; set; }
        }

        /// <summary>The manifest of a mod (ModSignature.json): what its author signed.</summary>
        public class Manifest
        {
            [JsonProperty("v")] public int V { get; set; } = 1;
            [JsonProperty("modId")] public string ModId { get; set; }
            [JsonProperty("version")] public string Version { get; set; }
            [JsonProperty("keyId")] public string KeyId { get; set; }
            [JsonProperty("issued")] public long Issued { get; set; }
            /// <summary>Path relative to the folder of the mod ('/' separators) -> SHA-256 (hex, lower case).</summary>
            [JsonProperty("files")] public Dictionary<string, string> Files { get; set; } = new Dictionary<string, string>();
        }

        public class KeyEntry
        {
            [JsonProperty("id")] public string Id { get; set; }
            /// <summary>base64url of the RSA-2048 modulus (exponent 65537), as LICENSE_PUBLIC_KEY.</summary>
            [JsonProperty("publicKey")] public string PublicKey { get; set; }
            [JsonProperty("revoked")] public bool Revoked { get; set; }
        }

        /// <summary>The key source of a mod (the JSON at SIGNATURE_KEY_URL).</summary>
        public class KeySource
        {
            [JsonProperty("modId")] public string ModId { get; set; }
            [JsonProperty("workshopIds")] public List<string> WorkshopIds { get; set; } = new List<string>();
            [JsonProperty("keys")] public List<KeyEntry> Keys { get; set; } = new List<KeyEntry>();
            [JsonProperty("revokedVersions")] public List<string> RevokedVersions { get; set; } = new List<string>();
        }

        /// <summary>What was seen of a mod in the former starts (PIN_FILE): changes are warned, not taken.</summary>
        public class Pin
        {
            /// <summary>Domain of the key source, the first time it answered.</summary>
            public string Domain { get; set; }
            /// <summary>The key source of that domain, the last time it answered (the keys of the offline check).</summary>
            public KeySource Source { get; set; }
            public long SourceAt { get; set; }
            /// <summary>SteamID64 of the publisher of the Workshop item, the first time Steam answered.</summary>
            public string PublisherId { get; set; }
            public string PublisherName { get; set; }
            /// <summary>The mod was signed once: a copy without signature is warned.</summary>
            public bool Signed { get; set; }
        }

        /// <summary>A mod checked, and the three results.</summary>
        public class Info
        {
            public string ModId { get; set; }
            public string Name { get; set; }
            public string Folder { get; set; }
            public string KeyUrl { get; set; }
            public string WorkshopId { get; set; }
            public Manifest Manifest { get; set; }
            public Pin Pin { get; set; } = new Pin();

            public FilesStatus Files { get; set; } = FilesStatus.Pending;
            public string FilesDetail { get; set; }
            public SourceStatus Source { get; set; } = SourceStatus.Pending;
            public string SourceDetail { get; set; }
            /// <summary>The domain of the key source now (DomainChanged: not the pinned one).</summary>
            public string Domain { get; set; }
            public SteamStatus Steam { get; set; } = SteamStatus.Pending;
            public string PublisherId { get; set; }
            public string PublisherName { get; set; }
            /// <summary>The assembly of the entry class (the code running).</summary>
            [JsonIgnore] public Assembly Assembly { get; set; }
            public RuntimeStatus Runtime { get; set; } = RuntimeStatus.Pending;
            public string RuntimeDetail { get; set; }
            /// <summary>The mods this mod trusts (SIGNATURE_TRUSTS) -> their result.</summary>
            public Dictionary<string, Peer> Peers { get; set; } = new Dictionary<string, Peer>(StringComparer.OrdinalIgnoreCase);

            public bool Done => Files != FilesStatus.Pending && Source != SourceStatus.Pending && Steam != SteamStatus.Pending &&
                Runtime != RuntimeStatus.Pending && Peers.Values.All(x => x.Status != PeerStatus.Pending);
            /// <summary>A change the player may accept (new domain, new publisher).</summary>
            public bool HasChange => Source == SourceStatus.DomainChanged || Steam == SteamStatus.PublisherChanged;
            public override string ToString() => $"{ModId}: files {Files}{(FilesDetail != null ? $" ({FilesDetail})" : string.Empty)}, source {Source} {Domain}{(SourceDetail != null ? $" ({SourceDetail})" : string.Empty)}, steam {Steam} {WorkshopId} {PublisherName ?? PublisherId}, code {Runtime}{(RuntimeDetail != null ? $" ({RuntimeDetail})" : string.Empty)}" +
                string.Concat(Peers.Values.Select(p => $", peer {p.ModId} {p.Status}{(p.Detail != null ? $" ({p.Detail})" : string.Empty)}"));
        }

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, Info> _mods = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
        private static readonly DateTime _started = DateTime.UtcNow;

        /// <summary>The mods checked (signed, with a key source, or signed once).</summary>
        public static List<Info> Mods { get { lock (_lock) return _mods.Values.ToList(); } }

        public static Info Get(string modId) { lock (_lock) return modId != null && _mods.TryGetValue(modId, out var i) ? i : null; }

        /// <summary>A check of a mod ended (worker thread): mod id.</summary>
        public static event Action<Info> OnChecked;

        #region pure (unit tests)

        public static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }

        public static string Sha256HexOfFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return string.Concat(sha.ComputeHash(f).Select(b => b.ToString("x2")));
        }

        /// <summary>A path of a manifest is relative, inside the folder ('/' separators, no '..', no drive).</summary>
        public static bool IsSafeRelativePath(string rel)
        {
            if (string.IsNullOrWhiteSpace(rel) || rel.StartsWith("/") || rel.StartsWith("\\") || rel.Contains(":")) return false;
            return rel.Replace('\\', '/').Split('/').All(x => x.Length > 0 && x != "." && x != "..");
        }

        /// <summary>The relative path of a file of a folder, '/' separators.</summary>
        public static string RelativePath(string folder, string file)
        {
            var root = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(file);
            return (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length) : full).Replace('\\', '/');
        }

        /// <summary>A file the manifest does not need to list: the signature files, the project files of the mod editor.</summary>
        public static bool IsIgnored(string rel) =>
            string.Equals(rel, MANIFEST_FILE, StringComparison.OrdinalIgnoreCase) || string.Equals(rel, SIGNATURE_FILE, StringComparison.OrdinalIgnoreCase) ||
            rel.StartsWith("ModProject/", StringComparison.OrdinalIgnoreCase);

        /// <summary>A file of code (the game loads it): an unlisted one is a change of the mod.</summary>
        public static bool IsCode(string rel) => rel.StartsWith("ModCode/", StringComparison.OrdinalIgnoreCase) ||
            rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

        public static Manifest ParseManifest(string json)
        {
            var m = JsonConvert.DeserializeObject<Manifest>(json);
            if (m == null || string.IsNullOrEmpty(m.ModId) || m.Files == null || m.Files.Count == 0) throw new FormatException("manifest without modId or files");
            return m;
        }

        public static KeySource ParseKeySource(string json)
        {
            var s = JsonConvert.DeserializeObject<KeySource>(json);
            //a key source without keys yet (published before the first signed release) is valid: its Workshop items count
            if (s == null || string.IsNullOrEmpty(s.ModId)) throw new FormatException("key source without modId");
            s.Keys = s.Keys ?? new List<KeyEntry>();
            s.WorkshopIds = s.WorkshopIds ?? new List<string>();
            s.RevokedVersions = s.RevokedVersions ?? new List<string>();
            return s;
        }

        /// <summary>
        /// The files of a folder against a manifest: each listed file present with its SHA-256, no unlisted file of code
        /// (a DLL added to a copy). Returns the problems (empty: the files are the signed ones).
        /// </summary>
        public static List<string> CheckFiles(Manifest m, string folder)
        {
            var problems = new List<string>();
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in m.Files)
            {
                var rel = kv.Key.Replace('\\', '/');
                if (!IsSafeRelativePath(rel)) { problems.Add($"bad path {kv.Key}"); continue; }
                listed.Add(rel);
                var path = Path.Combine(folder, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path)) { problems.Add($"missing {rel}"); continue; }
                if (!string.Equals(Sha256HexOfFile(path), kv.Value, StringComparison.OrdinalIgnoreCase)) problems.Add($"changed {rel}");
            }
            if (Directory.Exists(folder))
            {
                foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                {
                    var rel = RelativePath(folder, f);
                    if (!listed.Contains(rel) && !IsIgnored(rel) && IsCode(rel)) problems.Add($"added {rel}");
                }
            }
            return problems;
        }

        /// <summary>The signature (base64url, RSASSA-PKCS1-v1_5 SHA-256) of the bytes of a manifest, with a public key (base64url modulus).</summary>
        public static bool VerifySignature(byte[] manifest, string signature, string publicKey)
        {
            try
            {
                return LicenseHelper.VerifyRsaSha256(manifest, LicenseHelper.FromBase64Url(LicenseHelper.CleanKey(signature)), LicenseHelper.FromBase64Url(LicenseHelper.CleanKey(publicKey)));
            }
            catch { return false; }
        }

        /// <summary>
        /// The signature of a manifest against a key source: the key named by the manifest, not revoked; the source and the
        /// manifest of the mod; the version not revoked. Valid / UnknownKey / KeyRevoked / BadSignature / WrongMod / VersionRevoked.
        /// </summary>
        public static FilesStatus CheckWithSource(byte[] manifestBytes, string signature, Manifest m, KeySource source, string modId)
        {
            if (!string.Equals(m.ModId, modId, StringComparison.OrdinalIgnoreCase) || !string.Equals(source.ModId, modId, StringComparison.OrdinalIgnoreCase))
                return FilesStatus.WrongMod;
            var key = source.Keys.FirstOrDefault(k => string.Equals(k.Id, m.KeyId, StringComparison.Ordinal));
            if (key == null) return FilesStatus.NoKey;
            if (!VerifySignature(manifestBytes, signature, key.PublicKey)) return FilesStatus.BadSignature;
            if (key.Revoked) return FilesStatus.KeyRevoked;
            if (m.Version != null && source.RevokedVersions.Any(v => string.Equals(v, m.Version, StringComparison.OrdinalIgnoreCase))) return FilesStatus.VersionRevoked;
            return FilesStatus.Valid;
        }

        /// <summary>The result of the key source from the result of the signature (CheckWithSource).</summary>
        public static SourceStatus ToSourceStatus(FilesStatus s)
        {
            switch (s)
            {
                case FilesStatus.Valid: return SourceStatus.Verified;
                case FilesStatus.NoKey: return SourceStatus.UnknownKey;
                case FilesStatus.KeyRevoked: return SourceStatus.KeyRevoked;
                case FilesStatus.VersionRevoked: return SourceStatus.VersionRevoked;
                case FilesStatus.WrongMod: return SourceStatus.BadSource;
                default: return SourceStatus.BadSignature;
            }
        }

        /// <summary>A key source address: https (http only to this machine, for tests); null when refused.</summary>
        public static Uri ParseKeyUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return null;
            if (u.Scheme == Uri.UriSchemeHttps) return u;
            if (u.Scheme == Uri.UriSchemeHttp && (u.IsLoopback || u.Host == "localhost")) return u;
            return null;
        }

        /// <summary>The Workshop item a mod folder is in (steamapps/workshop/content/&lt;app&gt;/&lt;item&gt;/...); null: not a Workshop item.</summary>
        public static string WorkshopIdOfPath(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return null;
            var m = Regex.Match(folder.Replace('\\', '/'), @"/workshop/content/" + STEAM_APP_ID + @"/(\d+)(/|$)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>
        /// The Steam result: the item listed by the author (allowed: the Workshop items of the key source), else the publisher
        /// pinned; a publisher not the pinned one is warned.
        /// </summary>
        public static SteamStatus EvaluateSteam(string workshopId, string publisherId, string pinnedPublisher, IEnumerable<string> allowedIds)
        {
            if (string.IsNullOrEmpty(workshopId)) return SteamStatus.NotWorkshop;
            if (string.IsNullOrEmpty(publisherId)) return SteamStatus.Unreachable;
            var allowed = (allowedIds ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            if (allowed.Count > 0)
                return allowed.Contains(workshopId) ? SteamStatus.Listed : SteamStatus.NotListed;
            if (!string.IsNullOrEmpty(pinnedPublisher) && pinnedPublisher != publisherId) return SteamStatus.PublisherChanged;
            return SteamStatus.Published;
        }

        /// <summary>A result is a problem the player is told about.</summary>
        public static bool IsProblem(FilesStatus s) => s == FilesStatus.Tampered || s == FilesStatus.BadSignature || s == FilesStatus.WrongMod ||
            s == FilesStatus.Malformed || s == FilesStatus.SignatureRemoved || s == FilesStatus.VersionRevoked || s == FilesStatus.KeyRevoked;
        public static bool IsProblem(SourceStatus s) => s == SourceStatus.NotHttps || s == SourceStatus.BadSource || s == SourceStatus.Unsigned ||
            s == SourceStatus.UnknownKey || s == SourceStatus.KeyRevoked || s == SourceStatus.VersionRevoked || s == SourceStatus.BadSignature || s == SourceStatus.DomainChanged;
        public static bool IsProblem(SteamStatus s) => s == SteamStatus.NotListed || s == SteamStatus.PublisherChanged;
        public static bool IsProblem(RuntimeStatus s) => s == RuntimeStatus.AssemblyChanged || s == RuntimeStatus.Patched;
        public static bool IsProblem(PeerStatus s) => s == PeerStatus.Fake;
        public static bool HasProblem(Info i) => IsProblem(i.Files) || IsProblem(i.Source) || IsProblem(i.Steam) || IsProblem(i.Runtime) ||
            i.Peers.Values.Any(x => IsProblem(x.Status));

        /// <summary>
        /// The mods a mod trusts (SIGNATURE_TRUSTS): "&lt;modId&gt;=key:&lt;base64url&gt;,steam:&lt;SteamID64&gt;; ...". A part not understood
        /// is left out (a key shorter than RSA-2048, a publisher not a number, a mod without anchor).
        /// </summary>
        public static Dictionary<string, Anchor> ParseTrusts(string text)
        {
            var rs = new Dictionary<string, Anchor>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(text)) return rs;
            foreach (var entry in text.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = entry.IndexOf('=');
                if (eq <= 0) continue;
                var modId = entry.Substring(0, eq).Trim();
                if (modId.Length == 0) continue;
                if (!rs.TryGetValue(modId, out var anchor)) anchor = new Anchor();
                foreach (var part in entry.Substring(eq + 1).Split(','))
                {
                    var colon = part.IndexOf(':');
                    if (colon <= 0) continue;
                    var kind = part.Substring(0, colon).Trim().ToLowerInvariant();
                    var value = part.Substring(colon + 1).Trim();
                    if (kind == "key")
                    {
                        try { if (LicenseHelper.FromBase64Url(LicenseHelper.CleanKey(value)).Length >= 256) anchor.Keys.Add(value); }
                        catch { /*not base64url: left out*/ }
                    }
                    else if (kind == "steam" && value.Length > 0 && value.All(char.IsDigit)) anchor.Publishers.Add(value);
                }
                if (!anchor.IsEmpty) rs[modId] = anchor;
            }
            return rs;
        }

        /// <summary>
        /// A peer against the keys its truster declared (offline): its files are the ones of its manifest and the manifest is
        /// signed by one of those keys. Genuine / Fake (detail) / Unknown (not signed: another anchor may tell).
        /// </summary>
        public static PeerStatus CheckPeerFiles(string peerId, string folder, IList<string> keys, out string detail)
        {
            detail = null;
            var mf = Path.Combine(folder, MANIFEST_FILE);
            var sf = Path.Combine(folder, SIGNATURE_FILE);
            if (!File.Exists(mf) || !File.Exists(sf)) { detail = "not signed"; return PeerStatus.Unknown; }
            var bytes = File.ReadAllBytes(mf);
            Manifest m;
            try { m = ParseManifest(Encoding.UTF8.GetString(bytes)); }
            catch (Exception ex) { detail = ex.Message; return PeerStatus.Fake; }
            if (!string.Equals(m.ModId, peerId, StringComparison.OrdinalIgnoreCase)) { detail = $"modId {m.ModId}"; return PeerStatus.Fake; }
            var signature = File.ReadAllText(sf);
            if (!keys.Any(k => VerifySignature(bytes, signature, k))) { detail = "not signed by the expected author"; return PeerStatus.Fake; }
            var problems = CheckFiles(m, folder);
            if (problems.Count > 0) { detail = string.Join(", ", problems.Take(3)) + (problems.Count > 3 ? $" (+{problems.Count - 3})" : string.Empty); return PeerStatus.Fake; }
            return PeerStatus.Genuine;
        }

        /// <summary>The five checks, as the check window of a mod shows them.</summary>
        public enum CheckKind { Files, Source, Steam, Code, Peer }

        /// <summary>How sure the player can be that a mod is the one of its author (the icon of its title button).</summary>
        public enum Verdict
        {
            /// <summary>Every check the mod declares passed, and nothing patched the checks.</summary>
            Confirmed,
            /// <summary>No problem found, but not confirmed: a check not ended, offline, not signed, no check declared.</summary>
            Warning,
            /// <summary>A check found a problem (a changed file, another publisher, a fake peer...), or the checks were patched.</summary>
            Danger,
        }

        /// <summary>
        /// The state of a check as the player sees it: Passed (green), Unverified (amber: the check could not tell, e.g.
        /// offline or no key published yet: not a sign of a fake copy), Problem (red: a sign of a fake or changed copy, or
        /// the checks patched), Checking (grey: not ended).
        /// </summary>
        public enum RowState { Passed, Unverified, Problem, Checking }

        /// <summary>A check of a mod as the player sees it: shown only when the mod declares it.</summary>
        public class CheckRow
        {
            public CheckKind Kind { get; set; }
            /// <summary>true passed (green), false not passed (red), null not ended.</summary>
            public bool? Ok { get; set; }
            /// <summary>Not passed because of a problem (a copy, a change), not because a check could not tell (offline).</summary>
            public bool Problem { get; set; }
            /// <summary>Passed, Unverified, Problem or Checking.</summary>
            [JsonIgnore] public RowState State => Problem ? RowState.Problem : Ok == true ? RowState.Passed : Ok == null ? RowState.Checking : RowState.Unverified;
            /// <summary>The result (the name of the status).</summary>
            public string Status { get; set; }
            public string Detail { get; set; }
            /// <summary>Source: the domain; Steam: the Workshop item; Peer: the id of the mod that checked it.</summary>
            public string Subject { get; set; }
            /// <summary>Steam: the publisher (name, else SteamID64).</summary>
            public string Publisher { get; set; }
        }

        /// <summary>
        /// The checks of a mod (pure): its own four (a check it does not declare is left out: not signed, no key source, not
        /// a Workshop item, code not checked) and the cross-checks of the mods that declared they trust it (Peers: which mod
        /// checked it). A check is passed only when nothing patched the checks (the mod's code or ModLib's): a patch can
        /// make any result say OK. info: null when the mod is not registered (no own check).
        /// </summary>
        public static List<CheckRow> Evaluate(string modId, Info info, IEnumerable<Info> mods, string corePatchedBy)
        {
            var rows = new List<CheckRow>();
            var patched = corePatchedBy != null || info?.Runtime == RuntimeStatus.Patched;
            void Add(CheckKind kind, bool pending, bool ok, bool problem, string status, string detail, string subject = null, string publisher = null) =>
                rows.Add(new CheckRow
                {
                    Kind = kind,
                    Ok = pending && !patched ? (bool?)null : ok && !patched,
                    Problem = patched || (!pending && problem),
                    Status = status,
                    Detail = detail,
                    Subject = subject,
                    Publisher = publisher,
                });
            if (info != null)
            {
                if (info.Files != FilesStatus.Unsigned)
                    Add(CheckKind.Files, info.Files == FilesStatus.Pending, info.Files == FilesStatus.Valid, IsProblem(info.Files), info.Files.ToString(), info.FilesDetail);
                if (info.Source != SourceStatus.NotDeclared)
                    Add(CheckKind.Source, info.Source == SourceStatus.Pending, info.Source == SourceStatus.Verified, IsProblem(info.Source), info.Source.ToString(), info.SourceDetail,
                        info.Domain ?? info.Pin?.Domain);
                if (info.Steam != SteamStatus.NotWorkshop)
                    Add(CheckKind.Steam, info.Steam == SteamStatus.Pending, info.Steam == SteamStatus.Listed || info.Steam == SteamStatus.Published, IsProblem(info.Steam),
                        info.Steam.ToString(), null, info.WorkshopId, info.PublisherName ?? info.Pin?.PublisherName ?? info.PublisherId);
                if (info.Runtime != RuntimeStatus.NotChecked)
                    Add(CheckKind.Code, info.Runtime == RuntimeStatus.Pending, info.Runtime == RuntimeStatus.Intact, IsProblem(info.Runtime), info.Runtime.ToString(), info.RuntimeDetail);
            }
            foreach (var other in (mods ?? Enumerable.Empty<Info>()).Where(x => x != null && !string.Equals(x.ModId, modId, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Name))
            {
                if (modId == null || !other.Peers.TryGetValue(modId, out var p)) continue;
                Add(CheckKind.Peer, p.Status == PeerStatus.Pending, p.Status == PeerStatus.Genuine, IsProblem(p.Status), p.Status.ToString(), p.Detail, other.ModId);
            }
            return rows;
        }

        /// <summary>The verdict of the checks of a mod (pure): Danger on a problem, Confirmed when every shown check passed.</summary>
        public static Verdict VerdictOf(IList<CheckRow> rows)
        {
            if (rows == null || rows.Count == 0) return Verdict.Warning;
            if (rows.Any(x => x.Problem)) return Verdict.Danger;
            return rows.All(x => x.Ok == true) ? Verdict.Confirmed : Verdict.Warning;
        }

        /// <summary>The checks of a loaded mod now (Evaluate with the registered mods and the patches of ModLib's checks).</summary>
        public static List<CheckRow> CheckRows(string modId) => Evaluate(modId, Get(modId), Mods, CorePatchedBy);

        /// <summary>The verdict of a loaded mod now.</summary>
        public static Verdict VerdictOf(string modId) => VerdictOf(CheckRows(modId));

        /// <summary>The ids of every mod with a check: registered, or declared trusted by a registered mod.</summary>
        public static List<string> CheckedModIds()
        {
            var mods = Mods;
            return mods.Select(x => x.ModId).Concat(mods.SelectMany(x => x.Peers.Values.Where(p => p.Status != PeerStatus.Missing).Select(p => p.ModId)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Namespaces of the framework the checks run on: a patch of them changes the results.</summary>
        private static readonly string[] _protectedNamespaces = { "System.Security.Cryptography", "System.Net", "System.IO", "System.Numerics", "Newtonsoft.Json" };

        /// <summary>A method the checks of ModLib depend on (ModSignatureHelper, LicenseHelper, the hashes, files, HTTP and JSON they use).</summary>
        public static bool IsProtectedCheck(MethodBase method)
        {
            var t = method?.DeclaringType;
            if (t == null) return false;
            for (var o = t; o != null; o = o.DeclaringType)
                if (o == typeof(ModSignatureHelper) || o == typeof(LicenseHelper)) return true;
            var ns = t.Namespace ?? string.Empty;
            return _protectedNamespaces.Any(x => ns == x || ns.StartsWith(x + ".", StringComparison.Ordinal));
        }

        #endregion

        #region checks

        public static string PinFilePath(string modId) => Path.Combine(CacheHelper.GetGlobalCacheFolderName(modId), PIN_FILE);

        public static Pin ReadPin(string modId)
        {
            try
            {
                var f = PinFilePath(modId);
                if (File.Exists(f)) return JsonConvert.DeserializeObject<Pin>(File.ReadAllText(f)) ?? new Pin();
            }
            catch (Exception ex) { DebugHelper.WriteLine($"Signature: pin of {modId} not read: {ex.Message}"); }
            return new Pin();
        }

        private static void WritePin(Info info)
        {
            try { lock (info) File.WriteAllText(PinFilePath(info.ModId), JsonConvert.SerializeObject(info.Pin, Formatting.Indented)); }
            catch (Exception ex) { Log($"pin of {info.ModId} not kept: {ex.Message}"); }
        }

        private static void Log(string text) { try { DebugHelper.WriteLine($"Signature: {text}"); } catch { /*a log from a worker thread*/ } }

        /// <summary>
        /// A mod as ModLib lists its objects (CacheHelper, main thread): checked when it is signed, declares a key source or was
        /// signed once; the checks run in the background.
        /// </summary>
        public static void Register(string modId, Type entry)
        {
            if (string.IsNullOrEmpty(modId)) return;
            lock (_lock) if (_mods.ContainsKey(modId)) return;
            var folder = AssemblyHelper.GetModPathRoot(modId);
            var keyUrl = LicenseHelper.ReadStringConst(entry, CONST_KEY_URL);
            var pin = ReadPin(modId);
            var signed = !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, MANIFEST_FILE));
            var trusts = ParseTrusts(LicenseHelper.ReadStringConst(entry, CONST_TRUSTS));
            if (!signed && string.IsNullOrWhiteSpace(keyUrl) && !pin.Signed && pin.Domain == null && trusts.Count == 0) return;
            var info = new Info
            {
                ModId = modId,
                Name = LicenseHelper.ReadStringConst(entry, CONST_NAME) ?? LicenseHelper.ReadStringConst(entry, LicenseHelper.CONST_NAME)
                    ?? LicenseHelper.ReadStringConst(entry, SupportHelper.CONST_NAME) ?? modId,
                Folder = folder,
                KeyUrl = string.IsNullOrWhiteSpace(keyUrl) ? null : keyUrl.Trim(),
                WorkshopId = WorkshopIdOfPath(folder),
                Pin = pin,
                Assembly = entry?.Assembly,
            };
            //the folders of the peers are known on the main thread (the game API)
            foreach (var t in trusts)
            {
                var peer = new Peer { ModId = t.Key, Anchor = t.Value };
                try
                {
                    peer.Loaded = g.mod.IsLoadMod(t.Key);
                    if (peer.Loaded) peer.Folder = AssemblyHelper.GetModPathRoot(t.Key);
                }
                catch (Exception ex) { peer.Detail = ex.Message; }
                info.Peers[t.Key] = peer;
            }
            lock (_lock) _mods[modId] = info;
            Task.Run(() => CheckAll(info));
        }

        /// <summary>The checks of a mod, independent (one failing does not stop the others).</summary>
        public static async Task CheckAll(Info info)
        {
            byte[] manifestBytes = null;
            string signature = null;
            try
            {
                //no folder (the game did not tell it): nothing signed to read, the other checks still run
                var mf = string.IsNullOrEmpty(info.Folder) ? null : Path.Combine(info.Folder, MANIFEST_FILE);
                if (mf != null && File.Exists(mf))
                {
                    manifestBytes = File.ReadAllBytes(mf);
                    var sf = Path.Combine(info.Folder, SIGNATURE_FILE);
                    signature = File.Exists(sf) ? File.ReadAllText(sf) : null;
                    info.Manifest = ParseManifest(Encoding.UTF8.GetString(manifestBytes));
                }
            }
            catch (Exception ex) { info.FilesDetail = ex.Message; info.Manifest = null; manifestBytes = manifestBytes ?? new byte[0]; }

            //the keys and Workshop items kept from the former starts: the offline check and the Steam check do not wait for
            //(nor use) the key source fetched now
            KeySource kept;
            lock (info) kept = info.Pin.Source;
            var files = Task.Run(() => CheckFilesFlow(info, manifestBytes, signature, kept));
            var source = CheckSourceFlow(info, manifestBytes, signature);
            var steam = CheckSteamFlow(info, kept);
            var runtime = Task.Run(() => CheckRuntimeFlow(info));
            var peers = CheckPeersFlow(info);
            try { await Task.WhenAll(files, source, steam, runtime, peers).ConfigureAwait(false); } catch { /*each flow keeps its own result*/ }
            if (info.Manifest != null && !info.Pin.Signed) info.Pin.Signed = true;
            WritePin(info);
            Log(info.ToString());
            try { OnChecked?.Invoke(info); } catch (Exception ex) { Log($"OnChecked: {ex.Message}"); }
        }

        /// <summary>Files (offline): hashes against the manifest, signature against the keys kept from the last key source.</summary>
        private static void CheckFilesFlow(Info info, byte[] manifestBytes, string signature, KeySource kept)
        {
            try
            {
                if (manifestBytes == null) { info.Files = info.Pin.Signed && !IsDevMachine ? FilesStatus.SignatureRemoved : FilesStatus.Unsigned; return; }
                if (info.Manifest == null || string.IsNullOrWhiteSpace(signature)) { info.Files = FilesStatus.Malformed; return; }
                var problems = CheckFiles(info.Manifest, info.Folder);
                if (problems.Count > 0)
                {
                    info.Files = FilesStatus.Tampered;
                    info.FilesDetail = string.Join(", ", problems.Take(5)) + (problems.Count > 5 ? $" (+{problems.Count - 5})" : string.Empty);
                    return;
                }
                info.Files = kept == null ? FilesStatus.NoKey : CheckWithSource(manifestBytes, signature, info.Manifest, kept, info.ModId);
            }
            catch (Exception ex) { info.Files = FilesStatus.Malformed; info.FilesDetail = ex.Message; }
        }

        private static HttpClient NewClient()
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            //no redirect: the answer comes from the address of the mod (a redirect could lead to another domain or to http)
            return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMilliseconds(TIMEOUT_MS), MaxResponseContentBufferSize = MAX_ANSWER };
        }

        /// <summary>Source (HTTPS, fetched again at each start): the keys of the author; its domain pinned the first time.</summary>
        private static async Task CheckSourceFlow(Info info, byte[] manifestBytes, string signature)
        {
            try
            {
                if (info.KeyUrl == null)
                {
                    //a mod whose key source was seen once and that no longer declares one
                    info.Source = info.Pin.Domain != null ? SourceStatus.DomainChanged : SourceStatus.NotDeclared;
                    if (info.Pin.Domain != null) info.SourceDetail = "no key source";
                    return;
                }
                var uri = ParseKeyUrl(info.KeyUrl);
                if (uri == null) { info.Source = SourceStatus.NotHttps; info.SourceDetail = info.KeyUrl; return; }
                info.Domain = uri.Host.ToLowerInvariant();
                if (info.Pin.Domain != null && !string.Equals(info.Pin.Domain, info.Domain, StringComparison.OrdinalIgnoreCase))
                {
                    info.Source = SourceStatus.DomainChanged;
                    return;
                }
                string text;
                using (var client = NewClient())
                {
                    var res = await client.GetAsync(uri).ConfigureAwait(false);
                    if (!res.IsSuccessStatusCode) { info.Source = SourceStatus.Unreachable; info.SourceDetail = $"{(int)res.StatusCode}"; return; }
                    text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                KeySource source;
                try { source = ParseKeySource(text); }
                catch (Exception ex) { info.Source = SourceStatus.BadSource; info.SourceDetail = ex.Message; return; }
                if (!string.Equals(source.ModId, info.ModId, StringComparison.OrdinalIgnoreCase)) { info.Source = SourceStatus.BadSource; info.SourceDetail = $"modId {source.ModId}"; return; }

                //the keys of this domain are kept for the offline check of the next starts
                lock (info)
                {
                    info.Pin.Domain = info.Domain;
                    info.Pin.Source = source;
                    info.Pin.SourceAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                }
                if (source.Keys.Count == 0) { info.Source = SourceStatus.NoKeys; return; }
                if (manifestBytes == null || info.Manifest == null || string.IsNullOrWhiteSpace(signature)) { info.Source = SourceStatus.Unsigned; return; }
                info.Source = ToSourceStatus(CheckWithSource(manifestBytes, signature, info.Manifest, source, info.ModId));
            }
            catch (Exception ex) { info.Source = SourceStatus.Unreachable; info.SourceDetail = ex.GetBaseException().Message; }
        }

        /// <summary>Steam (HTTPS, fetched again at each start): the publisher of the Workshop item the mod is loaded from.</summary>
        private static async Task CheckSteamFlow(Info info, KeySource kept)
        {
            try
            {
                if (info.WorkshopId == null) { info.Steam = SteamStatus.NotWorkshop; return; }
                using (var client = NewClient())
                {
                    info.PublisherId = await FetchPublisher(client, info.WorkshopId, info.ModId).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(info.PublisherId))
                    {
                        try
                        {
                            var xml = await client.GetStringAsync(string.Format(STEAM_PROFILE_URL, info.PublisherId)).ConfigureAwait(false);
                            var m = Regex.Match(xml, @"<steamID><!\[CDATA\[(.*?)\]\]></steamID>", RegexOptions.Singleline);
                            if (m.Success) info.PublisherName = m.Groups[1].Value.Trim();
                        }
                        catch (Exception ex) { Log($"{info.ModId}: name of {info.PublisherId} not read: {ex.GetBaseException().Message}"); }
                    }
                }
                //the Workshop items of the author: only from the key source (a list in the folder of the mod could be the one of a copy)
                info.Steam = EvaluateSteam(info.WorkshopId, info.PublisherId, info.Pin.PublisherId, kept?.WorkshopIds);
                lock (info)
                {
                    if (info.Pin.PublisherId == null && !string.IsNullOrEmpty(info.PublisherId) && info.Steam != SteamStatus.NotListed)
                        info.Pin.PublisherId = info.PublisherId;
                    if (info.Pin.PublisherId == info.PublisherId && info.PublisherName != null)
                        info.Pin.PublisherName = info.PublisherName;
                }
            }
            catch (Exception ex) { info.Steam = SteamStatus.Unreachable; Log($"{info.ModId}: Steam: {ex.GetBaseException().Message}"); }
        }

        /// <summary>The SteamID64 of the publisher of a Workshop item, asked to Steam; null when Steam does not tell.</summary>
        private static async Task<string> FetchPublisher(HttpClient client, string workshopId, string modId)
        {
            var form = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("itemcount", "1"),
                new KeyValuePair<string, string>("publishedfileids[0]", workshopId),
            });
            var res = await client.PostAsync(STEAM_DETAILS_URL, form).ConfigureAwait(false);
            var json = JObject.Parse(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
            var item = json["response"]?["publishedfiledetails"]?.FirstOrDefault();
            var app = (string)item?["consumer_app_id"];
            if (app != null && app != STEAM_APP_ID) Log($"{modId}: Workshop item {workshopId} of app {app}");
            return (string)item?["creator"];
        }

        /// <summary>
        /// Code (the DLL loaded): the file the assembly of the mod was loaded from (ModLib may run a copy of it from its own
        /// folder) has the SHA-256 the manifest lists for that DLL. The patches are scanned on the main thread (ScanPatches).
        /// </summary>
        private static void CheckRuntimeFlow(Info info)
        {
            RuntimeStatus status;
            string detail = null;
            try
            {
                //the mod; for the Workshop item of ModLib, ModLib.dll too (the checks themselves)
                var assemblies = new List<Assembly> { info.Assembly };
                var modLib = typeof(ModSignatureHelper).Assembly;
                if (ModMaster.ModObj != null && string.Equals(info.ModId, ModMaster.ModObj.ModId, StringComparison.OrdinalIgnoreCase) && !assemblies.Contains(modLib)) assemblies.Add(modLib);
                var locations = assemblies.Where(x => x != null).Select(x => x.Location).ToList();
                if (info.Manifest == null || locations.Count == 0 || locations.Any(x => string.IsNullOrEmpty(x) || !File.Exists(x))) status = RuntimeStatus.NotChecked;
                else
                {
                    status = RuntimeStatus.Intact;
                    var problems = new List<string>();
                    foreach (var location in locations)
                    {
                        var name = Path.GetFileName(location);
                        var listed = info.Manifest.Files.FirstOrDefault(kv => string.Equals(Path.GetFileName(kv.Key.Replace('\\', '/')), name, StringComparison.OrdinalIgnoreCase) &&
                            IsCode(kv.Key.Replace('\\', '/')));
                        if (listed.Key == null) problems.Add($"{name} not signed");
                        else if (!string.Equals(Sha256HexOfFile(location), listed.Value, StringComparison.OrdinalIgnoreCase)) problems.Add($"{name} changed");
                    }
                    if (problems.Count > 0) { status = RuntimeStatus.AssemblyChanged; detail = string.Join(", ", problems); }
                }
            }
            catch (Exception ex) { status = RuntimeStatus.NotChecked; detail = ex.Message; }
            lock (info)
            {
                //a patch found meanwhile stays shown
                if (info.Runtime == RuntimeStatus.Patched) return;
                info.Runtime = status;
                info.RuntimeDetail = detail;
            }
        }

        /// <summary>
        /// Peers (offline / Steam): each mod the mod trusts, against the anchors the mod wrote (not the ones of the peer):
        /// signed by one of its keys (files and signature), or published on the Workshop by one of its publishers.
        /// </summary>
        private static async Task CheckPeersFlow(Info info)
        {
            foreach (var peer in info.Peers.Values)
            {
                try
                {
                    if (!peer.Loaded || string.IsNullOrEmpty(peer.Folder) || !Directory.Exists(peer.Folder)) { peer.Status = PeerStatus.Missing; continue; }
                    var status = PeerStatus.Unknown;
                    string detail = null;
                    if (peer.Anchor.Keys.Count > 0)
                    {
                        status = await Task.Run(() => { var st = CheckPeerFiles(peer.ModId, peer.Folder, peer.Anchor.Keys, out var d); detail = d; return st; }).ConfigureAwait(false);
                    }
                    //a signature tells (Genuine / Fake); else the publisher of its Workshop item
                    if (status == PeerStatus.Unknown && peer.Anchor.Publishers.Count > 0)
                    {
                        var workshopId = WorkshopIdOfPath(peer.Folder);
                        if (workshopId == null) detail = detail ?? "not a Workshop item";
                        else
                        {
                            string publisher;
                            using (var client = NewClient()) publisher = await FetchPublisher(client, workshopId, peer.ModId).ConfigureAwait(false);
                            if (string.IsNullOrEmpty(publisher)) { status = PeerStatus.Unreachable; detail = "Steam"; }
                            else if (peer.Anchor.Publishers.Contains(publisher)) { status = PeerStatus.Genuine; detail = null; }
                            else { status = PeerStatus.Fake; detail = $"Workshop {workshopId} published by {publisher}"; }
                        }
                    }
                    //a peer expected signed and not signed, with no other anchor to tell
                    if (status == PeerStatus.Unknown && peer.Anchor.Keys.Count > 0 && peer.Anchor.Publishers.Count == 0) status = PeerStatus.Fake;
                    peer.Detail = detail;
                    peer.Status = status;
                }
                catch (Exception ex) { peer.Status = PeerStatus.Unreachable; peer.Detail = ex.GetBaseException().Message; }
            }
        }

        private static DateTime _lastScan = DateTime.MinValue;

        /// <summary>The mods that patched the checks of ModLib (null: none); shown first on the screen.</summary>
        public static string CorePatchedBy { get; private set; }

        /// <summary>
        /// Code (patches, main thread, every PATCH_SCAN_MS from UpdateOverlay): the Harmony patches of the methods of each
        /// checked mod made by another assembly (not ModLib, not a mod it trusts), and of the checks of ModLib made by any
        /// other assembly. A patch found stays shown until the game ends.
        /// </summary>
        public static void ScanPatches(bool force = false)
        {
            if (!force && (DateTime.UtcNow - _lastScan).TotalMilliseconds < PATCH_SCAN_MS) return;
            _lastScan = DateTime.UtcNow;
            var modLib = typeof(ModSignatureHelper).Assembly;
            //the loader and Harmony themselves patch the framework (their fixes): known by their assembly, not by a name
            var loader = new HashSet<Assembly> { modLib, typeof(MelonLoader.MelonLogger).Assembly, typeof(HarmonyLib.Harmony).Assembly };
            var mods = Mods;
            var byAssembly = mods.Where(x => x.Assembly != null && x.Assembly != modLib).GroupBy(x => x.Assembly).ToDictionary(x => x.Key, x => x.ToList());
            var core = new HashSet<string>();
            var found = new Dictionary<Info, HashSet<string>>();
            foreach (var method in HarmonyLib.Harmony.GetAllPatchedMethods().ToList())
            {
                var target = method.DeclaringType?.Assembly;
                var isCore = IsProtectedCheck(method);
                byAssembly.TryGetValue(target ?? modLib, out var owners);
                if (!isCore && owners == null) continue;
                var info = HarmonyLib.Harmony.GetPatchInfo(method);
                if (info == null) continue;
                var patches = info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers);
                foreach (var patch in patches)
                {
                    var from = patch.PatchMethod?.DeclaringType?.Assembly;
                    var who = $"{patch.owner} ({from?.GetName().Name ?? "?"})";
                    if (isCore && (from == null || !loader.Contains(from))) core.Add(who);
                    if (owners == null || from == modLib || from == target) continue;
                    foreach (var o in owners)
                    {
                        //a mod it trusts may patch it (an addon of the mod)
                        if (o.Peers.Keys.Any(p => string.Equals(from?.GetName().Name, $"MOD_{p}", StringComparison.OrdinalIgnoreCase))) continue;
                        if (!found.TryGetValue(o, out var set)) found[o] = set = new HashSet<string>();
                        set.Add($"{who}: {method.DeclaringType?.Name}.{method.Name}");
                    }
                }
            }
            if (core.Count > 0)
            {
                var text = string.Join(", ", core);
                if (CorePatchedBy != text) Log($"checks of ModLib patched by {text}");
                CorePatchedBy = text;
            }
            foreach (var kv in found)
            {
                var detail = string.Join(", ", kv.Value.Take(3)) + (kv.Value.Count > 3 ? $" (+{kv.Value.Count - 3})" : string.Empty);
                lock (kv.Key)
                {
                    if (kv.Key.RuntimeDetail == detail) continue;
                    kv.Key.Runtime = RuntimeStatus.Patched;
                    kv.Key.RuntimeDetail = detail;
                }
                Log($"{kv.Key.ModId}: patched by {detail}");
            }
        }

        /// <summary>
        /// The result of a mod the calling mod declared it trusts (SIGNATURE_TRUSTS of its entry class): Genuine, Fake, Missing...
        /// Pending until the check ended (OnChecked of the calling mod); NotDeclared for a mod it did not declare. The caller
        /// is the assembly calling (a mod asks for its own peers only).
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static PeerStatus Verify(string peerModId)
        {
            var caller = Assembly.GetCallingAssembly();
            var info = Mods.FirstOrDefault(x => x.Assembly == caller);
            if (info == null || peerModId == null || !info.Peers.TryGetValue(peerModId, out var peer)) return PeerStatus.NotDeclared;
            return peer.Status;
        }

        /// <summary>The player trusts the changes of a mod (new domain of the key source, new publisher): pinned again, checked again.</summary>
        public static void AcceptChanges(Info info)
        {
            if (info == null) return;
            lock (info)
            {
                if (info.Source == SourceStatus.DomainChanged) { info.Pin.Domain = info.Domain; info.Pin.Source = null; }
                if (info.Steam == SteamStatus.PublisherChanged) { info.Pin.PublisherId = info.PublisherId; info.Pin.PublisherName = info.PublisherName; }
                info.Files = FilesStatus.Pending;
                info.Source = SourceStatus.Pending;
                info.Steam = SteamStatus.Pending;
                info.FilesDetail = info.SourceDetail = null;
            }
            WritePin(info);
            Log($"{info.ModId}: changes trusted by the player, checked again");
            Task.Run(() => CheckAll(info));
        }

        #endregion

        #region screen

        //the overlay: a canvas above every UI, kept between the scenes
        private static GameObject _overlay;
        private static Text _overlayText;
        private static string _overlayShown;
        private static bool _warned;
        private static readonly HashSet<string> _shownProblems = new HashSet<string>();

        /// <summary>The overlay hidden (a mod may hide it; always hidden in a promo run of the autotest): the window of the problems still opens.</summary>
        public static bool OverlayOff { get; set; }

        /// <summary>The text of a result: [OK] green, [!] red, [?] grey (not known), [-] none.</summary>
        private static string Mark(bool? ok, string label)
        {
            if (ok == true) return $"<color=#3fbf5f>{label} OK</color>";
            if (ok == false) return $"<color=#ff5040>{label} !</color>";
            return $"<color=#a0a0a0>{label} ?</color>";
        }

        private static bool? FilesOk(FilesStatus s) => s == FilesStatus.Valid ? true : IsProblem(s) ? false : (bool?)null;
        private static bool? SourceOk(SourceStatus s) => s == SourceStatus.Verified ? true : IsProblem(s) ? false : (bool?)null;
        private static bool? SteamOk(SteamStatus s) => s == SteamStatus.Listed || s == SteamStatus.Published ? true : IsProblem(s) ? false : (bool?)null;
        private static bool? RuntimeOk(RuntimeStatus s) => s == RuntimeStatus.Intact ? true : IsProblem(s) ? false : (bool?)null;
        private static bool? PeerOk(PeerStatus s) => s == PeerStatus.Genuine ? true : IsProblem(s) ? false : (bool?)null;

        /// <summary>The name of a mod for the screen: its checked name, else its id.</summary>
        private static string NameOf(string modId) => Get(modId)?.Name ?? modId;

        /// <summary>The line of a mod on the overlay.</summary>
        public static string OverlayLine(Info i)
        {
            var parts = new List<string> { $"<b>{i.Name}</b>" };
            if (i.Files != FilesStatus.Unsigned) parts.Add(Mark(FilesOk(i.Files), GameTool.LS("libtxt999990127")));
            if (i.Source != SourceStatus.NotDeclared) parts.Add(Mark(SourceOk(i.Source), i.Domain ?? i.Pin.Domain ?? GameTool.LS("libtxt999990128")));
            if (i.Steam != SteamStatus.NotWorkshop)
            {
                var who = i.PublisherName ?? i.Pin.PublisherName ?? i.PublisherId;
                parts.Add(Mark(SteamOk(i.Steam), who == null ? "Steam" : $"Steam: {who}"));
            }
            if (i.Runtime != RuntimeStatus.NotChecked) parts.Add(Mark(RuntimeOk(i.Runtime), GameTool.LS("libtxt999990142")));
            foreach (var p in i.Peers.Values.Where(x => x.Status != PeerStatus.Missing))
                parts.Add(Mark(PeerOk(p.Status), $"> {NameOf(p.ModId)}"));
            return string.Join("  ", parts);
        }

        /// <summary>
        /// The overlay (main thread, every second: ModMaster.OnTimeUpdate1000ms): in the top-left corner of the screen, above
        /// every UI, during the whole game: a red line per mod with a problem (the checks that found it), then a warning that
        /// a fake mod may carry malware; an amber line per mod not verified (the checks that could not tell: offline, no key
        /// published yet), then a note that it is not a sign of a fake copy; nothing when every mod passed. It does not take
        /// the clicks.
        /// The results of every check of a mod: its check window (OpenCheckWindow, from its title button).
        /// </summary>
        public static void UpdateOverlay()
        {
            try { ScanPatches(); }
            catch (Exception ex) { DebugHelper.WriteLine($"Signature: patches: {ex.Message}"); }
            //the mods with a problem (red, the checks that found it), then the warning of malware; the mods not verified
            //(amber, the checks that could not tell: not a sign of a fake copy), then what that means
            var problems = new List<(string name, string line)>();
            var unverified = new List<(string name, string line)>();
            foreach (var id in CheckedModIds())
            {
                var rows = CheckRows(id);
                var name = NameOf(id);
                if (rows.Any(x => x.State == RowState.Problem))
                    problems.Add((name, $"<b>{name}</b>  " + string.Join("  ", rows.Where(x => x.State == RowState.Problem).Select(x => $"<color=#ff5040>{ShortLabel(x)} !</color>"))));
                else if (rows.Any(x => x.State == RowState.Unverified))
                    unverified.Add((name, $"<b>{name}</b>  " + string.Join("  ", rows.Where(x => x.State == RowState.Unverified).Select(x => $"<color=#ffc040>{ShortLabel(x)} ?</color>"))));
            }
            var shown = problems.OrderBy(x => x.name).Select(x => x.line).ToList();
            if (CorePatchedBy != null) shown.Insert(0, $"<color=#ff5040><b>ModLib</b> {GameTool.LS("libtxt999990142")} ! {CorePatchedBy}</color>");
            if (shown.Count > 0) shown.Add($"<color=#ff8060>{GameTool.LS("libtxt999990163")}</color>");
            if (unverified.Count > 0)
            {
                shown.AddRange(unverified.OrderBy(x => x.name).Select(x => x.line));
                shown.Add($"<color=#ffc040>{GameTool.LS("libtxt999990178")}</color>");
            }
            var text = OverlayOff || shown.Count == 0 || AutoTest.AutoTestRunner.IsPromoRun ? string.Empty : string.Join("\n", shown);
            try
            {
                if (_overlay == null || _overlayText == null)
                {
                    if (text.Length == 0 || UISampleHelper.TextSample == null) return;
                    CreateOverlay();
                    _overlayShown = null;
                }
                if (text == _overlayShown) return;
                _overlayShown = text;
                _overlayText.text = text;
                _overlay.SetActive(text.Length > 0);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"Signature: overlay: {ex.Message}");
                _overlay = null;
                _overlayText = null;
            }
        }

        private static void CreateOverlay()
        {
            _overlay = new GameObject("ModSignatureOverlay");
            UnityEngine.Object.DontDestroyOnLoad(_overlay);
            var canvas = _overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            _overlayText = UISampleHelper.TextSample.Create(_overlay.transform);
            _overlayText.gameObject.SetActive(true);
            _overlayText.raycastTarget = false;
            _overlayText.supportRichText = true;
            _overlayText.fontSize = Math.Max(12, Screen.height / 72);
            _overlayText.color = new Color(1f, 1f, 1f, 0.85f);
            _overlayText.alignment = TextAnchor.UpperLeft;
            _overlayText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _overlayText.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = _overlayText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            var rt = _overlayText.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(8f, -6f);
            rt.sizeDelta = new Vector2(Screen.width * 0.6f, Screen.height * 0.3f);
        }

        /// <summary>The text of the problems of a mod (localText).</summary>
        public static List<string> ProblemTexts(Info i)
        {
            var rs = new List<string>();
            var steamName = i.PublisherName ?? i.PublisherId ?? "?";
            switch (i.Files)
            {
                case FilesStatus.Tampered: rs.Add(string.Format(GameTool.LS("libtxt999990129"), i.Name, i.FilesDetail)); break;
                case FilesStatus.BadSignature:
                case FilesStatus.WrongMod:
                case FilesStatus.Malformed: rs.Add(string.Format(GameTool.LS("libtxt999990130"), i.Name)); break;
                case FilesStatus.SignatureRemoved: rs.Add(string.Format(GameTool.LS("libtxt999990131"), i.Name)); break;
                case FilesStatus.KeyRevoked: rs.Add(string.Format(GameTool.LS("libtxt999990133"), i.Name, i.Pin.Domain)); break;
                case FilesStatus.VersionRevoked: rs.Add(string.Format(GameTool.LS("libtxt999990134"), i.Name, i.Manifest?.Version)); break;
            }
            switch (i.Source)
            {
                case SourceStatus.BadSignature:
                case SourceStatus.UnknownKey: rs.Add(string.Format(GameTool.LS("libtxt999990132"), i.Name, i.Domain)); break;
                case SourceStatus.KeyRevoked: if (i.Files != FilesStatus.KeyRevoked) rs.Add(string.Format(GameTool.LS("libtxt999990133"), i.Name, i.Domain)); break;
                case SourceStatus.VersionRevoked: if (i.Files != FilesStatus.VersionRevoked) rs.Add(string.Format(GameTool.LS("libtxt999990134"), i.Name, i.Manifest?.Version)); break;
                case SourceStatus.DomainChanged: rs.Add(string.Format(GameTool.LS("libtxt999990135"), i.Name, i.Pin.Domain, i.Domain ?? "-")); break;
                case SourceStatus.BadSource:
                case SourceStatus.NotHttps: rs.Add(string.Format(GameTool.LS("libtxt999990136"), i.Name, i.Domain ?? i.KeyUrl)); break;
                case SourceStatus.Unsigned: if (i.Files != FilesStatus.SignatureRemoved) rs.Add(string.Format(GameTool.LS("libtxt999990137"), i.Name, i.Domain)); break;
            }
            switch (i.Steam)
            {
                case SteamStatus.NotListed: rs.Add(string.Format(GameTool.LS("libtxt999990138"), i.Name, i.WorkshopId, steamName)); break;
                case SteamStatus.PublisherChanged: rs.Add(string.Format(GameTool.LS("libtxt999990139"), i.Name, i.Pin.PublisherName ?? i.Pin.PublisherId, steamName)); break;
            }
            switch (i.Runtime)
            {
                case RuntimeStatus.AssemblyChanged: rs.Add(string.Format(GameTool.LS("libtxt999990143"), i.Name, i.RuntimeDetail)); break;
                case RuntimeStatus.Patched: rs.Add(string.Format(GameTool.LS("libtxt999990144"), i.Name, i.RuntimeDetail)); break;
            }
            foreach (var p in i.Peers.Values.Where(x => IsProblem(x.Status)))
                rs.Add(string.Format(GameTool.LS("libtxt999990146"), i.Name, NameOf(p.ModId), p.Detail));
            return rs;
        }

        /// <summary>
        /// The window of the problems (main thread, every second from the title screen on): when every check ended (WARN_WAIT_MS
        /// at most), the problems of every mod; then each new problem (a patch made during the game) once; with a change
        /// (domain, publisher) a button to trust it.
        /// </summary>
        public static void ShowWarnings()
        {
            var mods = Mods;
            if (!_warned && mods.Any(x => !x.Done) && (DateTime.UtcNow - _started).TotalMilliseconds < WARN_WAIT_MS) return;
            _warned = true;
            var bad = mods.Where(x => x.Done && HasProblem(x)).ToList();
            var problems = bad.SelectMany(ProblemTexts).ToList();
            if (CorePatchedBy != null) problems.Insert(0, string.Format(GameTool.LS("libtxt999990145"), CorePatchedBy));
            //each problem once: a later one (a patch made during the game) opens the window again
            var fresh = problems.Where(x => !_shownProblems.Contains(x)).ToList();
            if (fresh.Count == 0) return;
            foreach (var x in fresh) _shownProblems.Add(x);
            var text = string.Join("\n\n", fresh) + "\n\n" + GameTool.LS("libtxt999990140");
            var changes = bad.Where(x => x.HasChange).ToList();
            UICustom1.WhenFree(() =>
            {
                var ui = g.ui.OpenUISafe<UITextInfoLong>(UIType.TextInfoLong);
                if (changes.Count > 0)
                    ui.InitData(GameTool.LS("libtxt999990126"), text, GameTool.LS("libtxt999990141"),
                        ActionHelper.TracedIl2Action(() => { foreach (var c in changes) AcceptChanges(c); }), true);
                else
                    ui.InitData(GameTool.LS("libtxt999990126"), text);
            });
            DebugHelper.WriteLine($"Signature: problems shown: {string.Join(" | ", fresh)}");
        }

        /// <summary>The short name of a check (overlay, title of its card).</summary>
        public static string ShortLabel(CheckRow r)
        {
            switch (r.Kind)
            {
                case CheckKind.Files: return GameTool.LS("libtxt999990127");
                case CheckKind.Source: return r.Subject ?? GameTool.LS("libtxt999990128");
                case CheckKind.Steam: return r.Publisher == null ? "Steam" : $"Steam: {r.Publisher}";
                case CheckKind.Code: return GameTool.LS("libtxt999990142");
                default: return string.Format(GameTool.LS("libtxt999990154"), NameOf(r.Subject));
            }
        }

        /// <summary>The name of a check on its card.</summary>
        public static string CardTitle(CheckRow r)
        {
            switch (r.Kind)
            {
                case CheckKind.Source: return GameTool.LS("libtxt999990128");
                case CheckKind.Steam: return "Steam Workshop";
                default: return ShortLabel(r);
            }
        }

        /// <summary>What a check checks (the line under its name).</summary>
        public static string Description(CheckRow r)
        {
            switch (r.Kind)
            {
                case CheckKind.Files: return GameTool.LS("libtxt999990150");
                case CheckKind.Source: return string.Format(GameTool.LS("libtxt999990151"), r.Subject ?? "-");
                case CheckKind.Steam: return string.Format(GameTool.LS("libtxt999990152"), r.Subject ?? "-", r.Publisher ?? "?");
                case CheckKind.Code: return GameTool.LS("libtxt999990153");
                default: return string.Format(GameTool.LS("libtxt999990166"), NameOf(r.Subject));
            }
        }

        /// <summary>Why a check did not pass (null: passed or not ended): the usual results in words, else the result and its detail.</summary>
        public static string Reason(CheckRow r)
        {
            if (r.Ok != false) return null;
            string text;
            switch (r.Status)
            {
                case nameof(SourceStatus.Unreachable): text = GameTool.LS("libtxt999990174"); break;
                case nameof(SourceStatus.NoKeys): text = GameTool.LS("libtxt999990175"); break;
                case nameof(FilesStatus.NoKey): text = GameTool.LS("libtxt999990176"); break;
                default: text = r.Status; break;
            }
            return string.IsNullOrEmpty(r.Detail) ? text : $"{text} ({r.Detail})";
        }

        /// <summary>The color of a verdict, of a check (passed, not passed, not ended).</summary>
        public static Color VerdictColor(Verdict v) => v == Verdict.Confirmed ? new Color(0.12f, 0.48f, 0.18f) : v == Verdict.Warning ? new Color(0.72f, 0.45f, 0.04f) : new Color(0.72f, 0.12f, 0.08f);
        public static Color RowColor(CheckRow r)
        {
            switch (r.State)
            {
                case RowState.Passed: return VerdictColor(Verdict.Confirmed);
                case RowState.Unverified: return VerdictColor(Verdict.Warning);
                case RowState.Problem: return VerdictColor(Verdict.Danger);
                default: return new Color(0.45f, 0.45f, 0.45f);
            }
        }

        /// <summary>The text of the chip of a check: Passed, Not verified, Problem, Checking.</summary>
        public static string StateText(RowState s) =>
            GameTool.LS(s == RowState.Passed ? "libtxt999990155" : s == RowState.Unverified ? "libtxt999990177" : s == RowState.Problem ? "libtxt999990156" : "libtxt999990157");

        /// <summary>The name of a verdict and what it means.</summary>
        public static string VerdictTitle(Verdict v) => GameTool.LS(v == Verdict.Confirmed ? "libtxt999990167" : v == Verdict.Warning ? "libtxt999990168" : "libtxt999990169");
        public static string VerdictText(Verdict v) => GameTool.LS(v == Verdict.Confirmed ? "libtxt999990170" : v == Verdict.Warning ? "libtxt999990171" : "libtxt999990172");

        /// <summary>Sizes of the check window (units of the window).</summary>
        public const float CARD_H = 62f, CARD_H_REASON = 80f, CARD_GAP = 8f, BANNER_H = 92f, CHIP_W = 120f, CHIP_H = 28f;

        /// <summary>
        /// The check window of a mod (UITextInfoLong, drawn with UIPanelHelper): a banner with the verdict (its icon, what it
        /// means), the patches of the checks if any, then a card per check the mod declares (a check it does not declare is
        /// not shown): its icon, its name, what it checks, a green / amber / red / grey chip (passed, not verified, problem, not ended) and why
        /// it did not pass; Peers: a card per mod that declared it trusts this mod (Cross-check by that mod). The legend and,
        /// for a mod that did not pass, the warning of malware at the bottom.
        /// </summary>
        public static void OpenCheckWindow(string modId, string title)
        {
            UICustom1.WhenFree(() =>
            {
                var ui = new UICustom1(string.Format(GameTool.LS("libtxt999990158"), title ?? NameOf(modId)));
                try { BuildCheckWindow(ui, modId); }
                catch (Exception ex) { DebugHelper.WriteLine($"Signature: check window of {modId}: {ex}"); }
            });
        }

        private static void BuildCheckWindow(UICustomBase ui, string modId)
        {
            var info = Get(modId);
            var rows = CheckRows(modId);
            var verdict = VerdictOf(rows);
            var colors = UIPanelHelper.Colors;
            float left = UIPanelHelper.Left(ui), right = UIPanelHelper.Right(ui), top = UIPanelHelper.Top(ui), bottom = UIPanelHelper.Bottom(ui);
            var w = right - left;
            var vc = VerdictColor(verdict);
            UIItemImage Icon(Sprite s, float cx, float cy, float side)
            {
                var img = ui.AddImage(cx, cy, s);
                img.Size(side, side);
                img.Item.raycastTarget = false;
                return img;
            }

            //the verdict
            var y = top;
            UIPanelHelper.Box(ui, left, y, w, BANNER_H, new Color(vc.r, vc.g, vc.b, 0.14f));
            UIPanelHelper.Box(ui, left, y, 6f, BANNER_H, vc);
            Icon(VerdictIcon(verdict), left + 52f, y - BANNER_H / 2f, 60f);
            UIPanelHelper.Text(ui, left + 98f, y - 30f, VerdictTitle(verdict), vc, 22, FontStyle.Bold);
            UIPanelHelper.Text(ui, left + 98f, y - 62f, VerdictText(verdict), colors.Note, 14);
            y -= BANNER_H + 12f;

            //the patches: no result can be trusted
            var notes = new List<string>();
            if (CorePatchedBy != null) notes.Add(string.Format(GameTool.LS("libtxt999990160"), CorePatchedBy));
            if (info?.Runtime == RuntimeStatus.Patched) notes.Add(string.Format(GameTool.LS("libtxt999990161"), info.RuntimeDetail));
            foreach (var n in notes)
            {
                UIPanelHelper.Text(ui, left + 8f, y - 11f, n, VerdictColor(Verdict.Danger), 14, FontStyle.Bold);
                y -= 24f;
            }

            //the checks
            y = UIPanelHelper.Group(ui, left, y, w, null, GameTool.LS("libtxt999990173"));
            y -= 4f;
            var footer = bottom + (verdict == Verdict.Danger ? 52f : 28f);
            if (rows.Count == 0)
            {
                UIPanelHelper.Box(ui, left, y, w, CARD_H, colors.Card);
                Icon(UIIconHelper.Get(UIIconHelper.Icon.Info), left + 30f, y - CARD_H / 2f, 30f);
                UIPanelHelper.Text(ui, left + 58f, y - CARD_H / 2f, GameTool.LS("libtxt999990162"), colors.Text, 14);
                y -= CARD_H + CARD_GAP;
            }
            foreach (var r in rows)
            {
                var reason = Reason(r);
                var h = reason == null ? CARD_H : CARD_H_REASON;
                if (y - h < footer) break;
                var rc = RowColor(r);
                UIPanelHelper.Box(ui, left, y, w, h, colors.Card);
                UIPanelHelper.Box(ui, left, y, 4f, h, rc);
                Icon(RowIcon(r), left + 30f, y - h / 2f, 30f);
                UIPanelHelper.Text(ui, left + 58f, y - 19f, CardTitle(r), colors.Text, 17, FontStyle.Bold);
                UIPanelHelper.Text(ui, left + 58f, y - 42f, Description(r), colors.Note, 13);
                if (reason != null) UIPanelHelper.Text(ui, left + 58f, y - 62f, reason, rc, 13, FontStyle.Italic);
                //the chip
                var chipLeft = right - CHIP_W - 14f;
                var chipTop = y - (h - CHIP_H) / 2f;
                UIPanelHelper.Box(ui, chipLeft, chipTop, CHIP_W, CHIP_H, rc);
                UIPanelHelper.Center(ui, chipLeft + CHIP_W / 2f, chipTop - CHIP_H / 2f,
                    StateText(r.State), Color.white, 14, FontStyle.Bold);
                y -= h + CARD_GAP;
            }

            //the bottom: the warning of malware, the legend
            if (verdict == Verdict.Danger)
                UIPanelHelper.Text(ui, left + 8f, bottom + 36f, GameTool.LS("libtxt999990163"), VerdictColor(Verdict.Danger), 14, FontStyle.Bold);
            UIPanelHelper.Text(ui, left + 8f, bottom + 12f, GameTool.LS("libtxt999990159"), colors.Grey, 12, FontStyle.Italic);
        }

        /// <summary>The icon of a verdict (UIIconHelper): a green check mark (Confirmed), an amber '!' (Warning), a red cross (Danger).</summary>
        public static Sprite VerdictIcon(Verdict v) =>
            UIIconHelper.Get(v == Verdict.Confirmed ? UIIconHelper.Icon.Ok : v == Verdict.Warning ? UIIconHelper.Icon.Warning : UIIconHelper.Icon.Danger);

        /// <summary>The icon of a check: passed, not verified, problem, not ended.</summary>
        public static Sprite RowIcon(CheckRow r) =>
            UIIconHelper.Get(r.State == RowState.Passed ? UIIconHelper.Icon.Ok : r.State == RowState.Unverified ? UIIconHelper.Icon.Warning
                : r.State == RowState.Problem ? UIIconHelper.Icon.Danger : UIIconHelper.Icon.Pending);

        #endregion
    }
}
