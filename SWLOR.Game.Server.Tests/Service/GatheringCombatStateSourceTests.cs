using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Service.Search;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The engine's combat flag goes up on a whole party when one member deals damage, so the gathering windows must not end on it alone.
/// The behavior itself is covered in the engine by <c>GatheringCombatStateEngineTests</c>.
/// </summary>
public class GatheringCombatStateSourceTests
{
    [TestCase("ProspectingService", "NwnProspectingWorld.cs")]
    [TestCase("ScavengeService", "NwnScavengeWorld.cs")]
    public void GatheringWindows_AskForTheGatherersOwnFight(string folder, string file)
    {
        var source = File.ReadAllText(Path.Combine(TestRepository.FindRoot(), "SWLOR.Game.Server", "Service", folder, file));

        source.Should().Contain("Combat.IsPersonallyInCombat(player)");
        source.Should().NotContain("GetIsInCombat(");
    }
}
