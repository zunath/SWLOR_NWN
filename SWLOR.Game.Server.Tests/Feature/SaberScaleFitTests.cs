using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

[TestFixture]
public class SaberScaleFitTests
{
    // Body heights the appearance editor allows (droid 0.7 to Wookiee 1.5), and the default.
    [TestCase(.7f)]
    [TestCase(.79f)]
    [TestCase(.85f)]
    [TestCase(1f)]
    [TestCase(1.15f)]
    [TestCase(1.5f)]
    public void TheHeldHiltRendersAtItsAuthoredSizeOnEveryBodyHeight(float wielderScale)
    {
        // The client draws the hilt mesh at wielder scale times item scale; the emitter blade ignores both.
        (wielderScale * SaberScaleFit.GetFitScale(wielderScale)).Should().BeApproximately(1f, 1e-6f);
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    public void AnUnreadableWielderScaleLeavesTheSaberAtItsAuthoredSize(float wielderScale)
    {
        SaberScaleFit.GetFitScale(wielderScale).Should().Be(1f);
    }

    [TestCase(BaseItem.Lightsaber, true)]
    [TestCase(BaseItem.Saberstaff, true)]
    [TestCase(BaseItem.Longsword, false)]
    [TestCase(BaseItem.QuarterStaff, false)]
    [TestCase(BaseItem.Pistol, false)]
    public void OnlyEmitterBladedSabersAreFitted(BaseItem type, bool fitted)
    {
        SaberScaleFit.IsSaber(type).Should().Be(fitted);
    }
}
