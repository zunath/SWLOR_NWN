using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanScheduleReroutingTests
{
    private static readonly Func<uint, uint, bool, bool> ShouldRedirect =
        typeof(EshanCitadelLife).GetMethod("ShouldRedirect", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<uint, uint, bool, bool>>();

    [TestCase(1u, 2u, true, true)]
    [TestCase(1u, 1u, true, false)]
    [TestCase(1u, 2u, false, false)]
    public void SetANewDestinationOnlyFromAnAnchorInTheCurrentArea(
        uint previousTarget, uint scheduledTarget, bool sameArea, bool shouldRedirect) =>
        ShouldRedirect(previousTarget, scheduledTarget, sameArea).Should().Be(shouldRedirect);
}
