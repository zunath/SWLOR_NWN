using NUnit.Framework;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature
{
    [TestFixture]
    public class EshanCerinShopTests
    {
        [TestCase(419, true, "ve_home")]
        [TestCase(420, true, "ve_shop_counter")]
        [TestCase(539, true, "ve_shop_counter")]
        [TestCase(540, true, "ve_home")]
        [TestCase(600, true, "ve_stall")]
        [TestCase(1080, true, "ve_home")]
        [TestCase(450, false, "ve_home")]
        public void VennVisitsBeforeHisStallOpens(int minute, bool shopPresent, string expected)
        {
            Assert.That(typeof(EshanCitadelLife).GetMethod("GetVennStop", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.CreateDelegate<Func<int, bool, string>>()(minute, shopPresent), Is.EqualTo(expected));
        }
    }
}
