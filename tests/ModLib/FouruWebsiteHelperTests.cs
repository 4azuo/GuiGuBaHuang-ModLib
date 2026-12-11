using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;

namespace UnitTests.ModLib
{
    /// <summary>FouruWebsiteHelper: the keys of the account (DPAPI, token answers, refresh time), no call to the website.</summary>
    [TestClass]
    public class FouruWebsiteHelperTests
    {
        [TestMethod, Description("FouruWebsiteHelper.Protect / Unprotect: DPAPI round trip, the stored text is not the plain one")]
        public void Protect_RoundTrip()
        {
            const string plain = "{\"Access\":\"a-secret\",\"Refresh\":\"r-secret\"}";
            var stored = FouruWebsiteHelper.Protect(plain);
            Check.Eq(false, stored.Contains("secret"), "encrypted");
            Check.Eq(plain, FouruWebsiteHelper.Unprotect(stored), "read back by the same Windows user");
        }

        [TestMethod, Description("FouruWebsiteHelper.ReadTokenReply: the keys and the username of device/token and device/refresh")]
        public void ReadTokenReply_ReadsKeys()
        {
            var auth = FouruWebsiteHelper.ReadTokenReply("{\"access_token\":\"A\",\"refresh_token\":\"R\",\"token_type\":\"Bearer\",\"expires_in\":86400,\"client\":\"tol/modlib\",\"user\":{\"username\":\"fouru\"}}", out var user);
            Check.Eq("A", auth.Access, "access token");
            Check.Eq("R", auth.Refresh, "refresh token");
            Check.Eq("fouru", user, "username");
            Check.Eq(86400L * 1000, auth.ExpiresAt - auth.IssuedAt, "lives expires_in");
            Check.Eq(true, FouruWebsiteHelper.ReadTokenReply("{\"error\":\"authorization_pending\"}", out _) == null, "not a token answer");
            Check.Eq(true, FouruWebsiteHelper.ReadTokenReply(null, out _) == null, "no body");
        }

        [TestMethod, Description("FouruWebsiteHelper.Auth.NeedsRefresh: changed after 20 h, or when over")]
        public void NeedsRefresh_After20Hours()
        {
            const long hour = 3600L * 1000;
            var auth = new FouruWebsiteHelper.Auth { IssuedAt = 0, ExpiresAt = 24 * hour };
            Check.Eq(false, auth.NeedsRefresh(19 * hour), "fresh");
            Check.Eq(true, auth.NeedsRefresh(20 * hour), "20 h old");
            Check.Eq(true, new FouruWebsiteHelper.Auth { IssuedAt = 0, ExpiresAt = hour }.NeedsRefresh(2 * hour), "over");
        }

        [TestMethod, Description("FouruWebsiteHelper.ReadError: the error code of a JSON answer")]
        public void ReadError_ReadsCode()
        {
            Check.Eq("token_expired", FouruWebsiteHelper.ReadError("{\"error\":\"token_expired\"}"), "error");
            Check.Eq(null, FouruWebsiteHelper.ReadError("{\"acked\":3}"), "none");
            Check.Eq(null, FouruWebsiteHelper.ReadError("<html>"), "not JSON");
            Check.Eq(null, FouruWebsiteHelper.ReadError(""), "empty");
        }
    }
}
