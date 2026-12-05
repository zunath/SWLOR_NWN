using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// The checks of the recipe requirements (P5-12h): the bodies that were the members of the two rule types, now on the crafting
/// instance. The perk level is answered by a scripted perk service and the learned recipes by an in-memory database. Every
/// concrete rule type must have a case in each member, found by reflection over the interface's implementations.
/// </summary>
[TestFixture]
public class RecipeRequirementCheckTests
{
    private const uint PlayerObject = 1001;

    private PlayerEngine _engine = null!;
    private InMemoryDBService _db = null!;
    private CraftService _craft = null!;
    private ScriptedProxy _perkScript = null!;
    private readonly Dictionary<PerkType, int> _perkLevels = new();

    [SetUp]
    public void SetUp()
    {
        _engine = new PlayerEngine();
        _db = new InMemoryDBService();
        _perkLevels.Clear();
        var perk = ScriptedProxy.Create<IPerkService>(out _perkScript);
        _perkScript.On("GetPerkLevel", args => _perkLevels.GetValueOrDefault((PerkType)args[1]!));
        _craft = CraftServices.Create(_db, perk);
    }

    [TearDown]
    public void TearDown() => _engine.Dispose();

    [Test]
    public void A_perk_requirement_answers_its_own_text_until_the_perk_reaches_the_level()
    {
        var requirement = new RecipePerkRequirement(PerkType.DNAManipulation, 2, "DNA Manipulation");

        _craft.CheckRecipeRequirement(requirement, PlayerObject).Should().Be("Requires DNA Manipulation 2.");

        _perkLevels[PerkType.DNAManipulation] = 1;
        _craft.CheckRecipeRequirement(requirement, PlayerObject).Should().Be("Requires DNA Manipulation 2.");

        _perkLevels[PerkType.DNAManipulation] = 2;
        _craft.CheckRecipeRequirement(requirement, PlayerObject).Should().BeEmpty();
        _craft.GetRecipeRequirementText(requirement).Should().Be("Requires DNA Manipulation 2.");
        (requirement.PerkType, requirement.RequiredLevel, requirement.PerkName).Should().Be((PerkType.DNAManipulation, 2, "DNA Manipulation"));
    }

    [Test]
    public void An_unlock_requirement_needs_the_recipe_learned()
    {
        var requirement = new RecipeUnlockRequirement(RecipeType.VenomCoating1);
        _db.With(new Player { Id = PlayerEngine.PlayerId });

        _craft.CheckRecipeRequirement(requirement, PlayerObject).Should().Be("Recipe must be learned.");

        _db.With(new Player { Id = PlayerEngine.PlayerId, UnlockedRecipes = { [RecipeType.VenomCoating1] = DateTime.UtcNow } });
        _craft.CheckRecipeRequirement(requirement, PlayerObject).Should().BeEmpty();
        _craft.GetRecipeRequirementText(requirement).Should().Be("Recipe must be learned.");
        requirement.Recipe.Should().Be(RecipeType.VenomCoating1);
    }

    [Test]
    public void An_unknown_rule_type_has_no_case_in_either_member()
    {
        var rule = new UnknownRule();

        var check = () => _craft.CheckRecipeRequirement(rule, PlayerObject);
        var text = () => _craft.GetRecipeRequirementText(rule);

        check.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*UnknownRule*");
        text.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void Every_concrete_rule_type_has_a_case_in_both_members()
    {
        var ruleTypes = typeof(IRecipeRequirement).Assembly.GetTypes()
            .Where(type => typeof(IRecipeRequirement).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        ruleTypes.Should().BeEquivalentTo(new[] { typeof(RecipePerkRequirement), typeof(RecipeUnlockRequirement) });

        foreach (var type in ruleTypes)
        {
            var rule = (IRecipeRequirement)RuntimeHelpers.GetUninitializedObject(type);

            // A case may fail on the values the uninitialized rule lacks, but never with the error of a missing case.
            Run(() => _craft.CheckRecipeRequirement(rule, PlayerObject), $"{type.Name} check");
            Run(() => _craft.GetRecipeRequirementText(rule), $"{type.Name} text");
        }
    }

    [Test]
    public void The_rule_types_hold_only_their_values()
    {
        foreach (var type in new[] { typeof(RecipePerkRequirement), typeof(RecipeUnlockRequirement) })
        {
            type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Should().BeEmpty($"{type.Name} keeps its values and the checks are the checker's");
        }
    }

    private sealed class UnknownRule : IRecipeRequirement
    {
    }

    private static void Run(Action action, string what)
    {
        try
        {
            action();
        }
        catch (ArgumentOutOfRangeException error)
        {
            Assert.Fail($"{what} has no case: {error.Message}");
        }
        catch (Exception)
        {
            // The case ran and read a value the uninitialized rule does not hold.
        }
    }
}
