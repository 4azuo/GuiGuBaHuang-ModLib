using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using System;

namespace UnitTests.ModLib
{
    /// <summary>ErrorRepeat: an error that comes again and again is written once, then only counted.</summary>
    [TestClass]
    public class ErrorRepeatTests
    {
        private static readonly DateTime T0 = new DateTime(2027, 1, 1, 12, 0, 0);

        [TestMethod, Description("An error at every frame: the first in full, a line at 10, 100, 1000, nothing between")]
        public void EveryFrame()
        {
            var r = new ErrorRepeat();
            int full = 0, counted = 0;
            for (var i = 0; i < 1000; i++)
            {
                var act = r.Note("npe", T0.AddMilliseconds(16 * i), out var times);
                Check.Eq(i + 1, times, "times");
                if (act == ErrorRepeat.Act.Full) full++;
                if (act == ErrorRepeat.Act.Count) counted++;
            }
            Check.Eq(1, full, "written in full once");
            Check.Eq(3, counted, "10, 100, 1000");
        }

        [TestMethod, Description("Another error is new; the same one after QuietTime without it is new again")]
        public void NewAgain()
        {
            var r = new ErrorRepeat { QuietTime = TimeSpan.FromSeconds(30) };
            Check.Eq(ErrorRepeat.Act.Full, r.Note("a", T0, out _), "a");
            Check.Eq(ErrorRepeat.Act.Full, r.Note("b", T0, out _), "b is another one");
            Check.Eq(ErrorRepeat.Act.Skip, r.Note("a", T0.AddSeconds(29), out _), "a again");
            Check.Eq(ErrorRepeat.Act.Skip, r.Note("a", T0.AddSeconds(58), out _), "still coming: 29 s since the last one");
            Check.Eq(ErrorRepeat.Act.Full, r.Note("a", T0.AddSeconds(88), out var times), "quiet for 30 s");
            Check.Eq(1, times, "counted from 1 again");
        }

        [TestMethod, Description("The keys kept are bounded; a null key is taken")]
        public void Bounded()
        {
            var r = new ErrorRepeat { MaxKeys = 3 };
            foreach (var k in new[] { null, "1", "2" }) Check.Eq(ErrorRepeat.Act.Full, r.Note(k, T0, out _), k ?? "null");
            Check.Eq(ErrorRepeat.Act.Skip, r.Note(null, T0, out _), "null kept");
            Check.Eq(ErrorRepeat.Act.Full, r.Note("3", T0, out _), "the others forgotten");
            Check.Eq(ErrorRepeat.Act.Full, r.Note("1", T0, out _), "1 is new again");
        }
    }
}
