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
    /// The problems show in a window, once a day (2.4.18: no more text in the corner of the screen), and the result of each check of a mod in its check window (its title button, whose icon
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
        /// <summary>The problems the player chose to ignore and the last day the window asked (2.4.18: WarningState), in the global cache folder of ModLib.</summary>
        public const string IGNORED_FILE = "signature.ignored.json";
        private const string MODLIB_ID = "flQrxq";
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
        /// <summary>The files and the code of the checked mods are checked again this often in the background (ms): a change after the start.</summary>
        public const int RECHECK_MS = 300000;

        /// <summary>
        /// DEV_ENV read once, when ModLib starts its checks, from the process and from the user and machine variables: a mod
        /// that sets it later in the game (Environment.SetEnvironmentVariable) changes nothing.
        /// </summary>
        private static readonly bool _devMachine = ReadDevEnv();

        private static bool ReadDevEnv()
        {
            foreach (var target in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
            {
                try { if (Environment.GetEnvironmentVariable(DEV_ENV, target) == "1") return true; }
                catch { /*a target not readable: the next one*/ }
            }
            return false;
        }

        /// <summary>The machine of an author (DEV_ENV set when the game started).</summary>
        public static bool IsDevMachine => _devMachine;

        public enum FilesStatus { Unsigned, Pending, Valid, NoKey, Tampered, BadSignature, WrongMod, Malformed, SignatureRemoved, VersionRevoked, KeyRevoked }
        /// <summary>Source: KeyChanged (2.4.13) a key not pinned before and endorsed by none of the pinned keys, or a pinned key id with another public key.</summary>
        public enum SourceStatus { NotDeclared, Pending, Verified, Unreachable, NotHttps, BadSource, Unsigned, UnknownKey, KeyRevoked, VersionRevoked, BadSignature, DomainChanged, NoKeys, KeyChanged }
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
            /// <summary>The id of the key of before that endorsed this key (2.4.13: a new key is pinned only when endorsed).</summary>
            [JsonProperty("endorsedBy", NullValueHandling = NullValueHandling.Ignore)] public string EndorsedBy { get; set; }
            /// <summary>base64url signature by the key EndorsedBy of EndorsementBytes(modId, id, publicKey).</summary>
            [JsonProperty("endorsement", NullValueHandling = NullValueHandling.Ignore)] public string Endorsement { get; set; }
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
            /// <summary>
            /// The keys trusted (id -> public key, 2.4.13): the keys of the first key source seen, then each new key endorsed by
            /// one of them (or trusted by the player). A key source of the domain cannot replace them unseen.
            /// </summary>
            public Dictionary<string, string> Keys { get; set; }
            /// <summary>The ids of the keys seen revoked once: revoked for good (a key source cannot take a revocation back).</summary>
            public List<string> RevokedKeys { get; set; }
        }

        /// <summary>
        /// A DLL that patched the checks of ModLib or the code of a checked mod (2.4.21): what the player trusts or not.
        /// Never changed once made (MergePatchers makes new ones).
        /// </summary>
        public class Patcher
        {
            /// <summary>"assembly|SHA-256 of its DLL" (its module version id when it has no file): another version is asked again. Null: not known, never trusted.</summary>
            public string Id { get; set; }
            /// <summary>The name for the player: the mod and its version when the DLL tells them, and the assembly.</summary>
            public string Name { get; set; }
            /// <summary>What it patched: "Harmony id (assembly)|type.method".</summary>
            public List<string> Patches { get; set; } = new List<string>();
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
            /// <summary>The result of the DLL alone, whatever patched the code: what counts when the player trusts the Patchers.</summary>
            public RuntimeStatus Dll { get; set; } = RuntimeStatus.Pending;
            public string DllDetail { get; set; }
            /// <summary>Who patched the code of the mod (Runtime Patched); replaced as a whole.</summary>
            public Patcher[] Patchers { get; set; } = new Patcher[0];
            /// <summary>The mods this mod trusts (SIGNATURE_TRUSTS) -> their result.</summary>
            public Dictionary<string, Peer> Peers { get; set; } = new Dictionary<string, Peer>(StringComparer.OrdinalIgnoreCase);

            public bool Done => Files != FilesStatus.Pending && Source != SourceStatus.Pending && Steam != SteamStatus.Pending &&
                Runtime != RuntimeStatus.Pending && Peers.Values.All(x => x.Status != PeerStatus.Pending);
            /// <summary>A change the player may accept (new domain, new publisher).</summary>
            public bool HasChange => Source == SourceStatus.DomainChanged || Source == SourceStatus.KeyChanged || Steam == SteamStatus.PublisherChanged;
            /// <summary>The exact bytes of the manifest read at the start (the later checks: the manifest not changed since).</summary>
            internal byte[] ManifestBytes;
            /// <summary>The key source with keys not pinned (KeyChanged): its keys are pinned when the player trusts the change.</summary>
            internal KeySource PendingSource;

            /// <summary>The same result (a shallow copy, only to read) with the code as the DLL alone tells it.</summary>
            internal Info WithoutPatches()
            {
                lock (this)
                {
                    var c = (Info)MemberwiseClone();
                    c.Runtime = Dll;
                    c.RuntimeDetail = DllDetail;
                    return c;
                }
            }

            /// <summary>
            /// A copy of this result (its pin, manifest and peers too): what Get / Mods / OnChecked give, so that a change made
            /// by a mod changes its copy, never the result ModLib shows.
            /// </summary>
            public Info Copy()
            {
                lock (this)
                {
                    var c = (Info)MemberwiseClone();
                    c.ManifestBytes = null;
                    c.PendingSource = null;
                    c.Pin = Pin == null ? null : JsonConvert.DeserializeObject<Pin>(JsonConvert.SerializeObject(Pin));
                    c.Manifest = Manifest == null ? null : JsonConvert.DeserializeObject<Manifest>(JsonConvert.SerializeObject(Manifest));
                    c.Patchers = Patchers.Select(x => new Patcher { Id = x.Id, Name = x.Name, Patches = new List<string>(x.Patches) }).ToArray();
                    c.Peers = new Dictionary<string, Peer>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in Peers)
                    {
                        var p = kv.Value;
                        c.Peers[kv.Key] = new Peer
                        {
                            ModId = p.ModId,
                            Anchor = p.Anchor == null ? null : new Anchor { Keys = new List<string>(p.Anchor.Keys), Publishers = new List<string>(p.Anchor.Publishers) },
                            Folder = p.Folder,
                            Loaded = p.Loaded,
                            Status = p.Status,
                            Detail = p.Detail,
                        };
                    }
                    return c;
                }
            }

            public override string ToString() => $"{ModId}: files {Files}{(FilesDetail != null ? $" ({FilesDetail})" : string.Empty)}, source {Source} {Domain}{(SourceDetail != null ? $" ({SourceDetail})" : string.Empty)}, steam {Steam} {WorkshopId} {PublisherName ?? PublisherId}, code {Runtime}{(RuntimeDetail != null ? $" ({RuntimeDetail})" : string.Empty)}" +
                string.Concat(Peers.Values.Select(p => $", peer {p.ModId} {p.Status}{(p.Detail != null ? $" ({p.Detail})" : string.Empty)}"));
        }

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, Info> _mods = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
        private static readonly DateTime _started = DateTime.UtcNow;

        /// <summary>The mods checked (signed, with a key source, or signed once): copies (Info.Copy), a change of them changes nothing.</summary>
        public static List<Info> Mods => LiveMods.Select(x => x.Copy()).ToList();

        /// <summary>The result of a mod now: a copy (Info.Copy), a change of it changes nothing; null when the mod is not checked.</summary>
        public static Info Get(string modId) => Live(modId)?.Copy();

        /// <summary>The results ModLib keeps and shows (never given to the mods: Mods / Get give copies).</summary>
        private static List<Info> LiveMods { get { lock (_lock) return _mods.Values.ToList(); } }

        private static Info Live(string modId) { lock (_lock) return modId != null && _mods.TryGetValue(modId, out var i) ? i : null; }

        /// <summary>A check of a mod ended (worker thread): a copy of its result.</summary>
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
        public static List<string> CheckFiles(Manifest m, string folder) => CheckFiles(m, folder, out _);

        /// <summary>
        /// CheckFiles, and the unlisted files that are not code (<paramref name="extras"/>: a config, a text, an image added to
        /// the folder; not a sign of a changed code, but not the author's: shown as not verified).
        /// </summary>
        public static List<string> CheckFiles(Manifest m, string folder, out List<string> extras)
        {
            var problems = new List<string>();
            extras = new List<string>();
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
                    if (listed.Contains(rel) || IsIgnored(rel)) continue;
                    if (IsCode(rel)) problems.Add($"added {rel}");
                    else extras.Add(rel);
                }
            }
            return problems;
        }

        /// <summary>The smallest RSA modulus of a signing key (bytes): RSA-2048.</summary>
        public const int MIN_KEY_BYTES = 256;

        /// <summary>
        /// The signature (base64url, RSASSA-PKCS1-v1_5 SHA-256) of the bytes of a manifest, with a public key (base64url
        /// modulus, RSA-2048 or larger: a smaller key is refused).
        /// </summary>
        public static bool VerifySignature(byte[] manifest, string signature, string publicKey)
        {
            try
            {
                var modulus = LicenseHelper.FromBase64Url(LicenseHelper.CleanKey(publicKey));
                if (modulus.SkipWhile(b => b == 0).Count() < MIN_KEY_BYTES) return false;
                return LicenseHelper.VerifyRsaSha256(manifest, LicenseHelper.FromBase64Url(LicenseHelper.CleanKey(signature)), modulus);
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

        /// <summary>The bytes a key endorses a new key with (the same in endorse / new-signing-key.ps1): its mod, id and public key.</summary>
        public static byte[] EndorsementBytes(string modId, string keyId, string publicKey) =>
            new UTF8Encoding(false).GetBytes($"modlib-key-endorsement/v1\n{(modId ?? string.Empty).ToLowerInvariant()}\n{keyId}\n{LicenseHelper.CleanKey(publicKey ?? string.Empty)}");

        /// <summary>The keys of a key source against the pinned keys (PinKeys).</summary>
        public class KeyPinResult
        {
            /// <summary>The key source to check with: the trusted keys only, the revocations of before kept.</summary>
            public KeySource Effective { get; set; }
            /// <summary>The keys trusted now (id -> public key): the pinned ones and the new endorsed ones.</summary>
            public Dictionary<string, string> Trusted { get; set; }
            /// <summary>The ids of the keys revoked now or before.</summary>
            public List<string> Revoked { get; set; }
            /// <summary>The ids of the keys not trusted: new and not endorsed by a trusted key, or a trusted id with another key.</summary>
            public List<string> Changed { get; set; }
        }

        /// <summary>
        /// The keys of a key source against the keys pinned in the former starts (pure). The first time (no pin), every key is
        /// trusted. Then a new key is trusted only when endorsed (EndorsedBy / Endorsement) by a trusted key not revoked (a
        /// chain of endorsements in the same source works); a trusted id with another public key is not. A revocation stays
        /// (revoked keys and versions of before are kept). A domain taken over can then not replace the keys unseen.
        /// </summary>
        public static KeyPinResult PinKeys(string modId, KeySource source, Pin pin)
        {
            var trusted = new Dictionary<string, string>(StringComparer.Ordinal);
            if (pin?.Keys != null && pin.Keys.Count > 0)
                foreach (var kv in pin.Keys) trusted[kv.Key] = kv.Value;
            //a pin of before 2.4.13: the keys of the last key source of the pinned domain
            else if (pin?.Source?.Keys != null)
                foreach (var k in pin.Source.Keys.Where(x => !string.IsNullOrEmpty(x.Id) && !string.IsNullOrEmpty(x.PublicKey))) trusted[k.Id] = k.PublicKey;
            var revoked = new HashSet<string>(pin?.RevokedKeys ?? new List<string>(), StringComparer.Ordinal);
            foreach (var k in (pin?.Source?.Keys ?? new List<KeyEntry>()).Concat(source.Keys).Where(x => x.Revoked && x.Id != null)) revoked.Add(k.Id);
            var changed = new List<string>();
            var keys = source.Keys.Where(x => !string.IsNullOrEmpty(x.Id) && !string.IsNullOrEmpty(x.PublicKey)).ToList();
            if (trusted.Count == 0)
            {
                foreach (var k in keys) trusted[k.Id] = k.PublicKey;
            }
            else
            {
                foreach (var k in keys)
                    if (trusted.TryGetValue(k.Id, out var pk) && LicenseHelper.CleanKey(pk) != LicenseHelper.CleanKey(k.PublicKey)) changed.Add(k.Id);
                var pending = keys.Where(k => !trusted.ContainsKey(k.Id)).ToList();
                for (var progress = true; progress && pending.Count > 0;)
                {
                    progress = false;
                    foreach (var k in pending.ToList())
                    {
                        if (string.IsNullOrEmpty(k.EndorsedBy) || revoked.Contains(k.EndorsedBy) || !trusted.TryGetValue(k.EndorsedBy, out var by)) continue;
                        if (!VerifySignature(EndorsementBytes(modId, k.Id, k.PublicKey), k.Endorsement ?? string.Empty, by)) continue;
                        trusted[k.Id] = k.PublicKey;
                        pending.Remove(k);
                        progress = true;
                    }
                }
                changed.AddRange(pending.Select(k => k.Id));
            }
            var revokedVersions = (pin?.Source?.RevokedVersions ?? new List<string>()).Concat(source.RevokedVersions)
                .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return new KeyPinResult
            {
                Trusted = trusted,
                Revoked = revoked.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                Changed = changed.Distinct(StringComparer.Ordinal).ToList(),
                Effective = new KeySource
                {
                    ModId = source.ModId,
                    WorkshopIds = source.WorkshopIds,
                    Keys = trusted.Select(kv => new KeyEntry { Id = kv.Key, PublicKey = kv.Value, Revoked = revoked.Contains(kv.Key) }).ToList(),
                    RevokedVersions = revokedVersions,
                },
            };
        }

        /// <summary>
        /// A key source address: https; http to this machine only on the machine of an author (IsDevMachine): on the machine of
        /// a player a local address would be a server run by a mod in the game itself. Null when refused.
        /// </summary>
        public static Uri ParseKeyUrl(string url) => ParseKeyUrl(url, IsDevMachine);

        /// <summary>A key source address: https, or http to this machine when <paramref name="allowLoopback"/>; null when refused.</summary>
        public static Uri ParseKeyUrl(string url, bool allowLoopback)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return null;
            var local = u.IsLoopback || string.Equals(u.Host, "localhost", StringComparison.OrdinalIgnoreCase);
            if (local && !allowLoopback) return null;
            if (u.Scheme == Uri.UriSchemeHttps) return u;
            if (local && u.Scheme == Uri.UriSchemeHttp) return u;
            return null;
        }

        /// <summary>
        /// The Workshop item a mod folder is in, inside the real Workshop folder of the game (WorkshopRoot: the steamapps of the
        /// Steam library the game runs from); null: not a Workshop item (a local mod, or a folder only named like one: a copy
        /// put in D:\x\workshop\content\1468810\&lt;item of the author&gt; must not borrow the publisher of that item).
        /// </summary>
        public static string WorkshopIdOfPath(string folder) => WorkshopIdOfPath(FinalPath(folder), WorkshopRoot);

        /// <summary>
        /// The Workshop item a mod folder is in (pure): the first folder under <paramref name="workshopRoot"/>
        /// (steamapps/workshop/content/&lt;app&gt;) when it is a number; null outside it, or without a root.
        /// </summary>
        public static string WorkshopIdOfPath(string folder, string workshopRoot)
        {
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(workshopRoot)) return null;
            try
            {
                var root = Path.GetFullPath(workshopRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
                var item = full.Substring(root.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                return item != null && item.All(char.IsDigit) ? item : null;
            }
            catch { return null; }
        }

        /// <summary>
        /// The Workshop folder of a game folder (pure): &lt;library&gt;/steamapps/common/&lt;game&gt; -&gt;
        /// &lt;library&gt;/steamapps/workshop/content/&lt;app&gt; (Steam keeps the Workshop items in the library of the game); null when
        /// the game is not in a steamapps/common folder.
        /// </summary>
        public static string WorkshopRootOfGame(string gameFolder)
        {
            if (string.IsNullOrEmpty(gameFolder)) return null;
            try
            {
                var game = new DirectoryInfo(Path.GetFullPath(gameFolder).TrimEnd('\\', '/'));
                var common = game.Parent;
                var steamapps = common?.Parent;
                if (common == null || steamapps == null || !string.Equals(common.Name, "common", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(steamapps.Name, "steamapps", StringComparison.OrdinalIgnoreCase)) return null;
                return Path.Combine(steamapps.FullName, "workshop", "content", STEAM_APP_ID);
            }
            catch { return null; }
        }

        private static string _workshopRoot;
        private static bool _workshopRootRead;

        /// <summary>
        /// The folders the game may run from, the surest first: the parent of Application.dataPath (Unity: the names as they
        /// are, Chinese included), the base folder of the domain, the folder of the game process (its path may lose the
        /// characters that are not ANSI under Mono: 鬼谷八荒 -&gt; ????).
        /// </summary>
        private static List<string> GameFolderCandidates()
        {
            var rs = new List<string>();
            //each folder as the game sees it and, first, its real path (run-game.ps1 starts the game through the junction
            //%LOCALAPPDATA%\ggbh-game-link: a path of ASCII for MelonLoader)
            void Add(Func<string> get)
            {
                try
                {
                    var x = get();
                    if (string.IsNullOrEmpty(x)) return;
                    var real = FinalPath(x);
                    if (!string.Equals(real, x, StringComparison.OrdinalIgnoreCase)) rs.Add(real);
                    rs.Add(x);
                }
                catch (Exception ex) { rs.Add($"({ex.GetType().Name}: {ex.Message})"); }
            }
            Add(() => Path.GetDirectoryName(Application.dataPath.Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar)));
            Add(() => AppDomain.CurrentDomain.BaseDirectory);
            Add(() => Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName));
            return rs;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(IntPtr file, StringBuilder path, uint size, uint flags);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>
        /// The real path of a folder or file, junctions and symbolic links followed (Windows: GetFinalPathNameByHandle); the
        /// path as it is when it cannot be resolved (another system, a missing folder).
        /// </summary>
        public static string FinalPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            try
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT) return path;
                //FILE_SHARE_READ | WRITE | DELETE, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS (a folder can be opened)
                var h = CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
                if (h == IntPtr.Zero || h == new IntPtr(-1)) return path;
                try
                {
                    var sb = new StringBuilder(1024);
                    var n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
                    if (n == 0 || n >= sb.Capacity) return path;
                    var real = sb.ToString();
                    if (real.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) real = @"\\" + real.Substring(8);
                    else if (real.StartsWith(@"\\?\", StringComparison.Ordinal)) real = real.Substring(4);
                    return real;
                }
                finally { CloseHandle(h); }
            }
            catch { return path; }
        }

        /// <summary>
        /// The real Workshop folder of the game (WorkshopRootOfGame of the folder the game runs from: GameFolderCandidates),
        /// read once (on the main thread at the first Register: Application.dataPath); null when the game is not run from a
        /// Steam library (no Workshop item then).
        /// </summary>
        public static string WorkshopRoot
        {
            get
            {
                if (_workshopRootRead) return _workshopRoot;
                var tried = GameFolderCandidates();
                _workshopRoot = tried.Select(WorkshopRootOfGame).FirstOrDefault(x => x != null);
                _workshopRootRead = true;
                if (_workshopRoot == null) Log($"the game does not run from a Steam library: no mod is a Workshop item (game folders tried: {string.Join(" | ", tried)})");
                else Log($"Workshop folder of the game: {_workshopRoot}");
                return _workshopRoot;
            }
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
            s == SourceStatus.UnknownKey || s == SourceStatus.KeyRevoked || s == SourceStatus.VersionRevoked || s == SourceStatus.BadSignature || s == SourceStatus.DomainChanged || s == SourceStatus.KeyChanged;
        public static bool IsProblem(SteamStatus s) => s == SteamStatus.NotListed || s == SteamStatus.PublisherChanged;
        public static bool IsProblem(RuntimeStatus s) => s == RuntimeStatus.AssemblyChanged || s == RuntimeStatus.Patched;
        public static bool IsProblem(PeerStatus s) => s == PeerStatus.Fake;
        public static bool HasProblem(Info i) => IsProblem(i.Files) || IsProblem(i.Source) || IsProblem(i.Steam) || IsProblem(i.Runtime) ||
            i.Peers.Values.Any(x => IsProblem(x.Status));

        /// <summary>
        /// The problems of now, a key each (pure, in no language): what the player ignores. The key holds what was found (the
        /// result, its detail, the version of the mod, the domain, the publisher, the patched method): another problem has
        /// another key, it is warned again. corePatches: the patches of the checks of ModLib ("who|method").
        /// </summary>
        public static List<string> ProblemKeys(IEnumerable<Info> mods, IEnumerable<string> corePatches)
        {
            var rs = new List<string>();
            foreach (var c in corePatches ?? Enumerable.Empty<string>()) rs.Add($"core|{c}");
            foreach (var i in (mods ?? Enumerable.Empty<Info>()).Where(x => x != null))
            {
                if (IsProblem(i.Files)) rs.Add($"{i.ModId}|files|{i.Files}|{i.Manifest?.Version}|{i.FilesDetail}");
                if (IsProblem(i.Source)) rs.Add($"{i.ModId}|source|{i.Source}|{i.Manifest?.Version}|{i.Domain}|{i.SourceDetail}");
                if (IsProblem(i.Steam)) rs.Add($"{i.ModId}|steam|{i.Steam}|{i.WorkshopId}|{i.PublisherId}");
                if (IsProblem(i.Runtime)) rs.Add($"{i.ModId}|code|{i.Runtime}|{i.Manifest?.Version}|{i.RuntimeDetail}");
                foreach (var p in i.Peers.Values.Where(x => IsProblem(x.Status))) rs.Add($"{i.ModId}|peer|{p.ModId}|{p.Status}|{p.Detail}");
            }
            return rs.Distinct().ToList();
        }

        /// <summary>The warnings are hidden (pure): there are problems, and the player ignored every one of them.</summary>
        public static bool AllIgnored(ICollection<string> keys, ICollection<string> ignored) =>
            keys != null && ignored != null && keys.Count > 0 && keys.All(ignored.Contains);

        /// <summary>The day of a date, as WarningState.Asked keeps it (pure).</summary>
        public static string DayKey(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The window of the problems may open (pure): not asked today yet, a problem, not every one of them ignored.</summary>
        public static bool ShouldAsk(ICollection<string> keys, ICollection<string> ignored, string asked, DateTime now) =>
            keys != null && keys.Count > 0 && asked != DayKey(now) && !AllIgnored(keys, ignored);

        /// <summary>The patchers the player did not trust (pure); one without id is never trusted.</summary>
        public static List<Patcher> Untrusted(IEnumerable<Patcher> patchers, ICollection<string> trusted) =>
            (patchers ?? Enumerable.Empty<Patcher>()).Where(x => x.Id == null || trusted == null || !trusted.Contains(x.Id)).ToList();

        /// <summary>The code of a mod is patched, only by DLLs the player trusts (pure).</summary>
        public static bool PatchedByTrusted(Info i, ICollection<string> trusted) =>
            i != null && i.Runtime == RuntimeStatus.Patched && i.Patchers.Length > 0 && Untrusted(i.Patchers, trusted).Count == 0;

        /// <summary>A result as the trust of the player makes it (pure): the patches trusted are no problem, a changed DLL stays one.</summary>
        public static Info WithTrust(Info i, ICollection<string> trusted) => PatchedByTrusted(i, trusted) ? i.WithoutPatches() : i;

        /// <summary>The patchers known and the ones found now, one by DLL (pure); the same array when nothing is new.</summary>
        public static Patcher[] MergePatchers(Patcher[] known, IEnumerable<Patcher> found)
        {
            var rs = known.ToList();
            var changed = false;
            foreach (var f in found)
            {
                var at = rs.FindIndex(x => x.Id == f.Id && x.Name == f.Name);
                if (at < 0) rs.Add(new Patcher { Id = f.Id, Name = f.Name, Patches = f.Patches.Distinct().ToList() });
                else
                {
                    var added = f.Patches.Except(rs[at].Patches).ToList();
                    if (added.Count == 0) continue;
                    rs[at] = new Patcher { Id = f.Id, Name = f.Name, Patches = rs[at].Patches.Concat(added).ToList() };
                }
                changed = true;
            }
            return changed ? rs.ToArray() : known;
        }

        /// <summary>
        /// The patches are the only problem (pure), by DLLs that can be trusted: the window asks whether to trust them, instead
        /// of whether to ignore the warnings. bad: the mods with a problem; patchers: the ones not trusted.
        /// </summary>
        public static bool OnlyPatches(IEnumerable<Info> bad, ICollection<Patcher> patchers) =>
            patchers.Count > 0 && patchers.All(x => x.Id != null) && bad.All(x => !HasProblem(x.WithoutPatches()));

        /// <summary>What the player chose about the warnings (IGNORED_FILE).</summary>
        public class WarningState
        {
            /// <summary>The last day the window asked (DayKey, local time): once a day at most.</summary>
            [JsonProperty("asked")] public string Asked { get; set; }
            /// <summary>The problems ignored (ProblemKeys).</summary>
            [JsonProperty("ignored")] public HashSet<string> Ignored { get; set; } = new HashSet<string>();
            /// <summary>The DLLs trusted to patch the game (Patcher.Id, 2.4.21); replaced as a whole.</summary>
            [JsonProperty("trusted")] public HashSet<string> Trusted { get; set; } = new HashSet<string>();
        }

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
        public static List<CheckRow> Evaluate(string modId, Info info, IEnumerable<Info> mods, string corePatchedBy) =>
            Evaluate(modId, info, mods, corePatchedBy, false);

        /// <summary>
        /// Evaluate, with patches the player trusts (2.4.21: trustedPatches; info: WithTrust): a check that passed is then not
        /// verified (amber), never green; a problem stays one.
        /// </summary>
        public static List<CheckRow> Evaluate(string modId, Info info, IEnumerable<Info> mods, string corePatchedBy, bool trustedPatches)
        {
            var rows = new List<CheckRow>();
            var patched = corePatchedBy != null || info?.Runtime == RuntimeStatus.Patched;
            void Add(CheckKind kind, bool pending, bool ok, bool problem, string status, string detail, string subject = null, string publisher = null) =>
                rows.Add(new CheckRow
                {
                    Kind = kind,
                    Ok = pending && !patched ? (bool?)null : ok && !patched && !trustedPatches,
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
        public static List<CheckRow> CheckRows(string modId)
        {
            var trusted = State().Trusted;
            var info = Live(modId);
            return Evaluate(modId, WithTrust(info, trusted), LiveMods, WhoPatched(Untrusted(_corePatchers, trusted)), TrustedPatchers(info).Length > 0);
        }

        /// <summary>The DLLs the player trusts that patched the checks of ModLib or the code of this mod.</summary>
        private static Patcher[] TrustedPatchers(Info info)
        {
            var trusted = State().Trusted;
            var all = info == null ? _corePatchers : MergePatchers(_corePatchers, info.Patchers);
            return all.Where(x => x.Id != null && trusted.Contains(x.Id)).ToArray();
        }

        /// <summary>Who patched ("Harmony id (assembly), ..."), null: nobody (pure).</summary>
        private static string WhoPatched(ICollection<Patcher> patchers) => patchers.Count == 0 ? null :
            string.Join(", ", patchers.SelectMany(x => x.Patches).Select(x => x.Substring(0, x.LastIndexOf('|'))).Distinct());

        /// <summary>The verdict of a loaded mod now.</summary>
        public static Verdict VerdictOf(string modId) => VerdictOf(CheckRows(modId));

        /// <summary>The ids of every mod with a check: registered, or declared trusted by a registered mod.</summary>
        public static List<string> CheckedModIds()
        {
            var mods = LiveMods;
            return mods.Select(x => x.ModId).Concat(mods.SelectMany(x => x.Peers.Values.Where(p => p.Status != PeerStatus.Missing).Select(p => p.ModId)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Namespaces of the framework the checks run on: a patch of them changes the results (the hashes, files, HTTP, JSON,
        /// LINQ, texts and regular expressions, reflection, and Harmony itself: a patch of GetAllPatchedMethods hides the others).
        /// </summary>
        private static readonly string[] _protectedNamespaces = { "System.Security.Cryptography", "System.Net", "System.IO", "System.Numerics", "Newtonsoft.Json",
            "System.Linq", "System.Text", "System.Reflection", "HarmonyLib" };

        /// <summary>
        /// Types the checks run on: ModLib's checks and the helpers they ask (the folder of a mod, the cache folder of the pins,
        /// the icon of the title button), and the framework types of every call (strings, conversions, the environment).
        /// </summary>
        private static readonly Type[] _protectedTypes = { typeof(ModSignatureHelper), typeof(LicenseHelper), typeof(AssemblyHelper), typeof(CacheHelper),
            typeof(TitleScreenKit), typeof(ModTrustWindow), typeof(string), typeof(Convert), typeof(Environment), typeof(Array) };

        /// <summary>Types of the game the checks ask (the mod manager: the folders and the loaded mods), known at the first Register.</summary>
        private static readonly HashSet<Type> _protectedGameTypes = new HashSet<Type>();

        /// <summary>
        /// A method the checks of ModLib depend on (ModSignatureHelper, LicenseHelper, the helpers they ask, the hashes, files,
        /// HTTP, JSON, LINQ and Harmony they run on, the mod manager of the game).
        /// </summary>
        public static bool IsProtectedCheck(MethodBase method)
        {
            var t = method?.DeclaringType;
            if (t == null) return false;
            for (var o = t; o != null; o = o.DeclaringType)
            {
                if (_protectedTypes.Contains(o)) return true;
                lock (_protectedGameTypes) if (_protectedGameTypes.Contains(o)) return true;
            }
            var ns = t.Namespace ?? string.Empty;
            return _protectedNamespaces.Any(x => ns == x || ns.StartsWith(x + ".", StringComparison.Ordinal));
        }

        /// <summary>
        /// An assembly is the code of a mod folder (pure): loaded from that folder, or the same bytes (SHA-256) as the DLL of the
        /// same name in its ModCode/dll (ModLib may run a copy of a mod from its own folder). A name is not enough: any mod can
        /// name its DLL MOD_&lt;id of another mod&gt;.
        /// </summary>
        public static bool IsAssemblyOfFolder(string folder, string location)
        {
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(location) || !File.Exists(location)) return false;
            var root = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(location);
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
            var same = Path.Combine(root, "ModCode", "dll", Path.GetFileName(full));
            return File.Exists(same) && string.Equals(Sha256HexOfFile(same), Sha256HexOfFile(full), StringComparison.OrdinalIgnoreCase);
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
            _ = WorkshopRoot;
            //the mod manager of the game tells the folders and the loaded mods: a patch of it changes the results
            try { var gameMod = g.mod?.GetType(); if (gameMod != null) lock (_protectedGameTypes) _protectedGameTypes.Add(gameMod); }
            catch (Exception ex) { Log($"mod manager of the game not watched: {ex.Message}"); }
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
            //the patches before the checks run and after they ended: a patch made for the checks and removed before the
            //scan of the main thread is seen
            SafeScan();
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
                    info.ManifestBytes = manifestBytes;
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
            SafeScan();
            if (info.Manifest != null && !info.Pin.Signed) info.Pin.Signed = true;
            WritePin(info);
            Log(info.ToString());
            try { OnChecked?.Invoke(info.Copy()); } catch (Exception ex) { Log($"OnChecked: {ex.Message}"); }
        }

        /// <summary>Files (offline): hashes against the manifest, signature against the keys kept from the last key source.</summary>
        private static void CheckFilesFlow(Info info, byte[] manifestBytes, string signature, KeySource kept)
        {
            try
            {
                if (manifestBytes == null) { info.Files = info.Pin.Signed && !IsDevMachine ? FilesStatus.SignatureRemoved : FilesStatus.Unsigned; return; }
                if (info.Manifest == null || string.IsNullOrWhiteSpace(signature)) { info.Files = FilesStatus.Malformed; return; }
                var problems = CheckFiles(info.Manifest, info.Folder, out var extras);
                if (problems.Count > 0)
                {
                    info.Files = FilesStatus.Tampered;
                    info.FilesDetail = ShortList(problems, 5);
                    return;
                }
                var status = kept == null ? FilesStatus.NoKey : CheckWithSource(manifestBytes, signature, info.Manifest, kept, info.ModId);
                //files added that are not code (a translation, a config, files left by a former version): the game does not
                //run them, so the check still passes; logged only
                if (extras.Count > 0) Log($"{info.ModId}: files not signed (not code, not checked): {ShortList(extras, 5)}");
                info.Files = status;
            }
            catch (Exception ex) { info.Files = FilesStatus.Malformed; info.FilesDetail = ex.Message; }
        }

        /// <summary>The first <paramref name="max"/> items of a list, and how many more.</summary>
        private static string ShortList(IList<string> items, int max) =>
            string.Join(", ", items.Take(max)) + (items.Count > max ? $" (+{items.Count - max})" : string.Empty);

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

                //the keys of this domain against the pinned keys (a new key endorsed by a pinned one), kept for the offline
                //check of the next starts: only the trusted keys, the revocations of before kept
                KeyPinResult pinned;
                lock (info)
                {
                    pinned = PinKeys(info.ModId, source, info.Pin);
                    info.Pin.Domain = info.Domain;
                    info.Pin.Keys = pinned.Trusted;
                    info.Pin.RevokedKeys = pinned.Revoked;
                    info.Pin.Source = pinned.Effective;
                    info.Pin.SourceAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    info.PendingSource = pinned.Changed.Count > 0 ? source : null;
                }
                if (pinned.Changed.Count > 0)
                {
                    info.Source = SourceStatus.KeyChanged;
                    info.SourceDetail = string.Join(", ", pinned.Changed);
                    return;
                }
                if (source.Keys.Count == 0) { info.Source = SourceStatus.NoKeys; return; }
                if (manifestBytes == null || info.Manifest == null || string.IsNullOrWhiteSpace(signature)) { info.Source = SourceStatus.Unsigned; return; }
                info.Source = ToSourceStatus(CheckWithSource(manifestBytes, signature, info.Manifest, pinned.Effective, info.ModId));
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
            var (status, detail) = ComputeRuntime(info);
            lock (info)
            {
                info.Dll = status;
                info.DllDetail = detail;
                //a patch found meanwhile stays shown
                if (info.Runtime == RuntimeStatus.Patched) return;
                info.Runtime = status;
                info.RuntimeDetail = detail;
            }
        }

        /// <summary>The DLLs running against the manifest (CheckRuntimeFlow, RecheckOffline).</summary>
        private static (RuntimeStatus status, string detail) ComputeRuntime(Info info)
        {
            try
            {
                //the mod; for the Workshop item of ModLib, ModLib.dll too (the checks themselves)
                var assemblies = new List<Assembly> { info.Assembly };
                var modLib = typeof(ModSignatureHelper).Assembly;
                if (ModMaster.ModObj != null && string.Equals(info.ModId, ModMaster.ModObj.ModId, StringComparison.OrdinalIgnoreCase) && !assemblies.Contains(modLib)) assemblies.Add(modLib);
                var locations = assemblies.Where(x => x != null).Select(x => x.Location).ToList();
                if (info.Manifest == null || locations.Count == 0 || locations.Any(x => string.IsNullOrEmpty(x) || !File.Exists(x))) return (RuntimeStatus.NotChecked, null);
                var problems = new List<string>();
                foreach (var location in locations)
                {
                    var name = Path.GetFileName(location);
                    var listed = info.Manifest.Files.FirstOrDefault(kv => string.Equals(Path.GetFileName(kv.Key.Replace('\\', '/')), name, StringComparison.OrdinalIgnoreCase) &&
                        IsCode(kv.Key.Replace('\\', '/')));
                    if (listed.Key == null) problems.Add($"{name} not signed");
                    else if (!string.Equals(Sha256HexOfFile(location), listed.Value, StringComparison.OrdinalIgnoreCase)) problems.Add($"{name} changed");
                }
                return problems.Count > 0 ? (RuntimeStatus.AssemblyChanged, string.Join(", ", problems)) : (RuntimeStatus.Intact, null);
            }
            catch (Exception ex) { return (RuntimeStatus.NotChecked, ex.Message); }
        }

        /// <summary>ScanPatches(force) on a worker: an error is logged, never thrown.</summary>
        private static void SafeScan()
        {
            try { ScanPatches(true); }
            catch (Exception ex) { Log($"patches: {ex.Message}"); }
        }

        private static DateTime _lastRecheck = DateTime.UtcNow;
        private static int _rechecking;

        /// <summary>
        /// Every RECHECK_MS (from Watch), in the background: the offline checks of every checked mod again (RecheckOffline),
        /// between two scans of the patches. A check made at the start cannot be changed later unseen: a file changed on the
        /// disk, a check patched for the start and unpatched.
        /// </summary>
        private static void StartRecheck()
        {
            if ((DateTime.UtcNow - _lastRecheck).TotalMilliseconds < RECHECK_MS) return;
            if (System.Threading.Interlocked.CompareExchange(ref _rechecking, 1, 0) != 0) return;
            _lastRecheck = DateTime.UtcNow;
            Task.Run(() =>
            {
                try
                {
                    SafeScan();
                    foreach (var i in LiveMods.Where(x => x.Done)) RecheckOffline(i);
                    SafeScan();
                }
                finally { System.Threading.Interlocked.Exchange(ref _rechecking, 0); }
            });
        }

        /// <summary>
        /// The offline checks of a mod again (worker): the manifest the same bytes, the files of the manifest, the DLLs running,
        /// the files of its peers signed by a key. A result only gets worse (a problem found now is shown; a passed check stays
        /// as the start told it).
        /// </summary>
        private static void RecheckOffline(Info info)
        {
            try
            {
                if (info.ManifestBytes != null && info.Manifest != null && !string.IsNullOrEmpty(info.Folder))
                {
                    string problem = null;
                    var mf = Path.Combine(info.Folder, MANIFEST_FILE);
                    if (!File.Exists(mf)) problem = $"missing {MANIFEST_FILE}";
                    else if (!File.ReadAllBytes(mf).SequenceEqual(info.ManifestBytes)) problem = $"changed {MANIFEST_FILE}";
                    else
                    {
                        var problems = CheckFiles(info.Manifest, info.Folder);
                        if (problems.Count > 0) problem = string.Join(", ", problems.Take(5)) + (problems.Count > 5 ? $" (+{problems.Count - 5})" : string.Empty);
                    }
                    if (problem != null)
                    {
                        var changed = false;
                        lock (info) if (!IsProblem(info.Files)) { info.Files = FilesStatus.Tampered; info.FilesDetail = problem; changed = true; }
                        if (changed) Log($"{info.ModId}: files changed during the game: {problem}");
                    }
                }
                var (status, detail) = ComputeRuntime(info);
                if (IsProblem(status))
                {
                    var changed = false;
                    lock (info)
                    {
                        //kept apart too: a patch the player trusts does not hide it
                        if (!IsProblem(info.Dll)) { info.Dll = status; info.DllDetail = detail; changed = true; }
                        if (!IsProblem(info.Runtime)) { info.Runtime = status; info.RuntimeDetail = detail; }
                    }
                    if (changed) Log($"{info.ModId}: code changed during the game: {detail}");
                }
                foreach (var peer in info.Peers.Values.Where(x => x.Status == PeerStatus.Genuine && x.Anchor?.Keys.Count > 0 && !string.IsNullOrEmpty(x.Folder)))
                {
                    var st = CheckPeerFiles(peer.ModId, peer.Folder, peer.Anchor.Keys, out var d);
                    if (st != PeerStatus.Fake) continue;
                    peer.Detail = d;
                    peer.Status = PeerStatus.Fake;
                    Log($"{info.ModId}: peer {peer.ModId} changed during the game: {d}");
                }
            }
            catch (Exception ex) { Log($"{info.ModId}: recheck: {ex.Message}"); }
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
        /// <summary>One scan at a time (main thread, and the workers of the checks before and after they run).</summary>
        private static readonly object _scanLock = new object();
        /// <summary>Who patched the checks, seen in the game: it stays shown even when the patch was removed later; replaced as a whole at each new one.</summary>
        private static volatile Patcher[] _corePatchers = new Patcher[0];
        /// <summary>The id and the name of the assemblies that patched (PatcherOf): their DLL is hashed once.</summary>
        private static readonly Dictionary<Assembly, Patcher> _patcherOf = new Dictionary<Assembly, Patcher>();
        /// <summary>An assembly is the code of a peer (IsAssemblyOfFolder), by peer folder and assembly file.</summary>
        private static readonly Dictionary<string, bool> _peerAssembly = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The methods of the checks probed one by one (GetPatchInfo): seen even when the list of the patched methods is patched.</summary>
        private static List<MethodBase> _probed;
        /// <summary>The folder of MelonLoader: the assemblies loaded from it (the loader, Harmony, its support) patch the framework for its fixes.</summary>
        private static string _loaderRoot;

        /// <summary>The mods that patched the checks of ModLib (null: none); shown first on the screen.</summary>
        public static string CorePatchedBy { get; private set; }

        /// <summary>The folder of MelonLoader (the parent folder named MelonLoader of the loader assembly); null when not found.</summary>
        private static string LoaderRoot()
        {
            if (_loaderRoot != null) return _loaderRoot.Length == 0 ? null : _loaderRoot;
            _loaderRoot = string.Empty;
            try
            {
                var loc = typeof(MelonLoader.MelonLogger).Assembly.Location;
                for (var d = string.IsNullOrEmpty(loc) ? null : new DirectoryInfo(Path.GetDirectoryName(loc)); d != null; d = d.Parent)
                {
                    if (!string.Equals(d.Name, "MelonLoader", StringComparison.OrdinalIgnoreCase)) continue;
                    _loaderRoot = d.FullName.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                    break;
                }
            }
            catch (Exception ex) { Log($"folder of MelonLoader not found: {ex.Message}"); }
            return _loaderRoot.Length == 0 ? null : _loaderRoot;
        }

        /// <summary>An assembly of the loader: ModLib, MelonLoader, Harmony, or one loaded from the folder of MelonLoader (not a mod).</summary>
        private static bool IsLoaderAssembly(Assembly a, HashSet<Assembly> loader)
        {
            if (a == null) return false;
            if (loader.Contains(a)) return true;
            var root = LoaderRoot();
            try { return root != null && !string.IsNullOrEmpty(a.Location) && Path.GetFullPath(a.Location).StartsWith(root, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>The methods of the checks of ModLib and of the patch lists of Harmony, probed one by one at each scan.</summary>
        private static List<MethodBase> ProbedMethods()
        {
            if (_probed != null) return _probed;
            var rs = new List<MethodBase>();
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            void AddType(Type t)
            {
                try
                {
                    rs.AddRange(t.GetMethods(all).Where(m => !m.IsAbstract && !m.ContainsGenericParameters));
                    foreach (var n in t.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)) AddType(n);
                }
                catch (Exception ex) { Log($"methods of {t.Name} not probed: {ex.Message}"); }
            }
            foreach (var t in new[] { typeof(ModSignatureHelper), typeof(LicenseHelper), typeof(AssemblyHelper), typeof(CacheHelper), typeof(HarmonyLib.Harmony), typeof(HarmonyLib.PatchProcessor) })
                AddType(t);
            return _probed = rs;
        }

        /// <summary>
        /// The patched methods, from two lists of Harmony and the methods of the checks probed one by one: a patch that hides
        /// itself from one list is seen by the others.
        /// </summary>
        private static List<MethodBase> PatchedMethods()
        {
            var rs = new HashSet<MethodBase>();
            try { foreach (var m in HarmonyLib.Harmony.GetAllPatchedMethods()) rs.Add(m); }
            catch (Exception ex) { Log($"patched methods (Harmony): {ex.Message}"); }
            try { foreach (var m in HarmonyLib.PatchProcessor.GetAllPatchedMethods()) rs.Add(m); }
            catch (Exception ex) { Log($"patched methods (PatchProcessor): {ex.Message}"); }
            foreach (var m in ProbedMethods())
            {
                try { if (!rs.Contains(m) && HarmonyLib.Harmony.GetPatchInfo(m) != null) rs.Add(m); }
                catch { /*a method Harmony does not know*/ }
            }
            return rs.ToList();
        }

        /// <summary>
        /// A patch of <paramref name="owner"/> made by <paramref name="from"/> is the one of a mod it trusts (an addon): 1 yes,
        /// 0 no, 2 not known yet (the peer not checked yet: the next scan tells). The assembly must be the code of the folder
        /// of that peer (IsAssemblyOfFolder), not only named MOD_&lt;peer&gt;, and the peer not Fake.
        /// </summary>
        private static int TrustedPeerPatch(Info owner, Assembly from)
        {
            var name = from?.GetName().Name;
            if (name == null) return 0;
            foreach (var p in owner.Peers.Values)
            {
                if (!string.Equals(name, $"MOD_{p.ModId}", StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Status == PeerStatus.Pending) return 2;
                if (p.Status == PeerStatus.Fake || p.Status == PeerStatus.Missing || p.Status == PeerStatus.NotDeclared) continue;
                var key = $"{p.Folder}|{from.Location}";
                if (!_peerAssembly.TryGetValue(key, out var ok))
                {
                    try { ok = IsAssemblyOfFolder(p.Folder, from.Location); }
                    catch { ok = false; }
                    _peerAssembly[key] = ok;
                }
                if (ok) return 1;
            }
            return 0;
        }

        /// <summary>The file of a mod MelonLoader 0.5.4 loaded from memory (its assembly has no location); null when it is not one.</summary>
        private static string MelonFileOf(Assembly a)
        {
#if !ML07
            try
            {
                return MelonLoader.MelonHandler.Mods.Cast<MelonLoader.MelonBase>().Concat(MelonLoader.MelonHandler.Plugins).FirstOrDefault(x => x.Assembly == a)?.Location;
            }
            catch (Exception ex) { Log($"file of {a.GetName().Name} not found: {ex.Message}"); }
#endif
            return null;
        }

        /// <summary>A DLL that patched, with one patch: its id (Patcher.Id) and its name for the player. In _scanLock.</summary>
        private static Patcher PatcherOf(Assembly from, string who, string method)
        {
            Patcher p = null;
            if (from != null && !_patcherOf.TryGetValue(from, out p))
            {
                var name = from.GetName().Name;
                p = new Patcher { Name = name };
                try
                {
                    var location = from.IsDynamic ? null : string.IsNullOrEmpty(from.Location) ? MelonFileOf(from) : from.Location;
                    if (!string.IsNullOrEmpty(location) && File.Exists(location)) p.Id = $"{name}|{Sha256HexOfFile(location)}";
                    else if (!from.IsDynamic) p.Id = $"{name}|mvid:{from.ManifestModule.ModuleVersionId}";
                }
                catch (Exception ex) { Log($"DLL of {name} not read: {ex.Message}"); }
                try
                {
                    var melon = from.GetCustomAttribute<MelonLoader.MelonInfoAttribute>();
                    var title = melon != null ? $"{melon.Name} {melon.Version}" : name.StartsWith("MOD_", StringComparison.OrdinalIgnoreCase) ? NameOf(name.Substring(4)) : null;
                    //written by the mod: no rich text, one line
                    title = title == null ? null : Regex.Replace(title, @"[<>\s]+", " ").Trim();
                    if (!string.IsNullOrEmpty(title) && title != name) p.Name = $"{title} ({name})";
                }
                catch (Exception ex) { Log($"name of {name} not read: {ex.Message}"); }
                _patcherOf[from] = p;
            }
            return new Patcher { Id = p?.Id, Name = p?.Name ?? who, Patches = new List<string> { $"{who}|{method}" } };
        }

        /// <summary>
        /// Code (patches; main thread every PATCH_SCAN_MS from Watch, and the workers of the checks before and after
        /// they run): the Harmony patches of the methods of each checked mod made by another assembly (not ModLib, not a mod
        /// it trusts), and of the checks of ModLib made by any other assembly. A patch found stays shown until the game ends.
        /// </summary>
        public static void ScanPatches(bool force = false)
        {
            lock (_scanLock)
            {
                if (!force && (DateTime.UtcNow - _lastScan).TotalMilliseconds < PATCH_SCAN_MS) return;
                _lastScan = DateTime.UtcNow;
                var modLib = typeof(ModSignatureHelper).Assembly;
                //the loader and Harmony themselves patch the framework (their fixes): known by their assembly or its folder, not by a name
                var loader = new HashSet<Assembly> { modLib, typeof(MelonLoader.MelonLogger).Assembly, typeof(HarmonyLib.Harmony).Assembly };
                var mods = LiveMods;
                var byAssembly = mods.Where(x => x.Assembly != null && x.Assembly != modLib).GroupBy(x => x.Assembly).ToDictionary(x => x.Key, x => x.ToList());
                var core = new List<Patcher>();
                var found = new Dictionary<Info, HashSet<string>>();
                var foundBy = new Dictionary<Info, List<Patcher>>();
                foreach (var method in PatchedMethods())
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
                        var patched = $"{method.DeclaringType?.FullName}.{method.Name}";
                        if (isCore && !IsLoaderAssembly(from, loader)) core.Add(PatcherOf(from, who, patched));
                        if (owners == null || from == modLib || from == target) continue;
                        foreach (var o in owners)
                        {
                            //a mod it trusts may patch it (an addon of the mod): the code of the folder of that peer
                            if (TrustedPeerPatch(o, from) != 0) continue;
                            if (!found.TryGetValue(o, out var set)) { found[o] = set = new HashSet<string>(); foundBy[o] = new List<Patcher>(); }
                            foundBy[o].Add(PatcherOf(from, who, patched));
                            set.Add($"{who}: {method.DeclaringType?.Name}.{method.Name}");
                        }
                    }
                }
                var merged = MergePatchers(_corePatchers, core);
                if (merged != _corePatchers)
                {
                    var added = merged.SelectMany(x => x.Patches).Except(_corePatchers.SelectMany(x => x.Patches));
                    Log($"checks of ModLib patched by {string.Join(", ", added)}");
                    _corePatchers = merged;
                    CorePatchedBy = WhoPatched(merged);
                }
                foreach (var kv in found)
                {
                    var detail = string.Join(", ", kv.Value.Take(3)) + (kv.Value.Count > 3 ? $" (+{kv.Value.Count - 3})" : string.Empty);
                    lock (kv.Key)
                    {
                        kv.Key.Patchers = MergePatchers(kv.Key.Patchers, foundBy[kv.Key]);
                        if (kv.Key.Runtime == RuntimeStatus.Patched && kv.Key.RuntimeDetail == detail) continue;
                        kv.Key.Runtime = RuntimeStatus.Patched;
                        kv.Key.RuntimeDetail = detail;
                    }
                    Log($"{kv.Key.ModId}: patched by {detail}");
                }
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
            var info = LiveMods.FirstOrDefault(x => x.Assembly == caller);
            if (info == null || peerModId == null || !info.Peers.TryGetValue(peerModId, out var peer)) return PeerStatus.NotDeclared;
            return peer.Status;
        }

        /// <summary>
        /// The player trusts the changes of a mod (new domain of the key source, new publisher): pinned again, checked again.
        /// Only from ModLib (the button of the window of the problems): a call of another assembly is refused (logged), a mod
        /// cannot pin a domain or a publisher in place of the player.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void AcceptChanges(Info info)
        {
            if (Assembly.GetCallingAssembly() != typeof(ModSignatureHelper).Assembly)
            {
                Log($"{info?.ModId}: AcceptChanges refused, called by {Assembly.GetCallingAssembly().GetName().Name} (only the player accepts a change)");
                return;
            }
            AcceptChangesOf(info?.ModId);
        }

        private static void AcceptChangesOf(string modId)
        {
            var info = Live(modId);
            if (info == null) return;
            lock (info)
            {
                if (info.Source == SourceStatus.DomainChanged) { info.Pin.Domain = info.Domain; info.Pin.Source = null; info.Pin.Keys = null; }
                if (info.Source == SourceStatus.KeyChanged && info.PendingSource != null)
                {
                    info.Pin.Keys = info.Pin.Keys ?? new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var k in info.PendingSource.Keys.Where(x => !string.IsNullOrEmpty(x.Id) && !string.IsNullOrEmpty(x.PublicKey))) info.Pin.Keys[k.Id] = k.PublicKey;
                    info.PendingSource = null;
                }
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

        private static bool _warned;
        /// <summary>What the player chose (IGNORED_FILE), read once; main thread.</summary>
        private static WarningState _state;

        private static WarningState State()
        {
            if (_state != null) return _state;
            WarningState state = null;
            try
            {
                var f = StateFilePath();
                if (File.Exists(f)) state = JsonConvert.DeserializeObject<WarningState>(File.ReadAllText(f));
            }
            catch (Exception ex) { Log($"ignored warnings not read: {ex.Message}"); }
            state = state ?? new WarningState();
            state.Ignored = state.Ignored ?? new HashSet<string>();
            state.Trusted = state.Trusted ?? new HashSet<string>();
            return _state = state;
        }

        private static string StateFilePath() => Path.Combine(CacheHelper.GetGlobalCacheFolderName(MODLIB_ID), IGNORED_FILE);

        private static void WriteState()
        {
            try { File.WriteAllText(StateFilePath(), JsonConvert.SerializeObject(State(), Formatting.Indented)); }
            catch (Exception ex) { Log($"ignored warnings not kept: {ex.Message}"); }
        }

        /// <summary>The player ignored warnings (they can be shown again: ShowIgnoredAgain).</summary>
        public static bool HasIgnored => State().Ignored.Count > 0;

        /// <summary>The ignored warnings are shown again: the window opens at once, whatever it asked today.</summary>
        public static void ShowIgnoredAgain()
        {
            State().Ignored.Clear();
            State().Asked = null;
            WriteState();
            Log("ignored warnings shown again");
        }

        /// <summary>The player trusted mods that patched the game (asked again: AskTrustAgain).</summary>
        public static bool HasTrusted => State().Trusted.Count > 0;

        /// <summary>No mod is trusted to patch the game any more: a problem again, the window asks at once.</summary>
        public static void AskTrustAgain()
        {
            State().Trusted = new HashSet<string>();
            State().Asked = null;
            WriteState();
            Log("mods trusted to patch the game: asked again");
        }

        /// <summary>The player trusts these DLLs to patch the game (the button of the window). Private: never a mod in place of the player.</summary>
        private static void Trust(List<Patcher> patchers)
        {
            State().Trusted = new HashSet<string>(State().Trusted.Concat(patchers.Select(x => x.Id)));
            WriteState();
            Log($"trusted by the player to patch the game: {string.Join(", ", patchers.Select(x => $"{x.Name} [{x.Id}]"))}");
        }

        /// <summary>The list of the mods asked about, for the log (pure): a line per DLL, its name and the methods it patched.</summary>
        public static string PatcherList(IEnumerable<Patcher> patchers) => string.Join("\n", patchers.Select(p =>
        {
            var methods = p.Patches.Select(x => x.Substring(x.LastIndexOf('|') + 1)).Distinct().ToList();
            return $"- {p.Name}: {ShortList(methods, 3)}";
        }));

        /// <summary>
        /// Asked once more, then the window no longer opens for these problems; the checks, the title icon and the check window
        /// stay as they are. Private: only the player ignores a warning, never a mod.
        /// </summary>
        private static void AskIgnore(List<string> keys)
        {
            g.ui.MsgBox(GameTool.LS("libtxt999990126"), GameTool.LS("libtxt999990183"), ModLib.Enum.MsgBoxButtonEnum.YesNo, () =>
            {
                State().Ignored.UnionWith(keys);
                WriteState();
                Log($"warnings ignored by the player: {string.Join(" | ", keys)}");
            });
        }

        /// <summary>
        /// Nothing since 2.4.13: no mod, ModLib included, can hide the warnings of the players; since 2.4.18 there is no overlay.
        /// Kept for the mods built against an older ModLib.
        /// </summary>
        [Obsolete("Since ModLib 2.4.13 the warnings cannot be hidden; this property does nothing.")]
        public static bool OverlayOff { get => false; set => Log("OverlayOff ignored (2.4.13: the warnings cannot be hidden)"); }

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
        private static string NameOf(string modId) => Live(modId)?.Name ?? modId;

        /// <summary>A line of rich text with the result of every check of a mod.</summary>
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
        /// The checks during the game (main thread, every second: ModMaster.OnTimeUpdate1000ms): the patches scanned again
        /// (PATCH_SCAN_MS), the files and the code checked again (RECHECK_MS). Shows nothing (2.4.18: no more text in the
        /// corner of the screen): a problem is on the title icon of the mod, in its check window and in ShowWarnings.
        /// </summary>
        public static void Watch()
        {
            try { ScanPatches(); }
            catch (Exception ex) { DebugHelper.WriteLine($"Signature: patches: {ex.Message}"); }
            try { StartRecheck(); }
            catch (Exception ex) { DebugHelper.WriteLine($"Signature: recheck: {ex.Message}"); }
        }

        /// <summary>The former name of Watch, kept for the mods built against an older ModLib.</summary>
        [Obsolete("Since ModLib 2.4.18 there is no overlay: Watch.")]
        public static void UpdateOverlay() => Watch();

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
                case SourceStatus.KeyChanged: rs.Add(string.Format(GameTool.LS("libtxt999990179"), i.Name, i.Domain ?? i.Pin.Domain, i.SourceDetail)); break;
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
        /// at most), the problems of every mod, once a day at most (2.4.18: ShouldAsk; a problem found later that day waits for the
        /// next day, the title icon shows it at once); with a change (domain, publisher) a button to trust it. The window asks whether to ignore the warnings (2.4.18; after the
        /// window of the change, when there is one), then a message box asks again (AskIgnore). When the patches of other mods are
        /// the only problem (2.4.21: OnlyPatches), the window lists these mods and asks which ones to trust instead (ModTrustWindow): trusted,
        /// they are a warning (amber), no longer a problem.
        /// </summary>
        public static void ShowWarnings()
        {
            var trustedIds = State().Trusted;
            var mods = LiveMods.Select(x => WithTrust(x, trustedIds)).ToList();
            if (!_warned && mods.Any(x => !x.Done) && (DateTime.UtcNow - _started).TotalMilliseconds < WARN_WAIT_MS) return;
            _warned = true;
            var bad = mods.Where(x => x.Done && HasProblem(x)).ToList();
            var core = Untrusted(_corePatchers, trustedIds);
            var corePatches = core.SelectMany(x => x.Patches).ToList();
            var keys = ProblemKeys(bad, corePatches);
            var patchers = MergePatchers(core.ToArray(), bad.Where(x => x.Runtime == RuntimeStatus.Patched).SelectMany(x => Untrusted(x.Patchers, trustedIds))).ToList();
            //to trust is asked even when the same patches were ignored before (2.4.18): ignored, they stay a problem
            var onlyPatches = OnlyPatches(bad, patchers);
            if (!ShouldAsk(keys, onlyPatches ? new HashSet<string>() : State().Ignored, State().Asked, DateTime.Now)) return;
            State().Asked = DayKey(DateTime.Now);
            if (onlyPatches)
            {
                var list = PatcherList(patchers);
                UICustom1.WhenFree(() =>
                {
                    ModTrustWindow.Open(patchers, Trust);
                    WriteState();
                });
                Log($"asked whether to trust: {list.Replace("\n", " | ")}");
                return;
            }
            var problems = bad.SelectMany(ProblemTexts).ToList();
            if (core.Count > 0) problems.Insert(0, string.Format(GameTool.LS("libtxt999990145"), WhoPatched(core)));
            var text = string.Join("\n\n", problems) + "\n\n" + GameTool.LS("libtxt999990140");
            var changes = bad.Where(x => x.HasChange).ToList();
            var trusted = false;
            //the day is kept once a window opened: a game closed while it waited asks again
            if (changes.Count > 0)
                UICustom1.WhenFree(() =>
                {
                    g.ui.OpenUISafe<UITextInfoLong>(UIType.TextInfoLong).InitData(GameTool.LS("libtxt999990126"), text, GameTool.LS("libtxt999990141"),
                        ActionHelper.TracedIl2Action(() => { trusted = true; foreach (var c in changes) AcceptChangesOf(c.ModId); }), true);
                    WriteState();
                });
            UICustom1.WhenFree(() =>
            {
                //a change just trusted is checked again: only the problems of the other mods and of ModLib are left to ignore
                var left = trusted ? ProblemKeys(bad.Where(x => !changes.Contains(x)), corePatches) : keys;
                if (left.Count == 0) return;
                g.ui.OpenUISafe<UITextInfoLong>(UIType.TextInfoLong).InitData(GameTool.LS("libtxt999990126"), GameTool.LS("libtxt999990182") + "\n\n" + text,
                    GameTool.LS("libtxt999990181"), ActionHelper.TracedIl2Action(() => AskIgnore(left)), true);
                WriteState();
            });
            DebugHelper.WriteLine($"Signature: problems shown: {string.Join(" | ", problems)}");
        }

        /// <summary>The short name of a check (title of its card).</summary>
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
                case nameof(SourceStatus.KeyChanged): text = GameTool.LS("libtxt999990180"); break;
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
            var info = Live(modId);
            var trustedBy = TrustedPatchers(info);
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
            UIPanelHelper.Text(ui, left + 98f, y - 62f, trustedBy.Length > 0 && verdict == Verdict.Warning ? GameTool.LS("libtxt999990185") : VerdictText(verdict), colors.Note, 14);
            y -= BANNER_H + 12f;

            //the patches: no result can be trusted; by mods the player trusts: a warning
            var notes = new List<(string text, Verdict level)>();
            var core = WhoPatched(Untrusted(_corePatchers, State().Trusted));
            if (core != null) notes.Add((string.Format(GameTool.LS("libtxt999990160"), core), Verdict.Danger));
            if (info?.Runtime == RuntimeStatus.Patched && !PatchedByTrusted(info, State().Trusted)) notes.Add((string.Format(GameTool.LS("libtxt999990161"), info.RuntimeDetail), Verdict.Danger));
            if (trustedBy.Length > 0) notes.Add((string.Format(GameTool.LS("libtxt999990186"), string.Join(", ", trustedBy.Select(x => x.Name))), Verdict.Warning));
            foreach (var n in notes)
            {
                UIPanelHelper.Text(ui, left + 8f, y - 11f, n.text, VerdictColor(n.level), 14, FontStyle.Bold);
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
