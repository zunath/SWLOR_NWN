using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.SpawnDefinition;

namespace SWLOR.Game.Server.Tests.Feature;

public class KorribanFortressSpawnDefinitionTests
{
    [TestCase("KorribanDungeonTrooper", 5)]
    [TestCase("KorribanDungeonMarauder", 5)]
    [TestCase("KorribanDungeonGuardian", 20)]
    [TestCase("KorribanDungeonMaster", 120)]
    public void FortressTables_UseTieredRespawnDelays(string tableId, int minutes)
    {
        var table = new KorribanSpawnDefinition().BuildSpawnTables()[tableId];

        table.RespawnDelayMinutes.Should().Be(minutes);
        table.RespawnDelayMaximumMinutes.Should().Be(minutes);
    }
}
