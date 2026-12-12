using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;

namespace UnitTests.ModLib
{
    /// <summary>WebAccount: the keys of the account (DPAPI, token answers, refresh time), no call to the website.</summary>
    [TestClass]
    public class WebAccountTests
    {
        [TestMethod, Description("WebAccount.Protect / Unprotect: DPAPI round trip, the stored text is not the plain one")]
        public void Protect_RoundTrip()
        {
            const string plain = "{\"Access\":\"a-secret\",\"Refresh\":\"r-secret\"}";
            var stored = WebAccount.Protect(plain);
            Check.Eq(false, stored.Contains("secret"), "encrypted");
            Check.Eq(plain, WebAccount.Unprotect(stored), "read back by the same Windows user");
        }

        [TestMethod, Description("WebAccount.ReadTokenReply: the keys and the username of device/token and device/refresh")]
        public void ReadTokenReply_ReadsKeys()
        {
            var auth = WebAccount.ReadTokenReply("{\"access_token\":\"A\",\"refresh_token\":\"R\",\"token_type\":\"Bearer\",\"expires_in\":86400,\"client\":\"tol/modlib\",\"user\":{\"username\":\"fouru\"}}", out var user);
            Check.Eq("A", auth.Access, "access token");
            Check.Eq("R", auth.Refresh, "refresh token");
            Check.Eq("fouru", user, "username");
            Check.Eq(86400L * 1000, auth.ExpiresAt - auth.IssuedAt, "lives expires_in");
            Check.Eq(true, WebAccount.ReadTokenReply("{\"error\":\"authorization_pending\"}", out _) == null, "not a token answer");
            Check.Eq(true, WebAccount.ReadTokenReply(null, out _) == null, "no body");
        }

        [TestMethod, Description("WebAccount.Auth.NeedsRefresh: changed after 20 h, or when over")]
        public void NeedsRefresh_After20Hours()
        {
            const long hour = 3600L * 1000;
            var auth = new WebAccount.Auth { IssuedAt = 0, ExpiresAt = 24 * hour };
            Check.Eq(false, auth.NeedsRefresh(19 * hour), "fresh");
            Check.Eq(true, auth.NeedsRefresh(20 * hour), "20 h old");
            Check.Eq(true, new WebAccount.Auth { IssuedAt = 0, ExpiresAt = hour }.NeedsRefresh(2 * hour), "over");
        }

        [TestMethod, Description("WebAccount.ReadError: the error code of a JSON answer")]
        public void ReadError_ReadsCode()
        {
            Check.Eq("token_expired", WebAccount.ReadError("{\"error\":\"token_expired\"}"), "error");
            Check.Eq(null, WebAccount.ReadError("{\"acked\":3}"), "none");
            Check.Eq(null, WebAccount.ReadError("<html>"), "not JSON");
            Check.Eq(null, WebAccount.ReadError(""), "empty");
        }

        [TestMethod, Description("WebAccount.LinkPage: the /link page of a code with the page to show next, encoded")]
        public void LinkPage_Next()
        {
            Check.Eq("https://example.com/link?code=AB-CD&next=%2Fcharacters", WebAccount.LinkPage("https://example.com/link?code=AB-CD", "/characters"), "after the code");
            Check.Eq("https://example.com/link?next=%2Fcharacters%3Fa%3D1%26b%3D2", WebAccount.LinkPage("https://example.com/link", " /characters?a=1&b=2 "), "no query yet, trimmed, encoded");
            Check.Eq("https://example.com/link?code=AB-CD", WebAccount.LinkPage("https://example.com/link?code=AB-CD", null), "no next");
            Check.Eq(null, WebAccount.LinkPage(null, "/x"), "no page");
        }

        [TestMethod, Description("WebAccount.Register: declared by the mods, the same id answers the first account (one link shared); its address and client header")]
        public void Register_SharedById()
        {
            var first = WebAccount.Register(new WebAccount { Id = "unit-test-site", ApiBase = " https://example.com/api/ ", ClientId = "game/lib", ClientVersion = "1.2" });
            var second = WebAccount.Register(new WebAccount { Id = "unit-test-site", ApiBase = "https://other.example.com" });
            Check.Eq(true, ReferenceEquals(first, second), "the same account");
            Check.Eq(true, ReferenceEquals(first, WebAccount.Get("unit-test-site")), "found by its id");
            Check.Eq("https://example.com/api", first.BaseUrl(), "address trimmed, no last slash");
            Check.Eq("game/lib@1.2", first.ClientHeader, "client header");
            Check.Eq(null, WebAccount.Register(new WebAccount { Id = " " }), "no id");
            Check.Eq(false, new WebAccount { Id = "closed" }.IsOpen, "no address: not open");
        }
    }
}
