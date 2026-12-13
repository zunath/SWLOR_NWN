using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.SpawnService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The test-server /spawnnpc command: reading its arguments, finding NPC ships in space and creature blueprints on foot
/// by tag or name, and its gating to explicit test and development servers.
/// </summary>
public class NpcSpawnRulesTests
{
    private static readonly ShipNpcEntry[] ShipPresets =
    {
        new() { CreatureTag = "t3sitharmftr", Name = "Sith Armada Fighter", Level = 25, Size = ShipSize.Small, Difficulty = "Normal", Role = "Fighter" },
        new() { CreatureTag = "t1sitharmftr", Name = "Sith Armada Fighter", Level = 5, Size = ShipSize.Small, Difficulty = "Normal", Role = "Fighter" },
        new() { CreatureTag = "t1fighter", Name = "Septra Khanate Fighter", Level = 3, Size = ShipSize.Small, Difficulty = "Normal", Role = "Fighter" },
        new() { CreatureTag = "sithcap2", Name = "Derriphan Destroyer", Level = 65, Size = ShipSize.Capital, Difficulty = "Boss", Role = "Gunship" },
    };

    private static readonly DMBlueprint[] Palette =
    {
        Creature("kath_hound2", "Kath Hound", "World Creatures / Dantooine", 5f, "Hostile"),
        Creature("kath_hound", "Kath Hound", "World Creatures / Dantooine", 3f, "Hostile"),
        Creature("vellen_merchant", "Vellen Trader", "NPCs / Merchants", null, ""),
        Creature("sithcap2", "Derriphan Destroyer", "Space / Sith", 40f, "Hostile"),
        Creature("kath_hound", "Kath Hound", "Not in palette", null, ""),
    };

    private static DMBlueprint Creature(string resref, string name, string category, float? challengeRating, string faction) =>
        new(resref, name, category, DMBlueprintCategory.Creatures, DMBlueprintSource.Custom, challengeRating, faction);

    private static System.Collections.Generic.List<ShipNpcEntry> FindShip(string query) =>
        NpcSpawnRules.Find(NpcSpawnRules.Ships(ShipPresets), query, x => x.CreatureTag, x => x.Name);

    private static System.Collections.Generic.List<DMBlueprint> FindCreature(string query) =>
        NpcSpawnRules.Find(NpcSpawnRules.GroundCreatures(Palette, ShipPresets), query, x => x.Resref, x => x.Name);

    [TestCase(new[] { "Derriphan", "Destroyer" }, "Derriphan Destroyer", 1)]
    [TestCase(new[] { "t1fighter", "3" }, "t1fighter", 3)]
    [TestCase(new[] { "sith", "armada", "fighter", "5" }, "sith armada fighter", 5)]
    [TestCase(new[] { " t1fighter ", "" }, "t1fighter", 1)]
    [TestCase(new[] { "3" }, "3", 1)]
    public void TryParse_ReadsTheSearchAndATrailingCount(string[] args, string query, int count)
    {
        NpcSpawnRules.TryParse(args, out var parsedQuery, out var parsedCount, out var error).Should().BeTrue();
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
        NpcSpawnRules.TryParse(args, out _, out _, out var error).Should().BeFalse();
        error.Should().NotBeEmpty();
    }

    [Test]
    public void FindShip_PrefersAnExactTag()
    {
        FindShip("T3SITHARMFTR").Select(x => x.CreatureTag).Should().Equal("t3sitharmftr");
    }

    [Test]
    public void FindShip_ReturnsEveryTierOfAnExactName_LowestLevelFirst()
    {
        FindShip("sith armada fighter").Select(x => x.CreatureTag).Should().Equal("t1sitharmftr", "t3sitharmftr");
    }

    [Test]
    public void FindShip_MatchesEveryWordAgainstTheNameOrTag()
    {
        FindShip("destroyer").Select(x => x.CreatureTag).Should().Equal("sithcap2");
        FindShip("fighter t1").Select(x => x.CreatureTag).Should().Equal("t1fighter", "t1sitharmftr");
        FindShip("khanate").Select(x => x.CreatureTag).Should().Equal("t1fighter");
        FindShip("corvette").Should().BeEmpty();
        FindShip(" ").Should().BeEmpty();
    }

    [Test]
    public void GroundCreatures_ListEachBlueprintOnceWithoutShips_ByNameThenResref()
    {
        NpcSpawnRules.GroundCreatures(Palette, ShipPresets).Select(x => x.Resref)
            .Should().Equal("kath_hound", "kath_hound2", "vellen_merchant");
    }

    [Test]
    public void FindCreature_ByResrefNameOrWords()
    {
        FindCreature("KATH_HOUND").Select(x => x.Resref).Should().Equal("kath_hound");
        FindCreature("kath hound").Select(x => x.Resref).Should().Equal("kath_hound", "kath_hound2");
        FindCreature("trader").Select(x => x.Resref).Should().Equal("vellen_merchant");
        FindCreature("destroyer").Should().BeEmpty("NPC ships only spawn in space");
    }

    [Test]
    public void Describe_NamesTheShipItsTagAndItsStats()
    {
        NpcSpawnRules.Describe(ShipPresets[3]).Should().Be("Derriphan Destroyer (sithcap2): level 65 Capital Boss Gunship");
    }

    [Test]
    public void Describe_NamesTheCreatureItsResrefAndWhatThePaletteKnows()
    {
        NpcSpawnRules.Describe(Palette[1]).Should().Be("Kath Hound (kath_hound): World Creatures / Dantooine, CR 3, Hostile");
        NpcSpawnRules.Describe(Palette[2]).Should().Be("Vellen Trader (vellen_merchant): NPCs / Merchants");
    }

    [Test]
    public void EveryNpcShipPreset_CarriesItsBlueprintName()
    {
        RevampNpcShipCatalog.Ships.Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.Name));
        NpcSpawnRules.Find(NpcSpawnRules.Ships(RevampNpcShipCatalog.Ships), "Derriphan Destroyer", x => x.CreatureTag, x => x.Name)
            .Select(x => x.CreatureTag).Should().Equal("sithcap2");
    }

    [TestCase(ServerEnvironmentType.Production, true)]
    [TestCase(ServerEnvironmentType.Production, false)]
    [TestCase(ServerEnvironmentType.Test, false)]
    [TestCase(ServerEnvironmentType.Development, false)]
    public void TheCommand_IsMissingOutsideAnExplicitTestOrDevServer(ServerEnvironmentType environment, bool isExplicit)
    {
        new NpcSpawnTestChatCommand().BuildChatCommands(environment, isExplicit).Should().BeEmpty();
    }

    [TestCase(ServerEnvironmentType.Test)]
    [TestCase(ServerEnvironmentType.Development)]
    public void TheCommand_ExistsOnAnExplicitTestOrDevServer(ServerEnvironmentType environment)
    {
        var commands = new NpcSpawnTestChatCommand().BuildChatCommands(environment, true);
        commands.Keys.Should().Equal("spawnnpc");
        commands["spawnnpc"].Authorization.Should().Be(AuthorizationLevel.Admin);
        commands["spawnnpc"].AvailableToAllOnTestEnvironment.Should().BeTrue();
        commands["spawnnpc"].RequiresTarget.Should().BeFalse();
    }
}
