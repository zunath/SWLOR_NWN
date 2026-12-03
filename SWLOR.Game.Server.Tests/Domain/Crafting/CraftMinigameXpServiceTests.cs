using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// The base XP instance built with fakes: it reads the recipe's XP from the crafting service and the minigame route from the
/// routing service it is given, and applies the minigame's multiplier and the crafting pace in that order.
/// </summary>
[TestFixture]
public class CraftMinigameXpServiceTests
{
    private const int RecipeXp = 1000;

    private ScriptedProxy _craftScript = null!;
    private ScriptedProxy _routingScript = null!;
    private CraftMinigameXpService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var craft = ScriptedProxy.Create<ICraftService>(out _craftScript);
        _craftScript.On("GetBaseRecipeXP", _ => RecipeXp);
        var routing = ScriptedProxy.Create<ICraftMinigameRoutingService>(out _routingScript);
        _routingScript.On("TryGetRoute", args =>
        {
            if ((SkillType)args[0]! == SkillType.Smithery)
            {
                args[1] = new CraftMinigameRoute(SkillType.Smithery, default, CraftMinigameType.Forge);
                return true;
            }

            args[1] = null;
            return false;
        });
        _service = new CraftMinigameXpService(craft, routing);
    }

    [Test]
    public void BaseXp_OfASkillWithNoMinigameIsTheRecipesXp()
    {
        var recipe = new RecipeDetail { Skill = SkillType.Armor, Level = 20 };

        _service.BaseXp(recipe, 15).Should().Be(RecipeXp);

        _craftScript.Calls.Should().ContainSingle(call => call.Member == "GetBaseRecipeXP" && ReferenceEquals(call.Arguments[0], recipe) && (int)call.Arguments[1]! == 15);
    }

    [Test]
    public void BaseXp_OfARoutedSkillScalesByTheMinigamesMultiplierThenTheCraftingPace()
    {
        var recipe = new RecipeDetail { Skill = SkillType.Smithery, Level = 12 };
        var gated = CraftMinigameXpService.ScaleBaseXp(RecipeXp, ForgeRules.XpMultiplierForLevel(12));

        _service.BaseXp(recipe, 10).Should().Be(CraftMinigameXpService.ScaleBaseXp(gated, CraftMinigameXpService.CraftingPaceMultiplier));
    }

    [Test]
    public void BaseXp_ReadsTheRouteOfTheRecipesSkillFromTheRoutingServiceItWasGiven()
    {
        _service.BaseXp(new RecipeDetail { Skill = SkillType.Smithery, Level = 5 }, 1);
        _service.BaseXp(new RecipeDetail { Skill = SkillType.Armor, Level = 5 }, 1);

        _routingScript.Calls.Select(call => (SkillType)call.Arguments[0]!).Should().Equal(SkillType.Smithery, SkillType.Armor);
    }
}
