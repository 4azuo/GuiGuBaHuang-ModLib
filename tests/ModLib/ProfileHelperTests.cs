using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using System.Threading;

namespace UnitTests.ModLib
{
    /// <summary>ProfileHelper: sections of code timed while it measures (a load scenario).</summary>
    [TestClass]
    public class ProfileHelperTests
    {
        [TestMethod, Description("ProfileHelper (2.3.11): off nothing is noted; sections nest (own time less the inner ones); the game's work is not the mods' time")]
        public void Sections_NestAndGameApart()
        {
            ProfileHelper.Stop();
            ProfileHelper.Add("off", ProfileHelper.Now());
            Check.True(!ProfileHelper.Sections.ContainsKey("off"), "off: nothing noted");

            ProfileHelper.Start();
            try
            {
                var outer = ProfileHelper.Now();
                Thread.Sleep(5);
                var inner = ProfileHelper.Now();
                Thread.Sleep(20);
                ProfileHelper.Add("game hit", inner, true);
                ProfileHelper.Add("cast", outer);
                ProfileHelper.Frame(0.016f);

                var cast = ProfileHelper.Sections["cast"];
                var hit = ProfileHelper.Sections["game hit"];
                Check.Eq(1, cast.Calls, "one call");
                Check.True(cast.TotalMs >= hit.TotalMs, "the outer section holds the inner one");
                Check.True(cast.SelfMs < cast.TotalMs - 15, $"its own time is less the inner one ({cast.SelfMs:0.0} of {cast.TotalMs:0.0})");
                Check.True(hit.Game && !cast.Game, "the game's work marked");
                Check.Eq(1, ProfileHelper.Frames, "one frame");
                Check.True(ProfileHelper.ModAvgMs < hit.TotalMs, $"the mods' time of the frame leaves the game's work out ({ProfileHelper.ModAvgMs:0.0} ms)");
                Check.True(ProfileHelper.GameAvgMs >= 15, "the game's work of the frame");
            }
            finally { ProfileHelper.Stop(); }
        }
    }
}
