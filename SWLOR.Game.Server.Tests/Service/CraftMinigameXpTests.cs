using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Circuit;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Kitchen;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Line;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Reaction;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Search;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Foundation;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>Covers the multiplier a minigame puts on its crafts' base XP, which keeps its XP per hour at the old window's.</summary>
public class CraftMinigameXpTests
{
    // The craft rules reach the crafting service through its static facade, which resolves from a container.
    private FacadeContainer _facades = null!;
    private IDisposable _facadeScope = null!;

    private ICraftMinigameXpService CraftMinigameXp => _facades.Get<ICraftMinigameXpService>();

    [OneTimeSetUp]
    public void BuildFacades() => _facades = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeFacades() => _facades.Dispose();

    [SetUp]
    public void InstallFacades() => _facadeScope = _facades.Install();

    [TearDown]
    public void RemoveFacades() => _facadeScope.Dispose();

    [Test]
    public void OnlyAMinigameThatNeedsOneHasAMultiplier_AndOnlyForTheRecipeLevelsThatNeedIt()
    {
        foreach (var minigame in Enum.GetValues<CraftMinigameType>().Where(minigame =>
                     minigame is not (CraftMinigameType.Reaction or CraftMinigameType.Fabricator or CraftMinigameType.Circuit or CraftMinigameType.Line
                         or CraftMinigameType.Search or CraftMinigameType.Kitchen or CraftMinigameType.Forge)))
        {
            foreach (var level in new[] { 1, 10, 11, 50 })
                CraftMinigameXpService.MultiplierFor(minigame, level).Should().Be(1.0, $"{minigame} level {level}");
        }

        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Reaction, 1).Should().BeGreaterThan(1.0);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Reaction, ReactionRules.XpMultiplierLastLevel).Should().BeGreaterThan(1.0);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Reaction, ReactionRules.XpMultiplierLastLevel + 1).Should().Be(1.0);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Reaction, 50).Should().Be(1.0);

        foreach (var level in new[] { 1, 10, 11, 50 })
            CraftMinigameXpService.MultiplierFor(CraftMinigameType.Circuit, level).Should().Be(CircuitRules.XpMultiplierFor(level), $"Circuit level {level}");

        foreach (var level in new[] { 1, 10, 11, 20, 30, 31, 41, 50 })
            CraftMinigameXpService.MultiplierFor(CraftMinigameType.Kitchen, level).Should().Be(KitchenTuning.XpMultiplierForLevel(level), $"Kitchen level {level}");

        // The Line is not a recipe minigame: its level is the fish's, and every level band of fish has a multiplier.
        foreach (var level in new[] { 1, 10, 11, 50, 52 })
            CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, level).Should().BeGreaterThan(1.0, $"Line fish level {level}");

        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 0).Should().Be(LineRules.XpMultiplierLevels0To10);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 10).Should().Be(LineRules.XpMultiplierLevels0To10);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 11).Should().Be(LineRules.XpMultiplierLevels11To20);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 21).Should().Be(LineRules.XpMultiplierLevels21To30);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 31).Should().Be(LineRules.XpMultiplierLevels31To40);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 41).Should().Be(LineRules.XpMultiplierLevels41Up);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 52).Should().Be(LineRules.XpMultiplierLevels41Up);

        // The Search board is not a recipe minigame either: its level is the scavenge site's, 1 to 5 (a level 0 site takes level 1's). At its 3 s pace a
        // board makes more attempts in a visit's time than Quick Search, so CraftSim holds each attempt below today's XP.
        foreach (var level in new[] { 0, 1, 2, 3, 4, 5 })
            CraftMinigameXpService.MultiplierFor(CraftMinigameType.Search, level).Should().Be(SearchRules.XpMultiplierForLevel(level)).And.BeInRange(0.05, 1.0, $"Search site level {level}");
    }

    [Test]
    public void TheForgesMultiplierDiffersByRecipeLevelBand_AndOnlyEverLiftsTheXp()
    {
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Forge, 5).Should().Be(ForgeRules.XpMultiplierLevels1To10);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Forge, 10).Should().Be(ForgeRules.XpMultiplierLevels1To10);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Forge, 11).Should().Be(ForgeRules.XpMultiplierLevels11To20);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Forge, 30).Should().Be(ForgeRules.XpMultiplierLevels21To30);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Forge, 40).Should().Be(ForgeRules.XpMultiplierLevels31To40);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Forge, 53).Should().Be(ForgeRules.XpMultiplierLevels41Up);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Forge).Should().Be(ForgeRules.XpMultiplierLevels1To10, "no level takes the lowest band");
        new[]
        {
            ForgeRules.XpMultiplierLevels1To10, ForgeRules.XpMultiplierLevels11To20, ForgeRules.XpMultiplierLevels21To30,
            ForgeRules.XpMultiplierLevels31To40, ForgeRules.XpMultiplierLevels41Up
        }.Should().OnlyContain(multiplier => multiplier >= 1.0);
    }

    [TestCase(10, 2.5, 25)]
    [TestCase(5, 1.5, 8)]
    [TestCase(150, 1.0, 150)]
    [TestCase(0, 3.0, 0)]
    public void ScaleBaseXpRoundsToTheNearestWholeXp(int baseXp, double multiplier, int expected)
    {
        CraftMinigameXpService.ScaleBaseXp(baseXp, multiplier).Should().Be(expected);
    }

    [Test]
    public void ARecipeWhoseSkillHasNoMinigameKeepsTodaysXp()
    {
        var recipe = new RecipeDetail { Skill = SkillType.Armor, Level = 20 };

        CraftMinigameRouting.TryGetRoute(SkillType.Armor, out _).Should().BeFalse();
        CraftMinigameXp.BaseXp(recipe, 15).Should().Be(Craft.GetBaseRecipeXP(recipe, 15));
    }

    private static readonly SkillType[] PacedSkills = { SkillType.Smithery, SkillType.Engineering, SkillType.Fabrication, SkillType.Agriculture };

    [SetUp]
    public void LoadTheXpChart() => Skill.CacheXPChartData();

    [Test]
    public void TheCraftingPaceMultiplierIsOneNamedConstantOfOnePointOhFive()
    {
        CraftMinigameXpService.CraftingPaceMultiplier.Should().Be(1.05);
    }

    [Test]
    public void OnlyTheFourCraftingSkillsGetTheCraftingPaceMultiplier()
    {
        foreach (var skill in Enum.GetValues<SkillType>())
        {
            var expected = PacedSkills.Contains(skill) ? CraftMinigameXpService.CraftingPaceMultiplier : 1.0;
            CraftMinigameXpService.PaceMultiplierFor(skill).Should().Be(expected, skill.ToString());
            CraftMinigameXpService.AppliesCraftingPace(skill).Should().Be(PacedSkills.Contains(skill), skill.ToString());
        }

        // Gathering, Espionage and every combat skill and Piloting are among the skills that keep today's XP.
        foreach (var skill in new[] { SkillType.Gathering, SkillType.Espionage, SkillType.Armor, SkillType.Piloting })
            CraftMinigameXpService.PaceMultiplierFor(skill).Should().Be(1.0, skill.ToString());
    }

    [TestCase(SkillType.Smithery)]
    [TestCase(SkillType.Engineering)]
    [TestCase(SkillType.Fabrication)]
    [TestCase(SkillType.Agriculture)]
    public void ACraftInAPacedSkillPaysTheGatedXpTimesThePaceMultiplier(SkillType skill)
    {
        var recipe = new RecipeDetail { Skill = skill, Level = 20 };
        var route = CraftMinigameRouting.GetRoute(skill);
        var baseXp = Craft.GetBaseRecipeXP(recipe, 20);
        var gated = CraftMinigameXpService.ScaleBaseXp(baseXp, CraftMinigameXpService.MultiplierFor(route.Minigame, 20));

        CraftMinigameXp.BaseXp(recipe, 20).Should().Be(CraftMinigameXpService.ScaleBaseXp(gated, 1.05));
        CraftMinigameXp.BaseXp(recipe, 20).Should().BeGreaterThan(gated, "600 XP at level is more than 600 after the multiplier");
    }

    [TestCase(SkillType.Gathering)]
    [TestCase(SkillType.Armor)]
    [TestCase(SkillType.Piloting)]
    public void ARecipeOfAnyOtherSkillKeepsTodaysXp(SkillType skill)
    {
        var recipe = new RecipeDetail { Skill = skill, Level = 20 };

        CraftMinigameXp.BaseXp(recipe, 20).Should().Be(Craft.GetBaseRecipeXP(recipe, 20));
    }

    [Test]
    public void EspionageCraftingXpKeepsItsPracticeXpAndItsReactionBand_WithNoPaceMultiplier()
    {
        var recipe = new RecipeDetail { Skill = SkillType.Espionage, Level = 10, PracticeRankLimit = 20 };
        var reaction = CraftMinigameXpService.MultiplierFor(CraftMinigameType.Reaction, 10);

        foreach (var rank in new[] { 0, 10, 15, 19, 20, 30 })
        {
            var practice = SkillXP.GetPracticeXP(10, rank, 20);
            Craft.GetBaseRecipeXP(recipe, rank).Should().Be(practice, $"rank {rank}");
            CraftMinigameXp.BaseXp(recipe, rank).Should().Be(CraftMinigameXpService.ScaleBaseXp(practice, reaction), $"rank {rank}: the Reaction band, nothing more");
        }
    }

    [Test]
    public void ThePaceShare_IsFullAtOrSlowerThanTheModeledPace_AndInProportionBelowIt()
    {
        CraftMinigameXpService.PaceShare(10 * CraftMinigameXpService.ActionSeconds, 10).Should().Be(1.0);
        CraftMinigameXpService.PaceShare(30 * CraftMinigameXpService.ActionSeconds, 10).Should().Be(1.0, "a slower craft is never paid more");
        CraftMinigameXpService.PaceShare(10 * CraftMinigameXpService.ActionSeconds / 2, 10).Should().Be(0.5);
        CraftMinigameXpService.PaceShare(10 * CraftMinigameXpService.ActionSeconds / 4, 10).Should().Be(0.25);
    }

    [Test]
    public void ThePaceShare_ForNoActionsOrNoTime_IsZeroWithoutDividingByZero()
    {
        CraftMinigameXpService.PaceShare(100, 0).Should().Be(0);
        CraftMinigameXpService.PaceShare(100, -3).Should().Be(0);
        CraftMinigameXpService.PaceShare(0, 10).Should().Be(0);
        CraftMinigameXpService.PaceShare(-5, 10).Should().Be(0);
        CraftMinigameXpService.PaceShare(0, 0).Should().Be(0);
    }

    [Test]
    public void ThePaceMultiplierRoundsToTheNearestWholeXpAndNeverLowersAnXp()
    {
        foreach (var baseXp in new[] { 0, 76, 150, 300, 450, 600, 676, 750, 900, 976, 1050, 1200 })
        {
            var paced = CraftMinigameXpService.ScaleBaseXp(baseXp, CraftMinigameXpService.CraftingPaceMultiplier);
            paced.Should().BeGreaterThanOrEqualTo(baseXp);
            paced.Should().Be((int)Math.Round(baseXp * 1.05, MidpointRounding.AwayFromZero));
        }

        CraftMinigameXpService.ScaleBaseXp(600, 1.05).Should().Be(630);
        CraftMinigameXpService.ScaleBaseXp(1200, 1.05).Should().Be(1260);
        CraftMinigameXpService.ScaleBaseXp(0, 1.05).Should().Be(0);
    }

    [Test]
    public void OnlyCraftingCodeReadsTheCraftsBaseXp_SoCombatAndPilotingXpCannotPickUpThePaceMultiplier()
    {
        var serverRoot = Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server");
        var files = Directory.EnumerateFiles(serverRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();

        string[] Mentioning(params string[] needles) => files
            .Where(path => needles.Any(needle => File.ReadAllText(path).Contains(needle, StringComparison.Ordinal)))
            .Select(path => Path.GetFileName(path))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        // The call of BaseXp by whatever receiver, read with the receivers the moves change dropped (the member name alone also names
        // the research payout's own BaseXp members).
        string[] CallingBaseXp() => files
            .Where(path => File.ReadAllText(path) is var text && text.Contains("BaseXp(", StringComparison.Ordinal) &&
                           StaticHelperSource.Normalise(text).Contains("BaseXp(recipe, rank)", StringComparison.Ordinal))
            .Select(path => Path.GetFileName(path))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        // BaseXp is the only member that applies the pace; the fishing fight scales its own XP with the Line's band alone.
        CallingBaseXp().Should().Equal("CraftSessionLifecycle.cs");
        Mentioning("CraftingPaceMultiplier", "PaceMultiplierFor", "AppliesCraftingPace")
            .Should().Equal(StaticHelperSource.PathsOf("CraftMinigameXp.cs").Select(path => Path.GetFileName(path)));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
