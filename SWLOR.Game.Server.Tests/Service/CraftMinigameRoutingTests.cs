using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Foundation;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>Covers the routing from a crafting skill to the window that crafts it.</summary>
public class CraftMinigameRoutingTests
{
    // The craft rules reach the crafting service through its static facade, which resolves from a container.
    private FacadeContainer _facades = null!;
    private IDisposable _facadeScope = null!;

    [OneTimeSetUp]
    public void BuildFacades() => _facades = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeFacades() => _facades.Dispose();

    [SetUp]
    public void InstallFacades() => _facadeScope = _facades.Install();

    [TearDown]
    public void RemoveFacades() => _facadeScope.Dispose();

    private sealed record Declaration(SkillType Skill, GuiWindowType Window, CraftMinigameType Minigame) : ICraftMinigameRoute;

    private static IEnumerable<SkillType> CraftingSkills() =>
        Enum.GetValues<SkillType>().Where(skill =>
        {
            var attribute = skill.GetAttribute<SkillType, SkillAttribute>();
            return attribute is { IsActive: true, IsShownInCraftMenu: true };
        });

    private static IReadOnlyDictionary<SkillType, ICraftMinigameRoute> RegisteredRoutes() =>
        typeof(ICraftMinigameRoute).Assembly.GetTypes()
            .Where(type => typeof(ICraftMinigameRoute).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
            .Select(type => (ICraftMinigameRoute)Activator.CreateInstance(type)!)
            .ToDictionary(route => route.Skill);

    [Test]
    public void EveryCraftingSkillRoutesToItsOwnMinigame()
    {
        var skills = CraftingSkills().ToList();
        skills.Should().BeEquivalentTo(new[]
        {
            SkillType.Smithery, SkillType.Engineering, SkillType.Fabrication, SkillType.Agriculture, SkillType.Espionage
        });
        var registered = RegisteredRoutes();

        foreach (var skill in skills)
        {
            registered.Should().ContainKey(skill, $"{skill} crafts in its own minigame window");
            var route = CraftMinigameRouting.GetRoute(skill);

            route.Window.Should().NotBe(GuiWindowType.Craft, $"{skill} must not open the retired crafting window");
            route.Window.Should().NotBe(GuiWindowType.Invalid);
            CraftMinigameRouting.GetWindow(skill).Should().Be(route.Window);
        }

        skills.Select(skill => CraftMinigameRouting.GetWindow(skill)).Should().OnlyHaveUniqueItems();
        skills.Select(skill => CraftMinigameRouting.GetRoute(skill).Minigame).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void EveryRecipeInTheGameIsCraftedBySkillWithAMinigame()
    {
        var recipes = typeof(IRecipeListDefinition).Assembly.GetTypes()
            .Where(type => typeof(IRecipeListDefinition).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
            .SelectMany(type => ((IRecipeListDefinition)Activator.CreateInstance(type)!).BuildRecipes())
            .ToList();
        recipes.Should().NotBeEmpty();

        var unrouted = recipes
            .Select(pair => pair.Value.Skill)
            .Distinct()
            .Where(skill => !CraftMinigameRouting.TryGetRoute(skill, out _))
            .ToList();

        unrouted.Should().BeEmpty("no recipe may fall back to a window that no longer exists");
    }

    [Test]
    public void ASkillThatCraftsNothingHasNoRoute()
    {
        CraftMinigameRouting.TryGetRoute(SkillType.Piloting, out _).Should().BeFalse();

        var act = () => CraftMinigameRouting.GetRoute(SkillType.Piloting);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Piloting*");
    }

    [Test]
    public void NoWindowDefinitionBuildsTheRetiredCraftWindow()
    {
        using var validationBuild = GuiLayoutValidator.BeginValidationOnlyBuild();
        var windowTypes = typeof(IGuiWindowDefinition).Assembly.GetTypes()
            .Where(type => typeof(IGuiWindowDefinition).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
            .Select(type => ((IGuiWindowDefinition)Activator.CreateInstance(type)!).BuildWindow().Type)
            .ToList();

        windowTypes.Should().NotContain(GuiWindowType.Craft);
        windowTypes.Should().Contain(RegisteredRoutes().Values.Select(route => route.Window),
            "every routed window is built by a definition");
    }

    [Test]
    public void EspionageCraftsInTheReactionWindow()
    {
        var route = CraftMinigameRouting.GetRoute(SkillType.Espionage);

        route.Window.Should().Be(GuiWindowType.Reaction);
        route.Minigame.Should().Be(CraftMinigameType.Reaction);
    }

    [Test]
    public void SmitheryCraftsInThePlasmaForge()
    {
        var route = CraftMinigameRouting.GetRoute(SkillType.Smithery);

        route.Window.Should().Be(GuiWindowType.Forge);
        route.Minigame.Should().Be(CraftMinigameType.Forge);
    }

    [Test]
    public void AgricultureCooksInTheKitchenWindow()
    {
        var route = CraftMinigameRouting.GetRoute(SkillType.Agriculture);

        route.Window.Should().Be(GuiWindowType.Kitchen);
        route.Minigame.Should().Be(CraftMinigameType.Kitchen);
    }

    [Test]
    public void TheCraftWindowsAreEveryRoutedMinigameWindowAndTheExperiment()
    {
        var windows = CraftMinigameRouting.GetCraftWindows();

        windows.Should().NotContain(GuiWindowType.Craft);
        windows.Should().Contain(RegisteredRoutes().Values.Select(route => route.Window));
        windows.Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void TheResearchExperimentCommitsTheWornGearLikeACraftingWindow()
    {
        CraftMinigameRouting.GetCraftWindows().Should().Contain(GuiWindowType.ResearchExperiment);
        RegisteredRoutes().Values.Select(route => route.Window).Should().NotContain(
            GuiWindowType.ResearchExperiment, "the Experiment crafts no item, so no skill routes its recipes to it");
    }

    [Test]
    public void EquippingIsBlockedWhileAnyRoutedCraftWindowIsOpen()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        directory.Should().NotBeNull();

        var source = File.ReadAllText(Path.Combine(directory!.FullName, "SWLOR.Game.Server", "Domain", "Items", "ItemEquipService.cs"));

        source.Should().Contain("_craftMinigameRouting.IsAnyCraftWindowOpen(creature)");
        source.Should().NotContain("Gui.IsWindowOpen(creature, GuiWindowType.Craft)",
            "a minigame's window must block equipping");
    }

    [Test]
    public void ARegisteredRouteReplacesTheOriginalWindowForItsSkillOnly()
    {
        var routes = CraftMinigameRouting.BuildRoutes(new ICraftMinigameRoute[]
        {
            new Declaration(SkillType.Smithery, GuiWindowType.DebugEnmity, CraftMinigameType.Forge)
        });

        routes[SkillType.Smithery].Window.Should().Be(GuiWindowType.DebugEnmity);
        routes[SkillType.Smithery].Minigame.Should().Be(CraftMinigameType.Forge);
        routes.Should().NotContainKey(SkillType.Engineering);
    }

    [Test]
    public void TwoWindowsForOneSkillIsAnError()
    {
        var act = () => CraftMinigameRouting.BuildRoutes(new ICraftMinigameRoute[]
        {
            new Declaration(SkillType.Smithery, GuiWindowType.DebugEnmity, CraftMinigameType.Forge),
            new Declaration(SkillType.Smithery, GuiWindowType.DebugNuiGallery, CraftMinigameType.Forge)
        });

        act.Should().Throw<InvalidOperationException>().WithMessage("*Smithery*");
    }

    [Test]
    public void EveryRouteInTheGameNamesADistinctSkillAndAnExistingWindow()
    {
        var declarations = typeof(ICraftMinigameRoute).Assembly.GetTypes()
            .Where(type => typeof(ICraftMinigameRoute).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
            .Select(type => (ICraftMinigameRoute)Activator.CreateInstance(type)!)
            .ToList();

        var routes = CraftMinigameRouting.BuildRoutes(declarations);

        routes.Values.Select(route => route.Window).Should().OnlyContain(window => Enum.IsDefined(window));
    }
}
