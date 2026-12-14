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
            Check.Eq(0, ModSignatureHelper.CheckFiles(m, _dir).Count, "an added config is not code");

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

        [TestMethod, Description("ParseKeyUrl: https only (http to this machine for tests)")]
        public void ParseKeyUrl_Https()
        {
            Check.Eq("fouru.example", ModSignatureHelper.ParseKeyUrl("https://fouru.example/keys/abc.json").Host, "https");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("http://fouru.example/keys/abc.json"), "http refused");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("ftp://fouru.example/abc.json"), "ftp refused");
            Check.Eq(null, ModSignatureHelper.ParseKeyUrl("keys/abc.json"), "relative refused");
            Check.Eq("127.0.0.1", ModSignatureHelper.ParseKeyUrl("http://127.0.0.1:8787/abc.json").Host, "local http");
        }

        [TestMethod, Description("WorkshopIdOfPath: the item of steamapps/workshop/content/1468810/<item>, none elsewhere")]
        public void WorkshopIdOfPath_Items()
        {
            Check.Eq("3161035078", ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\1468810\3161035078"), "item root");
            Check.Eq("3161035078", ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\1468810\3161035078\Mod_abc"), "inside the item");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\workshop\content\999\3161035078"), "another game");
            Check.Eq(null, ModSignatureHelper.WorkshopIdOfPath(@"D:\Steam\steamapps\common\game\Mods\Mod_abc"), "local mod");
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
            Check.False(ModSignatureHelper.IsProtectedCheck(typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string) })), "string");
            Check.False(ModSignatureHelper.IsProtectedCheck(typeof(Check).GetMethod(nameof(Check.True))), "other code");
            Check.False(ModSignatureHelper.IsProtectedCheck(null), "null");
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
