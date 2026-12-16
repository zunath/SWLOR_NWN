using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorEvacuationTests
{
    /// <summary>
    /// Checks someone still inside a closing area is sent somewhere else after a few tries: a link end
    /// nobody can land on must not keep the area, and one of the loaded-area slots, for good.
    /// </summary>
    [TestCase(0, AreaEditorWayOut.LinkExit)]
    [TestCase(4, AreaEditorWayOut.LinkExit)]
    [TestCase(5, AreaEditorWayOut.OwnLocation)]
    [TestCase(9, AreaEditorWayOut.OwnLocation)]
    [TestCase(10, AreaEditorWayOut.ModuleStart)]
    [TestCase(500, AreaEditorWayOut.ModuleStart)]
    public void GetWayOut_WithALink_MovesOnAfterAFewTries(int attempt, AreaEditorWayOut expected)
    {
        AreaEditorEvacuation.GetWayOut(attempt, 5, true).Should().Be(expected);
    }

    /// <summary>Checks an area without a usable link starts with each occupant's own way out.</summary>
    [TestCase(0, AreaEditorWayOut.OwnLocation)]
    [TestCase(4, AreaEditorWayOut.OwnLocation)]
    [TestCase(5, AreaEditorWayOut.ModuleStart)]
    [TestCase(60, AreaEditorWayOut.ModuleStart)]
    public void GetWayOut_WithoutALink_StartsWithTheOccupantsOwnLocation(int attempt, AreaEditorWayOut expected)
    {
        AreaEditorEvacuation.GetWayOut(attempt, 5, false).Should().Be(expected);
    }

    /// <summary>Checks odd input never picks a way out that does not exist.</summary>
    [Test]
    public void GetWayOut_ToleratesOddInput()
    {
        AreaEditorEvacuation.GetWayOut(-3, 5, true).Should().Be(AreaEditorWayOut.LinkExit);
        AreaEditorEvacuation.GetWayOut(1, 0, true).Should().Be(AreaEditorWayOut.OwnLocation);
        AreaEditorEvacuation.GetWayOut(0, 0, false).Should().Be(AreaEditorWayOut.OwnLocation);
    }
}
