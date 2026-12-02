using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Const;
using ModLib.Helper;

namespace UnitTests.ModLib
{
    /// <summary>
    /// Pure clamp helpers for AddUnitMoney (inventory path, not RewardPropMoney).
    /// </summary>
    [TestClass]
    public class WUnitMoneyDeltaTests
    {
        [TestMethod, Description("Money prop id is vanilla lingshi 10001")]
        public void MoneyPropId_IsLingshi10001()
        {
            Check.Eq(10001, ModLibConst.MONEY_PROP_ID, "MONEY_PROP_ID");
        }

        [TestMethod, Description("ComputeUnitMoneyDelta: zero when add is 0")]
        public void ComputeDelta_ZeroAdd_ReturnsZero()
        {
            Check.Eq(0, WUnitHelper.ComputeUnitMoneyDelta(100, 0), "100+0");
            Check.Eq(0, WUnitHelper.ComputeUnitMoneyDelta(0, 0), "0+0");
        }

        [TestMethod, Description("ComputeUnitMoneyDelta: SetUnitMoney(0) shape is -current")]
        public void ComputeDelta_SetToZero_IsNegativeCurrent()
        {
            Check.Eq(-2500, WUnitHelper.ComputeUnitMoneyDelta(2500, 0 - 2500), "SetUnitMoney(0) from 2500");
            Check.Eq(0, WUnitHelper.ComputeUnitMoneyDelta(0, 0 - 0), "already zero");
        }

        [TestMethod, Description("ComputeUnitMoneyDelta: clamps at int.MaxValue")]
        public void ComputeDelta_ClampsAtIntMax()
        {
            Check.Eq(10, WUnitHelper.ComputeUnitMoneyDelta(int.MaxValue - 10, 100), "near MaxValue +100 => +10");
            Check.Eq(0, WUnitHelper.ComputeUnitMoneyDelta(int.MaxValue, 1), "already MaxValue");
        }

        [TestMethod, Description("ComputeUnitMoneyDelta: clamps at int.MinValue")]
        public void ComputeDelta_ClampsAtIntMin()
        {
            Check.Eq(-5, WUnitHelper.ComputeUnitMoneyDelta(int.MinValue + 5, -100), "near MinValue -100 => -5");
        }
    }
}
