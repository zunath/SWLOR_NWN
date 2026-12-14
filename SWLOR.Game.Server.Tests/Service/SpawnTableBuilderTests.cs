using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.SpawnDefinition;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

public class SpawnTableBuilderTests
{
    [Test]
    public void WithRespawnDelay_SetsOnlyTheActiveSpawnAndKeepsTheTableWindow()
    {
        var tables = new SpawnTableBuilder()
            .Create("TEST_TABLE")
            .RespawnDelay(5)
            .AddSpawn(ObjectType.Creature, "slow")
            .WithRespawnDelay(10)
            .AddSpawn(ObjectType.Creature, "normal")
            .Build();

        var table = tables["TEST_TABLE"];
        table.RespawnDelayMinutes.Should().Be(5);
        table.RespawnDelayMaximumMinutes.Should().Be(5);
        table.Spawns.Single(spawn => spawn.Resref == "slow").RespawnDelayMinutes.Should().Be(10);
        table.Spawns.Single(spawn => spawn.Resref == "normal").RespawnDelayMinutes.Should().BeNull();
    }

    [Test]
    public void WithRespawnDelay_ClampsValuesBelowOneMinute()
    {
        var tables = new SpawnTableBuilder()
            .Create("TEST_TABLE")
            .AddSpawn(ObjectType.Creature, "spawn")
            .WithRespawnDelay(0)
            .Build();

        tables["TEST_TABLE"].Spawns.Single().RespawnDelayMinutes.Should().Be(1);
    }

    [Test]
    public void KorribanFortressIndustrial_HeavyDroidRespawnsSlowerThanItsTableMates()
    {
        var table = new KorribanSpawnDefinition().BuildSpawnTables()["KorribanDungeonIndustrial"];

        table.RespawnDelayMinutes.Should().Be(5);
        table.RespawnDelayMaximumMinutes.Should().Be(5);
        table.Spawns.Single(spawn => spawn.Resref == "vkorrdundroidhvy").RespawnDelayMinutes.Should().Be(10);
        table.Spawns.Single(spawn => spawn.Resref == "vkorrdunmarauder").RespawnDelayMinutes.Should().BeNull();
        table.Spawns.Single(spawn => spawn.Resref == "vkorrdunsorc").RespawnDelayMinutes.Should().BeNull();
    }
}
