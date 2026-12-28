using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace UnitTests.ModLib
{
    /// <summary>
    /// ModSignatureHelper: the manifest of a mod folder, its signature (RSACng, as scripts/release/sign-mod.ps1 signs it),
    /// the key source, the Workshop item of a folder, the Steam result.
    /// </summary>
    [TestClass]
    public class ModSignatureHelperTests
    {
        private string _dir;
        private RSACng _rsa;
        private string _pub;

        [TestInitialize]
        public void Init()
        {
            _dir = Path.Combine(Path.GetTempPath(), "modsig-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_dir, "ModCode", "dll"));
            Directory.CreateDirectory(Path.Combine(_dir, "ModConf"));
            File.WriteAllText(Path.Combine(_dir, "ModCode", "dll", "MOD_abc.dll"), "code");
            File.WriteAllText(Path.Combine(_dir, "ModConf", "abc_conf.json"), "{}");
            _rsa = new RSACng(2048);
            _pub = LicenseHelper.ToBase64Url(_rsa.ExportParameters(false).Modulus);
        }

        [TestCleanup]
        public void Cleanup()
        {
            _rsa.Dispose();
            try { Directory.Delete(_dir, true); } catch { }
        }

        private ModSignatureHelper.Manifest MakeManifest(string version = "1.0.0")
        {
            var m = new ModSignatureHelper.Manifest { ModId = "abc", Version = version, KeyId = "k1", Issued = 1 };
            foreach (var f in Directory.GetFiles(_dir, "*", SearchOption.AllDirectories))
            {
                var rel = ModSignatureHelper.RelativePath(_dir, f);
                if (!ModSignatureHelper.IsIgnored(rel)) m.Files[rel] = ModSignatureHelper.Sha256HexOfFile(f);
            }
            return m;
        }

        private string Sign(byte[] data) => LicenseHelper.ToBase64Url(_rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        private ModSignatureHelper.KeySource Source(bool revoked = false, params string[] revokedVersions) => new ModSignatureHelper.KeySource
        {
            ModId = "abc",
            Keys = new List<ModSignatureHelper.KeyEntry> { new ModSignatureHelper.KeyEntry { Id = "k1", PublicKey = _pub, Revoked = revoked } },
            RevokedVersions = new List<string>(revokedVersions),
        };

        [TestMethod, Description("CheckFiles: the signed files pass; a changed, missing or added DLL is found; an added config is not code")]
        public void CheckFiles_Changes()
        {
            var m = MakeManifest();
            Check.Eq(0, ModSignatureHelper.CheckFiles(m, _dir).Count, "signed files");

            File.WriteAllText(Path.Combine(_dir, "ModConf", "extra.json"), "{}");
            Check.Eq(0, ModSignatureHelper.CheckFiles(m, _dir, out var extras).Count, "an added config is not code");
            Check.Eq(1, extras.Count, "an added config is an extra file");
            Check.Eq("ModConf/extra.json", extras[0], "extra file path");
            File.WriteAllText(Path.Combine(_dir, ModSignatureHelper.MANIFEST_FILE), "{}");
            ModSignatureHelper.CheckFiles(m, _dir, out extras);
            Check.Eq(1, extras.Count, "the manifest is not an extra file");

            File.WriteAllText(Path.Combine(_dir, "ModCode", "dll", "Evil.dll"), "x");
            var p = ModSignatureHelper.CheckFiles(m, _dir);
            Check.Eq(1, p.Count, "added dll");
            Check.Eq("added ModCode/dll/Evil.dll", p[0], "added dll text");
            File.Delete(Path.Combine(_dir, "ModCode", "dll", "Evil.dll"));

            File.WriteAllText(Path.Combine(_dir, "ModCode", "dll", "MOD_abc.dll"), "patched");
            Check.Eq("changed ModCode/dll/MOD_abc.dll", ModSignatureHelper.CheckFiles(m, _dir)[0], "changed dll");

            File.Delete(Path.Combine(_dir, "ModCode", "dll", "MOD_abc.dll"));
            Check.Eq("missing ModCode/dll/MOD_abc.dll", ModSignatureHelper.CheckFiles(m, _dir)[0], "missing dll");
        }

        [TestMethod, Description("VerifySignature: a key smaller than RSA-2048 is refused, even with a valid signature")]
        public void VerifySignature_MinKeySize()
        {
            var data = Encoding.UTF8.GetBytes("manifest");
            Check.True(ModSignatureHelper.VerifySignature(data, Sign(data), _pub), "RSA-2048");
            using (var small = new RSACng(1024))
            {
                var sig = LicenseHelper.ToBase64Url(small.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                var pub = LicenseHelper.ToBase64Url(small.ExportParameters(false).Modulus);
                Check.True(LicenseHelper.VerifyRsaSha256(data, LicenseHelper.FromBase64Url(sig), LicenseHelper.FromBase64Url(pub)), "valid RSA-1024 signature");
                Check.False(ModSignatureHelper.VerifySignature(data, sig, pub), "RSA-1024 refused");
            }
        }

        private static ModSignatureHelper.KeyEntry Key(string id, RSA rsa, RSA endorser = null, string endorsedBy = null, string modId = "abc")
        {
            var pub = LicenseHelper.ToBase64Url(rsa.ExportParameters(false).Modulus);
            var e = new ModSignatureHelper.KeyEntry { Id = id, PublicKey = pub };
            if (endorser != null)
            {
                e.EndorsedBy = endorsedBy;
                e.Endorsement = LicenseHelper.ToBase64Url(endorser.SignData(ModSignatureHelper.EndorsementBytes(modId, id, pub), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            }
            return e;
        }

        private static ModSignatureHelper.KeySource KeySourceOf(params ModSignatureHelper.KeyEntry[] keys) =>
            new ModSignatureHelper.KeySource { ModId = "abc", Keys = new List<ModSignatureHelper.KeyEntry>(keys) };

        [TestMethod, Description("PinKeys: the first keys are pinned; a new key is trusted only when endorsed by a pinned key; a replaced key is not")]
        public void PinKeys_Endorsements()
        {
            using (var k2 = new RSACng(2048))
            using (var k3 = new RSACng(2048))
            using (var evil = new RSACng(2048))
            {
                var k1 = new ModSignatureHelper.KeyEntry { Id = "k1", PublicKey = _pub };
                var first = ModSignatureHelper.PinKeys("abc", KeySourceOf(k1), new ModSignatureHelper.Pin());
                Check.Eq(0, first.Changed.Count, "first time: trusted");
                Check.Eq(_pub, first.Trusted["k1"], "first key pinned");
                var pin = new ModSignatureHelper.Pin { Keys = first.Trusted, Source = first.Effective };

                var endorsed = ModSignatureHelper.PinKeys("abc", KeySourceOf(k1, Key("k2", k2, _rsa, "k1")), pin);
                Check.Eq(0, endorsed.Changed.Count, "endorsed by k1");
                Check.True(endorsed.Trusted.ContainsKey("k2"), "k2 pinned");

                var chain = ModSignatureHelper.PinKeys("abc", KeySourceOf(Key("k3", k3, k2, "k2"), k1, Key("k2", k2, _rsa, "k1")), pin);
                Check.Eq(0, chain.Changed.Count, "a chain of endorsements, in any order");

                var unendorsed = ModSignatureHelper.PinKeys("abc", KeySourceOf(k1, Key("k9", evil)), pin);
                Check.Eq("k9", string.Join(",", unendorsed.Changed), "a new key not endorsed");
                Check.False(unendorsed.Trusted.ContainsKey("k9"), "not pinned");
                Check.False(unendorsed.Effective.Keys.Exists(x => x.Id == "k9"), "not used to check");

                var selfSigned = ModSignatureHelper.PinKeys("abc", KeySourceOf(k1, Key("k9", evil, evil, "k9")), pin);
                Check.Eq("k9", string.Join(",", selfSigned.Changed), "endorsed by itself");

                var forged = ModSignatureHelper.PinKeys("abc", KeySourceOf(k1, Key("k9", evil, evil, "k1")), pin);
                Check.Eq("k9", string.Join(",", forged.Changed), "endorsement not made by k1");

                var otherMod = ModSignatureHelper.PinKeys("abc", KeySourceOf(k1, Key("k2", k2, _rsa, "k1", "xyz")), pin);
                Check.Eq("k2", string.Join(",", otherMod.Changed), "endorsement of another mod");

                var replaced = ModSignatureHelper.PinKeys("abc", KeySourceOf(Key("k1", evil)), pin);
                Check.Eq("k1", string.Join(",", replaced.Changed), "a pinned id with another key");
                Check.Eq(_pub, replaced.Effective.Keys.Find(x => x.Id == "k1").PublicKey, "the pinned key is kept");

                //a revoked key cannot endorse, and a revocation stays
                var revokedSource = KeySourceOf(new ModSignatureHelper.KeyEntry { Id = "k1", PublicKey = _pub, Revoked = true }, Key("k2", k2, _rsa, "k1"));
                var byRevoked = ModSignatureHelper.PinKeys("abc", revokedSource, pin);
                Check.Eq("k2", string.Join(",", byRevoked.Changed), "endorsed by a revoked key");
                var pinRevoked = new ModSignatureHelper.Pin { Keys = byRevoked.Trusted, RevokedKeys = byRevoked.Revoked, Source = byRevoked.Effective };
                var unrevoked = ModSignatureHelper.PinKeys("abc", KeySourceOf(k1), pinRevoked);
                Check.True(unrevoked.Effective.Keys.Find(x => x.Id == "k1").Revoked, "a revocation cannot be taken back");
            }
        }

        [TestMethod, Description("PinKeys: a pin of before 2.4.13 trusts the keys of its kept key source; revoked versions are kept")]
        public void PinKeys_OldPinAndVersions()
        {
            using (var evil = new RSACng(2048))
            {
                var old = new ModSignatureHelper.Pin { Source = new ModSignatureHelper.KeySource { ModId = "abc", Keys = { new ModSignatureHelper.KeyEntry { Id = "k1", PublicKey = _pub } }, RevokedVersions = { "1.0.0" } } };
                var r = ModSignatureHelper.PinKeys("abc", KeySourceOf(Key("k9", evil)), old);
                Check.Eq("k9", string.Join(",", r.Changed), "a new key against the old pin");
                Check.True(r.Effective.RevokedVersions.Contains("1.0.0"), "revoked version kept");
            }
        }

        [TestMethod, Description("CheckFiles: a path of the manifest outside the folder is refused")]
        public void CheckFiles_UnsafePaths()
        {
            Check.Eq(false, ModSignatureHelper.IsSafeRelativePath("../x.dll"), "..");
            Check.Eq(false, ModSignatureHelper.IsSafeRelativePath("C:/x.dll"), "drive");
            Check.Eq(false, ModSignatureHelper.IsSafeRelativePath("/x.dll"), "rooted");
            Check.Eq(false, ModSignatureHelper.IsSafeRelativePath("a//b"), "empty part");
            Check.Eq(true, ModSignatureHelper.IsSafeRelativePath("ModCode/dll/MOD_abc.dll"), "inside");
            var m = MakeManifest();
            m.Files["../outside.txt"] = "00";
            Check.Eq("bad path ../outside.txt", ModSignatureHelper.CheckFiles(m, _dir)[0], "refused");
        }

        [TestMethod, Description("CheckWithSource: the author's key signs; another key, a changed manifest, a revoked key or version are refused")]
        public void CheckWithSource_Results()
        {
            var m = MakeManifest();
            var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(m));
            var sig = Sign(bytes);
            Check.Eq(ModSignatureHelper.FilesStatus.Valid, ModSignatureHelper.CheckWithSource(bytes, sig, m, Source(), "abc"), "valid");

            var changed = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(m).Replace("1.0.0", "1.0.1"));
            Check.Eq(ModSignatureHelper.FilesStatus.BadSignature, ModSignatureHelper.CheckWithSource(changed, sig, m, Source(), "abc"), "manifest changed");

            using (var other = new RSACng(2048))
            {
                var otherSig = LicenseHelper.ToBase64Url(other.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                Check.Eq(ModSignatureHelper.FilesStatus.BadSignature, ModSignatureHelper.CheckWithSource(bytes, otherSig, m, Source(), "abc"), "signed by another key");
            }
            Check.Eq(ModSignatureHelper.FilesStatus.KeyRevoked, ModSignatureHelper.CheckWithSource(bytes, sig, m, Source(true), "abc"), "key revoked");
            Check.Eq(ModSignatureHelper.FilesStatus.VersionRevoked, ModSignatureHelper.CheckWithSource(bytes, sig, m, Source(false, "1.0.0"), "abc"), "version revoked");
            Check.Eq(ModSignatureHelper.FilesStatus.WrongMod, ModSignatureHelper.CheckWithSource(bytes, sig, m, Source(), "xyz"), "another mod");
            m.KeyId = "k2";
            Check.Eq(ModSignatureHelper.FilesStatus.NoKey, ModSignatureHelper.CheckWithSource(bytes, sig, m, Source(), "abc"), "unknown key id");
            Check.Eq(ModSignatureHelper.SourceStatus.UnknownKey, ModSignatureHelper.ToSourceStatus(ModSignatureHelper.FilesStatus.NoKey), "source: unknown key");
        }

        [TestMethod, Description("ParseManifest / ParseKeySource: required fields")]
        public void Parse_Required()
        {
            Assert.ThrowsException<FormatException>(() => ModSignatureHelper.ParseManifest("{\"modId\":\"abc\",\"files\":{}}"));
            Assert.ThrowsException<FormatException>(() => ModSignatureHelper.ParseKeySource("{\"keys\":[]}"));
            Check.Eq(0, ModSignatureHelper.ParseKeySource("{\"modId\":\"abc\",\"keys\":[],\"workshopIds\":[\"1\"]}").Keys.Count, "no key yet: valid");
            var s = ModSignatureHelper.ParseKeySource("{\"modId\":\"abc\",\"keys\":[{\"id\":\"k1\",\"publicKey\":\"x\"}]}");
            Check.Eq(0, s.WorkshopIds.Count, "no workshopIds: empty");
            Check.Eq(0, s.RevokedVersions.Count, "no revokedVersions: empty");
        }

        [TestMethod, Description("ParseKeyUrl: https only; this machine only on the machine of an author (a mod could serve its own keys in the game)")]
        public void ParseKeyUrl_Https()
        {
            Check.Eq("fouru.example", ModSignatureHelper.ParseKeyUrl("https://fouru.example/keys/abc.json", false).Host, "https");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("http://fouru.example/keys/abc.json", true), "http refused");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("ftp://fouru.example/abc.json", true), "ftp refused");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("keys/abc.json", true), "relative refused");
            Check.Eq("127.0.0.1", ModSignatureHelper.ParseKeyUrl("http://127.0.0.1:8787/abc.json", true).Host, "local http, author");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("http://127.0.0.1:8787/abc.json", false), "local http, player");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("https://localhost/abc.json", false), "local https, player");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("https://[::1]/abc.json", false), "local IPv6, player");
            Check.Eq(ModSignatureHelper.IsDevMachine, ModSignatureHelper.ParseKeyUrl("http://localhost:8787/abc.json") != null, "default: the machine of an author");
        }

        [TestMethod, Description("WorkshopIdOfPath: the item of the real Workshop folder of the game; a folder only named like one is not")]
        public void WorkshopIdOfPath_Items()
        {
            var root = @"D:\Steam\steamapps\workshop\content\1468810";
            Check.Eq("3161035078", ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\1468810\3161035078", root), "item root");
            Check.Eq("3161035078", ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\1468810\3161035078\Mod_abc", root), "inside the item");
            Check.Eq("3161035078", ModSignatureHelper.WorkshopIdOfPath(@"d:/steam/steamapps/workshop/content/1468810/3161035078/", root), "case and separators");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\999\3161035078", root), "another game");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\common\game\Mods\Mod_abc", root), "local mod");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"E:\x\workshop\content\1468810\3161035078", root), "a folder named like the Workshop, elsewhere");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\1468810\..\..\..\..\x\workshop\content\1468810\3161035078", root), "out of the root by ..");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\1468810\abc", root), "not an item number");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\1468810\3161035078", null), "no root: no Workshop item");
        }

        [TestMethod, Description("FinalPath: a junction (run-game.ps1: %LOCALAPPDATA%\\ggbh-game-link) leads to the real folder of the game")]
        public void FinalPath_Junction()
        {
            var root = Path.Combine(Path.GetTempPath(), "modsig-lib-" + Guid.NewGuid().ToString("N"));
            var game = Path.Combine(root, "steamapps", "common", "鬼谷八荒");
            var link = Path.Combine(root, "ggbh-game-link");
            Directory.CreateDirectory(game);
            try
            {
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{game}\"") { UseShellExecute = false, CreateNoWindow = true });
                p.WaitForExit();
                Check.True(Directory.Exists(link), "junction made");
                Check.Eq(null, ModSignatureHelper.WorkshopRootOfGame(link), "the junction itself is not a Steam library");
                //the temp folder may be a short 8.3 name: compare with its real path
                var realRoot = ModSignatureHelper.FinalPath(root);
                var realGame = Path.Combine(realRoot, "steamapps", "common", "鬼谷八荒");
                Check.Eq(realGame, ModSignatureHelper.FinalPath(link), "real folder of the junction");
                Check.Eq(Path.Combine(realRoot, "steamapps", "workshop", "content", "1468810"), ModSignatureHelper.WorkshopRootOfGame(ModSignatureHelper.FinalPath(link)), "Workshop folder through the junction");
                Check.Eq(realGame, ModSignatureHelper.FinalPath(game), "a real folder stays itself");
                var missing = Path.Combine(root, "missing");
                Check.Eq(missing, ModSignatureHelper.FinalPath(missing), "a missing folder stays");
            }
            finally
            {
                try { if (Directory.Exists(link)) Directory.Delete(link); } catch { }
                try { Directory.Delete(root, true); } catch { }
            }
        }

        [TestMethod, Description("WorkshopRootOfGame: the Workshop folder of the Steam library the game is in")]
        public void WorkshopRootOfGame_Library()
        {
            Check.Eq(@"D:\SteamLibrary\steamapps\workshop\content\1468810", ModSignatureHelper.WorkshopRootOfGame(@"D:\SteamLibrary\steamapps\common\鬼谷八荒"), "library");
            Check.Eq(@"C:\Program Files (x86)\Steam\steamapps\workshop\content\1468810", ModSignatureHelper.WorkshopRootOfGame(@"C:\Program Files (x86)\Steam\steamapps\common\鬼谷八荒\"), "trailing separator");
            Check.Eq(null, ModSignatureHelper.WorkshopRootOfGame(@"D:\Games\鬼谷八荒"), "not a Steam library");
            Check.Eq(null, ModSignatureHelper.WorkshopRootOfGame(null), "none");
        }

        [TestMethod, Description("EvaluateSteam: the items of the key source decide; without them the publisher pinned the first time")]
        public void EvaluateSteam_Results()
        {
            Check.Eq(ModSignatureHelper.SteamStatus.NotWorkshop, ModSignatureHelper.EvaluateSteam(null, "1", null, null), "local mod");
            Check.Eq(ModSignatureHelper.SteamStatus.Unreachable, ModSignatureHelper.EvaluateSteam("10", null, null, null), "no answer");
            Check.Eq(ModSignatureHelper.SteamStatus.Listed, ModSignatureHelper.EvaluateSteam("10", "1", null, new[] { "10" }), "listed");
            Check.Eq(ModSignatureHelper.SteamStatus.NotListed, ModSignatureHelper.EvaluateSteam("11", "1", "1", new[] { "10" }), "re-upload");
            Check.Eq(ModSignatureHelper.SteamStatus.Published, ModSignatureHelper.EvaluateSteam("10", "1", null, null), "first time");
            Check.Eq(ModSignatureHelper.SteamStatus.Published, ModSignatureHelper.EvaluateSteam("10", "1", "1", null), "same publisher");
            Check.Eq(ModSignatureHelper.SteamStatus.PublisherChanged, ModSignatureHelper.EvaluateSteam("10", "2", "1", null), "other publisher");
        }

        [TestMethod, Description("ParseTrusts: keys and Steam publishers by mod; a short key, a publisher not a number, a mod without anchor are left out")]
        public void ParseTrusts_Anchors()
        {
            var t = ModSignatureHelper.ParseTrusts($"abc=key:{_pub},steam:765611; \n def=steam:12x, key:AAAA ;ghi=steam:7");
            Check.Eq(2, t.Count, "mods");
            Check.Eq(_pub, t["ABC"].Keys[0], "key (mod id ignores the case)");
            Check.Eq("765611", t["abc"].Publishers[0], "publisher");
            Check.False(t.ContainsKey("def"), "no valid anchor");
            Check.Eq("7", t["ghi"].Publishers[0], "publisher only");
            Check.Eq(0, ModSignatureHelper.ParseTrusts(null).Count, "none");
        }

        [TestMethod, Description("CheckPeerFiles: a peer signed by the declared key is genuine; another key, a changed file, another mod id are fake; unsigned is unknown")]
        public void CheckPeerFiles_Results()
        {
            var keys = new List<string> { _pub };
            Check.Eq(ModSignatureHelper.PeerStatus.Unknown, ModSignatureHelper.CheckPeerFiles("abc", _dir, keys, out _), "unsigned");

            var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(MakeManifest()));
            File.WriteAllBytes(Path.Combine(_dir, ModSignatureHelper.MANIFEST_FILE), bytes);
            File.WriteAllText(Path.Combine(_dir, ModSignatureHelper.SIGNATURE_FILE), Sign(bytes));
            Check.Eq(ModSignatureHelper.PeerStatus.Genuine, ModSignatureHelper.CheckPeerFiles("abc", _dir, keys, out _), "genuine");
            Check.Eq(ModSignatureHelper.PeerStatus.Fake, ModSignatureHelper.CheckPeerFiles("other", _dir, keys, out _), "other mod id");

            using (var other = new RSACng(2048))
            {
                var otherKeys = new List<string> { LicenseHelper.ToBase64Url(other.ExportParameters(false).Modulus) };
                Check.Eq(ModSignatureHelper.PeerStatus.Fake, ModSignatureHelper.CheckPeerFiles("abc", _dir, otherKeys, out var d), "other author");
                Check.Eq("not signed by the expected author", d, "other author detail");
            }

            File.WriteAllText(Path.Combine(_dir, "ModCode", "dll", "MOD_abc.dll"), "patched");
            Check.Eq(ModSignatureHelper.PeerStatus.Fake, ModSignatureHelper.CheckPeerFiles("abc", _dir, keys, out var d2), "changed file");
            Check.Eq("changed ModCode/dll/MOD_abc.dll", d2, "changed file detail");
        }

        [TestMethod, Description("IsProtectedCheck: the checks of ModLib and the framework they use; not the game or other helpers")]
        public void IsProtectedCheck_Methods()
        {
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(ModSignatureHelper).GetMethod(nameof(ModSignatureHelper.VerifySignature))), "signature helper");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(ModSignatureHelper.Info).GetProperty(nameof(ModSignatureHelper.Info.Done)).GetGetMethod()), "nested type");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(LicenseHelper).GetMethod(nameof(LicenseHelper.VerifyRsaSha256))), "license helper");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(SHA256).GetMethod(nameof(SHA256.Create), Type.EmptyTypes)), "hash");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(File).GetMethod(nameof(File.ReadAllBytes))), "files");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string) })), "string");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(AssemblyHelper).GetMethod(nameof(AssemblyHelper.GetModPathRoot))), "folder of a mod");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(CacheHelper).GetMethod(nameof(CacheHelper.GetGlobalCacheFolderName))), "folder of the pins");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(System.Linq.Enumerable).GetMethod(nameof(System.Linq.Enumerable.Empty))), "LINQ");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(System.Text.RegularExpressions.Regex).GetMethod(nameof(System.Text.RegularExpressions.Regex.Match), new[] { typeof(string), typeof(string), typeof(System.Text.RegularExpressions.RegexOptions) })), "regex");
            Check.True(ModSignatureHelper.IsProtectedCheck(typeof(System.Reflection.Assembly).GetMethod(nameof(System.Reflection.Assembly.GetCallingAssembly))), "caller");
            Check.False(ModSignatureHelper.IsProtectedCheck(typeof(Math).GetMethod(nameof(Math.Max), new[] { typeof(int), typeof(int) })), "other framework");
            Check.False(ModSignatureHelper.IsProtectedCheck(typeof(Check).GetMethod(nameof(Check.True))), "other code");
            Check.False(ModSignatureHelper.IsProtectedCheck(null), "null");
        }

        [TestMethod, Description("IsAssemblyOfFolder: loaded from the folder of the mod, or the same bytes as its DLL; not only the same name")]
        public void IsAssemblyOfFolder_BytesNotName()
        {
            var dll = Path.Combine(_dir, "ModCode", "dll", "MOD_abc.dll");
            Check.True(ModSignatureHelper.IsAssemblyOfFolder(_dir, dll), "loaded from the folder");
            var other = Path.Combine(Path.GetTempPath(), "modsig-other-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(other);
            try
            {
                var copy = Path.Combine(other, "MOD_abc.dll");
                File.WriteAllText(copy, "code");
                Check.True(ModSignatureHelper.IsAssemblyOfFolder(_dir, copy), "a copy of the same bytes (run from the folder of ModLib)");
                File.WriteAllText(copy, "evil");
                Check.False(ModSignatureHelper.IsAssemblyOfFolder(_dir, copy), "same name, other bytes");
                Check.False(ModSignatureHelper.IsAssemblyOfFolder(_dir, Path.Combine(other, "MOD_xyz.dll")), "no file");
                Check.False(ModSignatureHelper.IsAssemblyOfFolder(null, dll), "no folder");
                Check.False(ModSignatureHelper.IsAssemblyOfFolder(_dir, null), "loaded from memory");
            }
            finally { try { Directory.Delete(other, true); } catch { } }
        }

        [TestMethod, Description("Info.Copy: a change of the copy (status, pin, manifest, peers) leaves the result unchanged")]
        public void InfoCopy_Isolated()
        {
            var info = Signed("abc");
            info.Files = ModSignatureHelper.FilesStatus.Tampered;
            info.Pin.Domain = "fpage.example";
            info.Manifest = new ModSignatureHelper.Manifest { ModId = "abc", Files = new Dictionary<string, string> { ["a.dll"] = "00" } };
            info.Peers["dao"] = new ModSignatureHelper.Peer { ModId = "dao", Status = ModSignatureHelper.PeerStatus.Fake, Anchor = new ModSignatureHelper.Anchor { Keys = { "k" } } };
            var c = info.Copy();
            c.Files = ModSignatureHelper.FilesStatus.Valid;
            c.Pin.Domain = "evil.example";
            c.Manifest.Files["a.dll"] = "11";
            c.Peers["dao"].Status = ModSignatureHelper.PeerStatus.Genuine;
            c.Peers["dao"].Anchor.Keys.Add("k2");
            c.Peers.Remove("dao");
            Check.Eq(ModSignatureHelper.FilesStatus.Tampered, info.Files, "status");
            Check.Eq("fpage.example", info.Pin.Domain, "pin");
            Check.Eq("00", info.Manifest.Files["a.dll"], "manifest");
            Check.Eq(ModSignatureHelper.PeerStatus.Fake, info.Peers["dao"].Status, "peer");
            Check.Eq(1, info.Peers["dao"].Anchor.Keys.Count, "anchor");
        }

        private static ModSignatureHelper.Info Signed(string id, string name = null) => new ModSignatureHelper.Info
        {
            ModId = id,
            Name = name ?? id,
            Files = ModSignatureHelper.FilesStatus.Valid,
            Source = ModSignatureHelper.SourceStatus.Verified,
            Domain = "fpage.example",
            Steam = ModSignatureHelper.SteamStatus.Listed,
            WorkshopId = "123",
            PublisherName = "Fouru",
            Runtime = ModSignatureHelper.RuntimeStatus.Intact,
        };

        [TestMethod, Description("ProblemKeys / AllIgnored: hidden only while every problem is ignored; another problem, patch or version is warned again")]
        public void IgnoredProblems_OnlyTheSame()
        {
            var taoist = Signed("taoist");
            var mods = new List<ModSignatureHelper.Info> { taoist, Signed("dao") };
            Check.Eq(0, ModSignatureHelper.ProblemKeys(mods, null).Count, "no problem");
            Check.False(ModSignatureHelper.AllIgnored(ModSignatureHelper.ProblemKeys(mods, null), new HashSet<string> { "core|x" }), "no problem: nothing to hide");
            var core = new[] { "u (UniverseLib)|System.Reflection.Assembly.GetTypes" };
            var keys = ModSignatureHelper.ProblemKeys(mods, core);
            Check.Eq(1, keys.Count, "one patch, one key");
            var ignored = new HashSet<string>();
            Check.False(ModSignatureHelper.AllIgnored(keys, ignored), "not ignored yet");
            ignored.UnionWith(keys);
            Check.True(ModSignatureHelper.AllIgnored(ModSignatureHelper.ProblemKeys(mods, core), ignored), "ignored");
            Check.False(ModSignatureHelper.AllIgnored(ModSignatureHelper.ProblemKeys(mods, new[] { core[0], "u (UniverseLib)|System.IO.File.ReadAllBytes" }), ignored), "same name, another method");
            taoist.Files = ModSignatureHelper.FilesStatus.Tampered;
            taoist.FilesDetail = "changed a.dll";
            taoist.Manifest = new ModSignatureHelper.Manifest { Version = "1.0" };
            Check.False(ModSignatureHelper.AllIgnored(ModSignatureHelper.ProblemKeys(mods, core), ignored), "a new problem");
            ignored.UnionWith(ModSignatureHelper.ProblemKeys(mods, core));
            Check.True(ModSignatureHelper.AllIgnored(ModSignatureHelper.ProblemKeys(mods, core), ignored), "both ignored");
            taoist.Manifest.Version = "1.1";
            Check.False(ModSignatureHelper.AllIgnored(ModSignatureHelper.ProblemKeys(mods, core), ignored), "another version");
        }

        private static ModSignatureHelper.Patcher PatchedBy(string id, params string[] patches) =>
            new ModSignatureHelper.Patcher { Id = id, Name = id ?? "?", Patches = new List<string>(patches) };

        [TestMethod, Description("Trusted patches: amber, never green; a changed DLL, another problem or another DLL stays a problem")]
        public void TrustedPatches_WarningOnly()
        {
            var trusted = new HashSet<string> { "Cheat|aa" };
            var taoist = Signed("taoist");
            taoist.Dll = ModSignatureHelper.RuntimeStatus.Intact;
            taoist.Runtime = ModSignatureHelper.RuntimeStatus.Patched;
            taoist.Patchers = new[] { PatchedBy("Cheat|aa", "c (Cheat)|A.B") };
            var mods = new[] { taoist };
            Check.False(ModSignatureHelper.PatchedByTrusted(taoist, new HashSet<string>()), "not trusted yet");
            Check.True(ModSignatureHelper.OnlyPatches(mods, taoist.Patchers), "only the patches: trust asked");
            Check.False(ModSignatureHelper.OnlyPatches(mods, new[] { PatchedBy(null, "?|A.B") }), "a patcher not known cannot be trusted");

            var seen = ModSignatureHelper.WithTrust(taoist, trusted);
            Check.False(ModSignatureHelper.HasProblem(seen), "trusted: no problem");
            var rows = ModSignatureHelper.Evaluate("taoist", seen, mods, null, true);
            Check.True(rows.Count > 0 && rows.TrueForAll(x => x.State == ModSignatureHelper.RowState.Unverified), "every check amber", null);
            Check.True(ModSignatureHelper.VerdictOf(rows) == ModSignatureHelper.Verdict.Warning, "warning", null);
            rows = ModSignatureHelper.Evaluate("taoist", seen, mods, "evil (Evil)", true);
            Check.True(ModSignatureHelper.VerdictOf(rows) == ModSignatureHelper.Verdict.Danger, "another mod patched the checks: danger", null);

            taoist.Patchers = ModSignatureHelper.MergePatchers(taoist.Patchers, new[] { PatchedBy("Cheat|bb", "c (Cheat)|A.B") });
            Check.False(ModSignatureHelper.PatchedByTrusted(taoist, trusted), "another version of the DLL is not trusted");
            taoist.Patchers = new[] { PatchedBy("Cheat|aa", "c (Cheat)|A.B") };
            taoist.Dll = ModSignatureHelper.RuntimeStatus.AssemblyChanged;
            Check.True(ModSignatureHelper.HasProblem(ModSignatureHelper.WithTrust(taoist, trusted)), "a changed DLL is not hidden by the trust", null);
            Check.False(ModSignatureHelper.OnlyPatches(mods, taoist.Patchers), "a changed DLL: not only the patches");
        }

        [TestMethod, Description("MergePatchers / PatcherList: one line per DLL, the same array when nothing is new")]
        public void MergePatchers_OnePerDll()
        {
            var one = ModSignatureHelper.MergePatchers(new ModSignatureHelper.Patcher[0], new[] { PatchedBy("Cheat|aa", "c (Cheat)|A.B"), PatchedBy("Cheat|aa", "c (Cheat)|A.C") });
            Check.Eq(1, one.Length, "one DLL");
            Check.Eq("- Cheat|aa: A.B, A.C", ModSignatureHelper.PatcherList(one), "line");
            Check.True(ReferenceEquals(one, ModSignatureHelper.MergePatchers(one, new[] { PatchedBy("Cheat|aa", "c (Cheat)|A.C") })), "nothing new", null);
        }

        [TestMethod, Description("Some of the patchers trusted: still a problem, only the others are asked about")]
        public void TrustedPatches_OnlySome()
        {
            var all = new[] { PatchedBy("Cheat|aa", "c (Cheat)|A.B"), PatchedBy("Tool|bb", "t (Tool)|A.B") };
            var taoist = Signed("taoist");
            taoist.Runtime = ModSignatureHelper.RuntimeStatus.Patched;
            taoist.Patchers = all;
            var trusted = new HashSet<string> { "Cheat|aa" };
            Check.False(ModSignatureHelper.PatchedByTrusted(taoist, trusted), "one is not trusted");
            Check.True(ModSignatureHelper.HasProblem(ModSignatureHelper.WithTrust(taoist, trusted)), "still a problem", null);
            var left = ModSignatureHelper.Untrusted(all, trusted);
            Check.True(left.Count == 1 && left[0].Id == "Tool|bb", "the other one is asked about", left.Count);
        }

        [TestMethod, Description("ShouldAsk: once a day at most, again the next day while not ignored; never without a problem")]
        public void ShouldAsk_OnceADay()
        {
            var day = new DateTime(2026, 12, 22, 9, 0, 0);
            var keys = new List<string> { "a" };
            var none = new HashSet<string>();
            Check.True(ModSignatureHelper.ShouldAsk(keys, none, null, day), "never asked");
            var asked = ModSignatureHelper.DayKey(day);
            Check.Eq("2026-12-22", asked, "day");
            Check.False(ModSignatureHelper.ShouldAsk(keys, none, asked, day.AddHours(14)), "same day");
            Check.False(ModSignatureHelper.ShouldAsk(new List<string> { "a", "b" }, none, asked, day.AddHours(1)), "same day, a new problem");
            Check.True(ModSignatureHelper.ShouldAsk(keys, none, asked, day.AddHours(16)), "the next day");
            Check.False(ModSignatureHelper.ShouldAsk(keys, new HashSet<string> { "a" }, asked, day.AddDays(1)), "ignored");
            Check.False(ModSignatureHelper.ShouldAsk(new List<string>(), none, null, day), "no problem");
        }

        [TestMethod, Description("Evaluate: the declared checks only, the cross-checks of the mods trusting it; VerdictOf Confirmed / Warning / Danger")]
        public void Evaluate_RowsAndVerdict()
        {
            var taoist = Signed("taoist");
            var dao = Signed("dao", "Dao of Creation");
            dao.Peers["taoist"] = new ModSignatureHelper.Peer { ModId = "taoist", Status = ModSignatureHelper.PeerStatus.Genuine };
            var mods = new[] { taoist, dao };
            var rows = ModSignatureHelper.Evaluate("taoist", taoist, mods, null);
            Check.True(rows.Count == 5, "4 own checks and the cross-check", rows.Count);
            Check.True(rows[4].Kind == ModSignatureHelper.CheckKind.Peer && rows[4].Subject == "dao", "the cross-check names the mod that made it", rows[4].Subject);
            Check.True(ModSignatureHelper.VerdictOf(rows) == ModSignatureHelper.Verdict.Confirmed, "every check passed", null);

            //not declared: left out
            var local = new ModSignatureHelper.Info { ModId = "local", Files = ModSignatureHelper.FilesStatus.Unsigned, Source = ModSignatureHelper.SourceStatus.NotDeclared,
                Steam = ModSignatureHelper.SteamStatus.NotWorkshop, Runtime = ModSignatureHelper.RuntimeStatus.NotChecked };
            Check.True(ModSignatureHelper.Evaluate("local", local, mods, null).Count == 0, "no check declared", null);
            Check.True(ModSignatureHelper.VerdictOf(ModSignatureHelper.Evaluate("none", null, mods, null)) == ModSignatureHelper.Verdict.Warning, "not registered: warning", null);

            //offline: red, not a problem
            taoist.Steam = ModSignatureHelper.SteamStatus.Unreachable;
            rows = ModSignatureHelper.Evaluate("taoist", taoist, mods, null);
            Check.True(rows[2].Ok == false && !rows[2].Problem, "offline: not passed, no problem", null);
            Check.True(rows[2].State == ModSignatureHelper.RowState.Unverified, "offline: not verified", rows[2].State);
            Check.True(rows[0].State == ModSignatureHelper.RowState.Passed, "files: passed", rows[0].State);
            Check.True(ModSignatureHelper.VerdictOf(rows) == ModSignatureHelper.Verdict.Warning, "offline: warning", null);

            //pending: neither
            taoist.Steam = ModSignatureHelper.SteamStatus.Pending;
            rows = ModSignatureHelper.Evaluate("taoist", taoist, mods, null);
            Check.True(rows[2].Ok == null && ModSignatureHelper.VerdictOf(rows) == ModSignatureHelper.Verdict.Warning, "pending: warning", null);
            Check.True(rows[2].State == ModSignatureHelper.RowState.Checking, "pending: checking", rows[2].State);

            //a fake peer: danger of the peer, not of the mod that found it
            taoist.Steam = ModSignatureHelper.SteamStatus.Listed;
            dao.Peers["taoist"].Status = ModSignatureHelper.PeerStatus.Fake;
            Check.True(ModSignatureHelper.VerdictOf(ModSignatureHelper.Evaluate("taoist", taoist, mods, null)) == ModSignatureHelper.Verdict.Danger, "fake by the cross-check", null);
            Check.True(ModSignatureHelper.VerdictOf(ModSignatureHelper.Evaluate("dao", dao, mods, null)) == ModSignatureHelper.Verdict.Confirmed, "the checking mod stays confirmed", null);

            //patched: nothing green
            dao.Peers["taoist"].Status = ModSignatureHelper.PeerStatus.Genuine;
            rows = ModSignatureHelper.Evaluate("taoist", taoist, mods, "evil (MOD_evil)");
            Check.True(rows.TrueForAll(x => x.Ok == false && x.State == ModSignatureHelper.RowState.Problem), "the checks of ModLib patched: every check a problem", null);
            taoist.Runtime = ModSignatureHelper.RuntimeStatus.Patched;
            rows = ModSignatureHelper.Evaluate("taoist", taoist, mods, null);
            Check.True(rows.TrueForAll(x => x.Ok == false) && ModSignatureHelper.VerdictOf(rows) == ModSignatureHelper.Verdict.Danger, "the code of the mod patched: danger", null);
        }

        [TestMethod, Description("UIIconHelper: distances of the shapes; the icons: a clear corner, a white glyph on a colored disc")]
        public void UIIconHelper_Shapes()
        {
            Check.True(Math.Abs(UIIconHelper.SegmentDistance(5, 3, 0, 0, 10, 0) - 3) < 1e-4, "above the middle", null);
            Check.True(Math.Abs(UIIconHelper.SegmentDistance(13, 4, 0, 0, 10, 0) - 5) < 1e-4, "past the end", null);
            Check.True(Math.Abs(UIIconHelper.SegmentDistance(3, 4, 0, 0, 0, 0) - 5) < 1e-4, "a point segment", null);
            Check.True(UIIconHelper.RoundRectDistance(10, 10, 10, 10, 5, 5, 1) < 0, "inside a rounded rectangle", null);
            Check.True(Math.Abs(UIIconHelper.RoundRectDistance(20, 10, 10, 10, 5, 5, 1) - 5) < 1e-4, "right of it", null);
            foreach (UIIconHelper.Icon icon in Enum.GetValues(typeof(UIIconHelper.Icon)))
                Check.True(UIIconHelper.Pixel(icon, 0.5f, 0.5f).a == 0f, $"{icon}: the corner is clear", null);
            var ok = UIIconHelper.Pixel(UIIconHelper.Icon.Ok, 27f, 22f);
            Check.True(ok.a == 1f && ok.r > 0.95f && ok.g > 0.95f && ok.b > 0.95f, "Ok: white on the check mark", ok);
            var disc = UIIconHelper.Pixel(UIIconHelper.Icon.Danger, 32f, 52f);
            Check.True(disc.a == 1f && disc.r > disc.g, "Danger: a red disc", disc);
        }

        [TestMethod, Description("UIPopupMenu.Place: at the wanted corner, else its right edge / bottom at the flip lines, inside the screen")]
        public void UIPopupMenu_Place()
        {
            var p = global::ModLib.Object.UIPopupMenu.Place(102, 498, 200, 100, 1920, 1080, 98, 502);
            Check.True(p.x == 102 && p.y == 498, "right of and under the point", p);
            p = global::ModLib.Object.UIPopupMenu.Place(1852, 498, 200, 100, 1920, 1080, 1848, 502);
            Check.True(p.x == 1648, "no room on the right: its right edge at the flip line", p);
            p = global::ModLib.Object.UIPopupMenu.Place(102, 48, 200, 100, 1920, 1080, 98, 52);
            Check.True(p.y == 152, "no room under: its bottom at the flip line", p);
            p = global::ModLib.Object.UIPopupMenu.Place(500, 300, 170, 400, 1920, 1080, 670, 330);
            Check.True(p.x == 500 && p.y == 730, "a dropdown near the bottom: above its toggle", p);
            p = global::ModLib.Object.UIPopupMenu.Place(102, 48, 200, 2000, 1920, 1080, 98, 52);
            Check.True(p.y == 1076, "higher than the screen: from its top", p);
        }
    }
}
