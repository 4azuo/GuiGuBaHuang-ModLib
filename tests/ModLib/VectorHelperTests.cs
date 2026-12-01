using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;

namespace UnitTests.ModLib
{
    /// <summary>VectorHelper: distances on the grid of the world map.</summary>
    [TestClass]
    public class VectorHelperTests
    {
        [TestMethod, Description("VectorHelper.CalRange (2.3.11): cells between two grid positions = max(|dx|, |dy|) (Chebyshev), not the shorter axis")]
        public void CalRange_IsTheLongerAxis()
        {
            Check.Eq(0, VectorHelper.CalRange(3, 3, 3, 3), "same place");
            Check.Eq(106, VectorHelper.CalRange(10, 29, 116, 54), "the longer axis (106), not the shorter one (25)");
            Check.Eq(100, VectorHelper.CalRange(0, 5, 100, 5), "far away on the same row: 100, not 0");
            Check.Eq(7, VectorHelper.CalRange(0, 0, -7, 7), "a diagonal step is one cell");
            Check.Eq(VectorHelper.CalRange(4, -2, 9, 11), VectorHelper.CalRange(9, 11, 4, -2), "symmetric");
        }
    }
}
