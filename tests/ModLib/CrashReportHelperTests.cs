using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace UnitTests.ModLib
{
    /// <summary>CrashReportHelper: the BugSplat payload (zip, URLs, commit fields) and the error identity.</summary>
    [TestClass]
    public class CrashReportHelperTests
    {
        private static CrashReportHelper.CrashReport Sample() => new CrashReportHelper.CrashReport
        {
            Database = "fouru_modlib",
            AppVersion = "2.2.32",
            User = "abc",
            Description = "NullReferenceException: x",
            Callstack = "System.NullReferenceException: x\n   at A.B()",
        };

        private const string FROZEN_LOAD = "During invoking native->managed trampoline\nIl2CppInterop.Runtime.Il2CppException: System.NullReferenceException: Object reference not set to an instance of an object.\n" +
            "--- BEGIN IL2CPP STACK TRACE ---\nSystem.NullReferenceException: Object reference not set to an instance of an object.\n" +
            "  at WorldUnitEquipPropsEquip.CreateEquipPassiveEffect (DataProps+PropsData propsData) [0x00000] in <00000000000000000000000000000000>:0\n" +
            "  at WorldUnitBase.CreateEquip (System.String propsSoleID) [0x00000] in <00000000000000000000000000000000>:0\n" +
            "  at MapWorldMgr.Init (System.Int32 mapWidth, System.Int32 mapHeight) [0x00000] in <00000000000000000000000000000000>:0\n" +
            "  at SceneMgr+<>c__DisplayClass10_1.<LoadSceneAsync>b__3 () [0x00000] in <00000000000000000000000000000000>:0";

        [TestMethod, Description("An exception of the game while a scene loads is taken (MelonLoader, Unity); the other errors are not")]
        public void GameError_SceneLoadOnly()
        {
            Check.Eq(true, GameErrorHelper.IsSceneLoadError(FROZEN_LOAD), "the frozen load of the report");
            Check.Eq(true, GameErrorHelper.IsSceneLoadError("NullReferenceException: x\nMapWorldMgr:Init(Int32, Int32)"), "stack of Unity");
            Check.Eq(false, GameErrorHelper.IsSceneLoadError("System.NullReferenceException: x\n  at UIMapMain.Update ()"), "another error of the game");
            Check.Eq(false, GameErrorHelper.IsSceneLoadError("LoadSceneAsync slow"), "no exception");
            Check.Eq(false, GameErrorHelper.IsSceneLoadError(null), "null");
            Check.Eq("Il2CppException: System.NullReferenceException: Object reference not set to an instance of an object.", GameErrorHelper.GetDescription(FROZEN_LOAD), "description");
        }

        [TestMethod, Description("An error of the game goes to the mod named in its stack, else to the mods with GameErrors")]
        public void GameError_Mods()
        {
            var mods = new System.Collections.Generic.Dictionary<string, CrashReportHelper.ModSettings>
            {
                ["aaa"] = new CrashReportHelper.ModSettings { GameErrors = true },
                ["bbb"] = new CrashReportHelper.ModSettings(),
            };
            Check.Eq("aaa", string.Join(",", CrashReportHelper.FindModsOfGameError(FROZEN_LOAD, mods)), "no mod in the stack: GameErrors");
            Check.Eq("bbb", string.Join(",", CrashReportHelper.FindModsOfGameError(FROZEN_LOAD + "\n  at MOD_bbb.Mod.X.Y ()", mods)), "the mod of the stack");
            mods["aaa"].GameErrors = false;
            Check.Eq(0, CrashReportHelper.FindModsOfGameError(FROZEN_LOAD, mods).Count, "nobody asks for them");
            Check.Eq(CrashReportHelper.GetGameErrorKey("d", "x\n  at A.B () [0x00001] in <1>:0"), CrashReportHelper.GetGameErrorKey("d", "x\n  at A.B () [0x00002] in <2>:0"), "same error, other offset");
        }

        [TestMethod, Description("An equipment slot is broken when its item is not in the bag")]
        public void EquipRepair_Broken()
        {
            var bag = new[] { "a", "b" };
            Check.Eq(false, EquipRepairHelper.IsBroken("", bag), "empty slot");
            Check.Eq(false, EquipRepairHelper.IsBroken(null, bag), "null slot");
            Check.Eq(false, EquipRepairHelper.IsBroken("a", bag), "item in the bag");
            Check.Eq(true, EquipRepairHelper.IsBroken("c", bag), "gone");
        }

        [TestMethod, Description("The zip holds one Callstack.txt with the exception text (UTF-8)")]
        public void BuildZip_HasCallstack()
        {
            var bytes = CrashReportHelper.BuildZip("Exception: é\n   at X()");
            using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
            {
                Check.Eq(1, zip.Entries.Count, "one entry");
                Check.Eq(CrashReportHelper.CALLSTACK_FILE, zip.Entries[0].FullName, "entry name");
                using (var r = new StreamReader(zip.Entries[0].Open(), Encoding.UTF8))
                    Check.Eq("Exception: é\n   at X()", r.ReadToEnd(), "content");
            }
        }

        [TestMethod, Description("The zip holds log.txt next to Callstack.txt when there is a log")]
        public void BuildZip_WithLog()
        {
            using (var zip = new ZipArchive(new MemoryStream(CrashReportHelper.BuildZip("E", "line 1\nline 2")), ZipArchiveMode.Read))
                Check.Seq(new[] { "Callstack.txt", "log.txt" }, zip.Entries.Select(x => x.FullName).ToArray(), "entries");
            using (var zip = new ZipArchive(new MemoryStream(CrashReportHelper.BuildZip("E", "")), ZipArchiveMode.Read))
                Check.Eq(1, zip.Entries.Count, "no log.txt for an empty log");
        }

        [TestMethod, Description("The report goes to the mod of the first MOD_<id> assembly of the stack that has a database")]
        public void FindModOfAssemblies()
        {
            var mods = new[] { "nE7UL2", "flQrxq" };
            Check.Eq("nE7UL2", CrashReportHelper.FindModOfAssemblies(new[] { "ModLib", "mscorlib", "MOD_nE7UL2", "MOD_flQrxq" }, mods), "first mod frame (ModLib frames skipped)");
            Check.Eq("nE7UL2", CrashReportHelper.FindModOfAssemblies(new[] { "MOD_ne7ul2" }, mods), "any case");
            Check.Null(CrashReportHelper.FindModOfAssemblies(new[] { "MOD_other", "ModLib" }, mods), "mod without database: none");
            Check.Eq("flQrxq", CrashReportHelper.FindModOfAssemblies(new[] { "MOD_other", "MOD_flQrxq" }, mods), "next mod with a database");
        }

        [TestMethod, Description("Private values of the log replaced (both separators, any case, longest first); short values kept")]
        public void SanitizeLog()
        {
            var priv = new[]
            {
                new System.Collections.Generic.KeyValuePair<string, string>(@"C:\Users\Jane Doe\AppData\LocalLow\guigugame\guigubahuang", "<game data>"),
                new System.Collections.Generic.KeyValuePair<string, string>(@"C:\Users\Jane Doe", "<user folder>"),
                new System.Collections.Generic.KeyValuePair<string, string>("Jane Doe", "<user>"),
                new System.Collections.Generic.KeyValuePair<string, string>("ab", "<x>"),
            };
            var log = @"save c:\users\jane doe\AppData\LocalLow\guigugame\guigubahuang\mod\x.json" + "\n" +
                      "desktop C:/Users/Jane Doe/Desktop, account JANE DOE, json C:\\\\Users\\\\Jane Doe\\\\x, ab stays";
            var s = CrashReportHelper.SanitizeLog(log, priv);
            Check.Info(s);
            Check.Contains(s, @"save <game data>\mod\x.json", "game data path (other case)");
            Check.Contains(s, "desktop <user folder>/Desktop", "user folder with '/'");
            Check.Contains(s, "account <user>", "account name");
            Check.Contains(s, "json <user folder>", "JSON-escaped path");
            Check.Contains(s, "ab stays", "values shorter than 3 kept");
            Check.False(s.IndexOf("jane", StringComparison.OrdinalIgnoreCase) >= 0, "no trace of the account");
        }

        [TestMethod, Description("TailLines keeps the last lines, at most maxChars (the end)")]
        public void TailLines()
        {
            Check.Eq("c\nd", CrashReportHelper.TailLines("a\r\nb\r\nc\r\nd\r\n", 2), "last 2 lines");
            Check.Eq("a\nb", CrashReportHelper.TailLines("a\nb", 10), "fewer lines than asked");
            Check.Eq("", CrashReportHelper.TailLines("a\nb", 0), "0 lines");
            Check.Eq("789", CrashReportHelper.TailLines("123456789", 5, 3), "cut to maxChars, end kept");
        }

        [TestMethod, Description("Only letters, digits, '-' and '_' are a database: it becomes a host name")]
        public void IsValidDatabase()
        {
            Check.True(CrashReportHelper.IsValidDatabase("fouru_modlib-1"), "valid");
            Check.True(!CrashReportHelper.IsValidDatabase(""), "empty");
            Check.True(!CrashReportHelper.IsValidDatabase(null), "null");
            Check.True(!CrashReportHelper.IsValidDatabase("evil.com/x"), "host injection");
        }

        [TestMethod, Description("Step 1 URL: database host, escaped query, zip size")]
        public void UploadUrlRequest()
        {
            var r = Sample();
            r.AppVersion = "2.2 beta";
            var url = CrashReportHelper.GetUploadUrlRequest(r, 123);
            Check.Eq("https://fouru_modlib.bugsplat.com/api/getCrashUploadUrl?database=fouru_modlib&appName=GuiGuBaHuang-ModLib&appVersion=2.2%20beta&crashPostSize=123", url, "url");
        }

        [TestMethod, Description("ServerUrlOverride (autotest stand-in server) replaces https://<db>.bugsplat.com")]
        public void ServerUrlOverride()
        {
            try
            {
                CrashReportHelper.ServerUrlOverride = "http://127.0.0.1:5000/";
                Check.True(CrashReportHelper.GetUploadUrlRequest(Sample(), 1).StartsWith("http://127.0.0.1:5000/api/getCrashUploadUrl?"), "override used");
            }
            finally { CrashReportHelper.ServerUrlOverride = null; }
            Check.Eq("https://fouru_modlib.bugsplat.com", CrashReportHelper.GetServerUrl("fouru_modlib"), "BugSplat without override");
        }

        [TestMethod, Description("Step 3 fields: .NET crash type 18, s3Key = upload url, attributes as JSON")]
        public void CommitFields()
        {
            var r = Sample();
            r.Attributes["modId"] = "nE7UL2";
            var f = CrashReportHelper.GetCommitFields(r, "https://s3/x?sig=1", "md5v").ToDictionary(x => x.Key, x => x.Value);
            Check.Eq("18", f["crashTypeId"], "crash type");
            Check.Eq("https://s3/x?sig=1", f["s3Key"], "s3Key");
            Check.Eq("md5v", f["md5"], "md5");
            Check.Eq("{\"modId\":\"nE7UL2\"}", f["attributes"], "attributes");
            Check.Eq("abc", f["user"], "user");
        }

        [TestMethod, Description("The upload url is read from the answer; BugSplat's message is in the error when missing")]
        public void ParseUploadUrl()
        {
            Check.Eq("https://s3/u", CrashReportHelper.ParseUploadUrl("{\"url\":\"https://s3/u\"}"), "url");
            try
            {
                CrashReportHelper.ParseUploadUrl("{\"message\":\"bad database\"}");
                Assert.Fail("no exception");
            }
            catch (InvalidOperationException ex)
            {
                Check.True(ex.Message.Contains("bad database"), "message kept");
            }
        }

        [TestMethod, Description("Live upload to the BugSplat database of the env var BUGSPLAT_TEST_DB (skipped when not set)")]
        public void Live_SendToBugSplat()
        {
            var db = Environment.GetEnvironmentVariable("BUGSPLAT_TEST_DB");
            if (string.IsNullOrEmpty(db))
                Assert.Inconclusive("BUGSPLAT_TEST_DB not set");
            var r = Sample();
            r.Database = db;
            r.Description = "Unit test report (CrashReportHelperTests.Live_SendToBugSplat)";
            r.Callstack = new InvalidOperationException("unit test").ToString();
            r.Attributes["modId"] = "unittest";
            Check.Eq("sent", CrashReportHelper.SendAsync(r).GetAwaiter().GetResult(), "result");
        }

        [TestMethod, Description("Same innermost error = same key (sent once); another message = another key")]
        public void ErrorKey()
        {
            Exception Make(string m)
            {
                try { throw new InvalidOperationException(m); }
                catch (Exception e) { return new Exception("outer", e); }
            }
            Check.Eq(DebugHelper.GetErrorKey(Make("a")), DebugHelper.GetErrorKey(Make("a")), "same");
            Check.True(DebugHelper.GetErrorKey(Make("a")) != DebugHelper.GetErrorKey(Make("b")), "different");
        }

        [TestMethod, Description("Endpoint: https only (http to this machine for tests); its host is shown and keyed")]
        public void Endpoint_Valid()
        {
            Check.True(CrashReportHelper.IsValidEndpoint("https://reports.example.org/api/crash"), "https");
            Check.True(CrashReportHelper.IsValidEndpoint("http://127.0.0.1:8080/crash"), "local http");
            Check.False(CrashReportHelper.IsValidEndpoint("http://reports.example.org/api/crash"), "http");
            Check.False(CrashReportHelper.IsValidEndpoint("https://user:pw@reports.example.org/x"), "credentials in the address");
            Check.False(CrashReportHelper.IsValidEndpoint("ftp://reports.example.org/x"), "ftp");
            Check.False(CrashReportHelper.IsValidEndpoint(" "), "empty");
            Check.Eq("reports.example.org", CrashReportHelper.EndpointHost("https://Reports.Example.org/api/crash"), "host");
            Check.Eq("127.0.0.1:8080", CrashReportHelper.EndpointHost("http://127.0.0.1:8080/crash"), "host with port");

            var bugsplat = new CrashReportHelper.ModSettings { Database = "db", ModName = "Taoist" };
            var both = new CrashReportHelper.ModSettings { Database = "db", Endpoint = "https://reports.example.org/api/crash", ModName = "Taoist" };
            var own = new CrashReportHelper.ModSettings { Endpoint = "https://reports.example.org/api/crash", ModName = "Taoist" };
            Check.Eq("taoist", CrashReportHelper.ConsentPart("Taoist", bugsplat), "BugSplat only: key of former versions");
            Check.Eq("taoist@reports.example.org", CrashReportHelper.ConsentPart("Taoist", both), "endpoint in the key");
            Check.Eq("Taoist (BugSplat)", CrashReportHelper.DisplayName(bugsplat), "shown: BugSplat");
            Check.Eq("Taoist (BugSplat, reports.example.org)", CrashReportHelper.DisplayName(both), "shown: both");
            Check.Eq("Taoist (reports.example.org)", CrashReportHelper.DisplayName(own), "shown: endpoint");
        }

        [TestMethod, Description("Endpoint payload: one JSON with the report, its attributes and the time")]
        public void Endpoint_Payload()
        {
            var r = Sample();
            r.AppName = "Taoist";
            r.Log = "line";
            r.Attributes["modId"] = "tzPClH";
            r.Attributes["language"] = "vi";
            var o = Newtonsoft.Json.Linq.JObject.Parse(CrashReportHelper.BuildEndpointPayload(r, 1700000000));
            Check.Eq(1, (int)o["v"], "version");
            Check.Eq("tzPClH", (string)o["modId"], "mod id");
            Check.Eq("Taoist", (string)o["appName"], "app name");
            Check.Eq("2.2.32", (string)o["appVersion"], "app version");
            Check.Eq("abc", (string)o["user"], "anonymous id");
            Check.Eq(r.Callstack, (string)o["callstack"], "callstack");
            Check.Eq("line", (string)o["log"], "log");
            Check.Eq("vi", (string)o["attributes"]["language"], "attributes");
            Check.Eq(1700000000L, (long)o["time"], "time");
        }

        [TestMethod, Description("Endpoint upload: one POST of the JSON to the mod's server (a local stand-in), 2xx = sent; no place = error")]
        public void Endpoint_Send()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            string request = null;
            var server = System.Threading.Tasks.Task.Run(() =>
            {
                using (var c = listener.AcceptTcpClient())
                using (var ns = c.GetStream())
                {
                    var buf = new byte[65536];
                    var all = new StringBuilder();
                    int length = -1, headerEnd = -1;
                    while (headerEnd < 0 || Encoding.UTF8.GetByteCount(all.ToString().Substring(headerEnd)) < length)
                    {
                        var n = ns.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        all.Append(Encoding.UTF8.GetString(buf, 0, n));
                        var text = all.ToString();
                        if (headerEnd < 0 && text.Contains("\r\n\r\n"))
                        {
                            headerEnd = text.IndexOf("\r\n\r\n") + 4;
                            var line = text.Split('\n').FirstOrDefault(x => x.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                            length = line == null ? 0 : int.Parse(line.Substring(15).Trim());
                        }
                    }
                    request = all.ToString();
                    var answer = Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n");
                    ns.Write(answer, 0, answer.Length);
                }
            });
            try
            {
                var r = Sample();
                r.Database = null;
                r.Endpoint = $"http://127.0.0.1:{port}/api/crash";
                r.Attributes["modId"] = "tzPClH";
                Check.Eq("sent", CrashReportHelper.SendAllAsync(r).Result, "sent");
                Check.True(server.Wait(5000), "server done");
                Check.True(request.StartsWith("POST /api/crash HTTP/1.1"), "POST to the path", request);
                Check.True(request.IndexOf("Content-Type: application/json", StringComparison.OrdinalIgnoreCase) >= 0, "json", request);
                Check.True(request.Contains("\"modId\":\"tzPClH\""), "payload", request);
            }
            finally { listener.Stop(); }

            var none = Sample();
            none.Database = null;
            Check.Eq("error: no place to send", CrashReportHelper.SendAllAsync(none).Result, "no place");
            Check.True(CrashReportHelper.IsClientError("error: 429 too many"), "429: not retried");
            Check.False(CrashReportHelper.IsClientError("error: 503 busy"), "503: retried");
            Check.False(CrashReportHelper.IsClientError("error: timeout"), "network: retried");
        }

        [TestMethod]
        public void Endpoint_Override_Mock()
        {
            using (var mock = new global::ModLib.AutoTest.MockBugSplatServer())
            {
                var dir = Path.Combine(Path.GetTempPath(), "modlib-endpoint-" + Guid.NewGuid().ToString("N"));
                try
                {
                    CrashReportHelper.EndpointOverride = mock.EndpointUrl;
                    var r = Sample();
                    r.Database = null;
                    r.Endpoint = "https://reports.example.org/api/crash";
                    r.Attributes["modId"] = "nE7UL2";
                    Check.Eq("sent", CrashReportHelper.SendAllAsync(r).Result, "sent to the mock");
                    var req = mock.Requests.Single();
                    Check.Eq("POST", req.Method, "method");
                    Check.Eq(global::ModLib.AutoTest.MockBugSplatServer.ENDPOINT_PATH, req.Path, "path");
                    Check.Eq(200, req.Status, "status");
                    Check.True(Encoding.UTF8.GetString(req.Body).Contains("\"modId\":\"nE7UL2\""), "payload");
                    mock.SaveEvidence(dir);
                    Check.True(File.Exists(Path.Combine(dir, "01-endpoint.json")), "evidence");
                }
                finally
                {
                    CrashReportHelper.EndpointOverride = null;
                    try { Directory.Delete(dir, true); } catch { }
                }
            }
        }
    }
}
