using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The test-server /spawnnpc command: reading its arguments, finding NPC ships by tag or name in the generated presets,
/// and its gating to explicit test and development servers.
/// </summary>
public class NpcShipSpawnRulesTests
{
    private static readonly ShipNpcEntry[] Ships =
    {
        new() { CreatureTag = "t1sitharmftr", Name = "Sith Armada Fighter", Level = 5, Size = ShipSize.Small, Difficulty = "Normal", Role = "Fighter" },
        new() { CreatureTag = "t3sitharmftr", Name = "Sith Armada Fighter", Level = 25, Size = ShipSize.Small, Difficulty = "Normal", Role = "Fighter" },
        new() { CreatureTag = "t1fighter", Name = "Septra Khanate Fighter", Level = 3, Size = ShipSize.Small, Difficulty = "Normal", Role = "Fighter" },
        new() { CreatureTag = "sithcap2", Name = "Derriphan Destroyer", Level = 65, Size = ShipSize.Capital, Difficulty = "Boss", Role = "Gunship" },
    };

    [TestCase(new[] { "Derriphan", "Destroyer" }, "Derriphan Destroyer", 1)]
    [TestCase(new[] { "t1fighter", "3" }, "t1fighter", 3)]
    [TestCase(new[] { "sith", "armada", "fighter", "5" }, "sith armada fighter", 5)]
    [TestCase(new[] { " t1fighter ", "" }, "t1fighter", 1)]
    [TestCase(new[] { "3" }, "3", 1)]
    public void TryParse_ReadsTheSearchAndATrailingCount(string[] args, string query, int count)
    {
        NpcShipSpawnRules.TryParse(args, out var parsedQuery, out var parsedCount, out var error).Should().BeTrue();
        parsedQuery.Should().Be(query);
        parsedCount.Should().Be(count);
        error.Should().BeEmpty();
    }

    // The words of the command, split on '|'.
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("t1fighter|0")]
    [TestCase("t1fighter|6")]
    [TestCase("t1fighter|-1")]
    public void TryParse_RefusesNoSearchOrACountOutOfRange(string words)
    {
        var args = words.Length == 0 ? new string[0] : words.Split('|');
        NpcShipSpawnRules.TryParse(args, out _, out _, out var error).Should().BeFalse();
        error.Should().NotBeEmpty();
    }

    [Test]
    public void Find_PrefersAnExactTag()
    {
        NpcShipSpawnRules.Find(Ships, "T3SITHARMFTR").Select(x => x.CreatureTag).Should().Equal("t3sitharmftr");
    }

    [Test]
    public void Find_ReturnsEveryTierOfAnExactName_LowestLevelFirst()
    {
        NpcShipSpawnRules.Find(Ships, "sith armada fighter").Select(x => x.CreatureTag).Should().Equal("t1sitharmftr", "t3sitharmftr");
    }

    [Test]
    public void Find_MatchesEveryWordAgainstTheNameOrTag()
    {
        NpcShipSpawnRules.Find(Ships, "destroyer").Select(x => x.CreatureTag).Should().Equal("sithcap2");
        NpcShipSpawnRules.Find(Ships, "fighter t1").Select(x => x.CreatureTag).Should().Equal("t1fighter", "t1sitharmftr");
        NpcShipSpawnRules.Find(Ships, "khanate").Select(x => x.CreatureTag).Should().Equal("t1fighter");
        NpcShipSpawnRules.Find(Ships, "corvette").Should().BeEmpty();
        NpcShipSpawnRules.Find(Ships, " ").Should().BeEmpty();
    }

    [Test]
    public void Describe_NamesTheShipItsTagAndItsStats()
    {
        NpcShipSpawnRules.Describe(Ships[3]).Should().Be("Derriphan Destroyer (sithcap2): level 65 Capital Boss Gunship");
    }

    [Test]
    public void EveryNpcShipPreset_CarriesItsBlueprintName()
    {
        RevampNpcShipCatalog.Ships.Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.Name));
        NpcShipSpawnRules.Find(RevampNpcShipCatalog.Ships, "Derriphan Destroyer").Select(x => x.CreatureTag).Should().Equal("sithcap2");
    }

    [TestCase(ServerEnvironmentType.Production, true)]
    [TestCase(ServerEnvironmentType.Production, false)]
    [TestCase(ServerEnvironmentType.Test, false)]
    [TestCase(ServerEnvironmentType.Development, false)]
    public void TheCommand_IsMissingOutsideAnExplicitTestOrDevServer(ServerEnvironmentType environment, bool isExplicit)
    {
        new NpcShipTestChatCommand().BuildChatCommands(environment, isExplicit).Should().BeEmpty();
    }

    [TestCase(ServerEnvironmentType.Test)]
    [TestCase(ServerEnvironmentType.Development)]
    public void TheCommand_ExistsOnAnExplicitTestOrDevServer(ServerEnvironmentType environment)
    {
        var commands = new NpcShipTestChatCommand().BuildChatCommands(environment, true);
        commands.Keys.Should().Equal("spawnnpc");
        commands["spawnnpc"].Authorization.Should().Be(AuthorizationLevel.Admin);
        commands["spawnnpc"].AvailableToAllOnTestEnvironment.Should().BeTrue();
        commands["spawnnpc"].RequiresTarget.Should().BeFalse();
    }
}
