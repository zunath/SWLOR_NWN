using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.CraftService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A recipe id saved in player data (a blueprint item's BLUEPRINT_RECIPE_ID, a craft session left at logout) that the running build does not
/// register, as after a rollback that kept the database: nothing crafts or researches it, nothing throws, and the blueprint item is never
/// changed, so a build that registers the recipe again uses it as normal.
/// </summary>
[TestFixture]
public class UnavailableRecipeRulesTests
{
    private const RecipeType Undefined = (RecipeType)999999;
    private static readonly RecipeType Defined = Enum.GetValues<RecipeType>().First(x => x != RecipeType.Invalid);

    private static bool IsDefined(RecipeType recipe) => recipe != RecipeType.Invalid && Enum.IsDefined(recipe);

    [Test]
    public void IsUnavailable_OnlyForASetIdTheBuildDoesNotRegister()
    {
        UnavailableRecipeRules.IsUnavailable(Undefined, IsDefined).Should().BeTrue();
        UnavailableRecipeRules.IsUnavailable(Defined, IsDefined).Should().BeFalse();
        UnavailableRecipeRules.IsUnavailable(RecipeType.Invalid, IsDefined).Should().BeFalse("no blueprint is not an unavailable one");
    }

    [Test]
    public void GetProblem_NamesTheBlueprintFirst_ThenTheRecipe()
    {
        UnavailableRecipeRules.GetProblem(Undefined, Undefined, IsDefined).Should().Be(UnavailableRecipeRules.BlueprintMessage);
        UnavailableRecipeRules.GetProblem(Defined, Undefined, IsDefined).Should().Be(UnavailableRecipeRules.BlueprintMessage);
        UnavailableRecipeRules.GetProblem(Undefined, RecipeType.Invalid, IsDefined).Should().Be(UnavailableRecipeRules.RecipeMessage);
        UnavailableRecipeRules.GetProblem(Defined, RecipeType.Invalid, IsDefined).Should().BeEmpty();
        UnavailableRecipeRules.GetProblem(Defined, Defined, IsDefined).Should().BeEmpty();
    }

    [Test]
    public void Messages_ArePlainAscii()
    {
        foreach (var message in new[] { UnavailableRecipeRules.RecipeMessage, UnavailableRecipeRules.BlueprintMessage })
        {
            message.Should().EndWith("not available on this server version.");
            message.All(c => c < 128).Should().BeTrue();
        }
    }

    [Test]
    public void EveryPathFromSavedPlayerDataToTheCatalog_ChecksTheIdFirst()
    {
        static string Read(params string[] path) => UndefinedStructureRulesTests.ReadSource(path);
        static string Method(string source, string signature) => UndefinedStructureRulesTests.ExtractMethod(source, signature);

        // Selecting a blueprint, for crafting or research, refuses one whose recipe is unregistered before reading its recipe.
        var recipes = Read("SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "RecipesViewModel.cs");
        var validate = Method(recipes, "private bool ValidateBlueprint(uint item)");
        validate.Should().Contain("if (!Craft.TryGetRecipe(blueprint.Recipe, out var recipe))");
        validate.Should().Contain("UnavailableRecipeRules.BlueprintMessage");
        validate.Should().NotContain("Craft.GetRecipe(");
        var craftOrResearch = Method(recipes, "public Action OnClickCraftOrResearch()");
        craftOrResearch.IndexOf("Craft.GetUnavailableRecipeProblem(recipe, _selectedBlueprintItem)", StringComparison.Ordinal)
            .Should().BeGreaterThan(-1).And.BeLessThan(craftOrResearch.IndexOf("Craft.GetRecipe(recipe)", StringComparison.Ordinal));
        craftOrResearch.Should().Contain("if (!Craft.TryGetRecipe(recipeType, out var recipe))");
        Method(recipes, "private void DisplayRecipeDetail(RecipeType recipe, BlueprintDetail blueprint)")
            .Should().Contain("if (!Craft.TryGetRecipe(recipe, out var detail))");

        // Every crafting minigame window refuses an unregistered recipe or blueprint before it reads the recipe.
        foreach (var window in new[] { "CircuitCraft", "FabricatorCraft", "Forge", "Kitchen", "Reaction" })
        {
            var initialize = Method(
                Read("SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", $"{window}ViewModel.cs"),
                "protected override void Initialize(CraftPayload initialPayload)");
            var guard = initialize.IndexOf("if (RefuseUnavailableRecipe(_recipe, _blueprintItem))", StringComparison.Ordinal);
            guard.Should().BeGreaterThan(-1, window);
            var lookup = initialize.IndexOf("Craft.GetRecipe(", StringComparison.Ordinal);
            if (lookup >= 0)
                guard.Should().BeLessThan(lookup, window);
        }

        Method(Read("SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "CraftMinigameViewModel.cs"),
                "protected bool RefuseUnavailableRecipe(RecipeType recipe, uint blueprintItem)")
            .Should().Contain("Craft.GetUnavailableRecipeProblem(recipe, blueprintItem)").And.Contain("Gui.CloseWindow(");

        // The Research window refuses a new job for an unregistered recipe or blueprint before building its details.
        var research = Method(Read("SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "ResearchViewModel.cs"),
            "protected override void Initialize(ResearchPayload initialPayload)");
        research.IndexOf("Craft.GetUnavailableRecipeProblem(_recipeType, _blueprintItem)", StringComparison.Ordinal)
            .Should().BeLessThan(research.IndexOf("BuildResearchJobDetails(", StringComparison.Ordinal));

        // Shared helpers answer for an unregistered recipe instead of throwing.
        var craft = Read("SWLOR.Game.Server", "Service", "Craft.cs");
        Method(craft, "public static bool CanPlayerCraftRecipe(uint player, RecipeType recipeType)").Should().Contain("TryGetRecipe(recipeType, out var recipe)");
        Method(craft, "public static bool CanPlayerResearchRecipe(uint player, RecipeType recipeType)").Should().Contain("TryGetRecipe(recipeType, out var recipe)");
        Method(craft, "public static string GetRequirementProblem(uint player, RecipeType recipeType)").Should().Contain("UnavailableRecipeRules.RecipeMessage");
        Method(craft, "public static (GuiBindingList<string>, GuiBindingList<GuiColor>) BuildRecipeDetail(uint player, RecipeType recipe, BlueprintDetail blueprint)")
            .Should().Contain("if (!TryGetRecipe(recipe, out var detail))");
        Method(craft, "private static int CalculateResearchCost(RecipeType recipe, int blueprintLevel, int baseConstant, float reductionBonus)")
            .Should().Contain("if (!TryGetRecipe(recipe, out var recipeDetail))");

        // Quick craft and the craft session's blueprint check.
        var quick = Read("SWLOR.Game.Server", "Service", "CraftService", "Minigame", "QuickCraftService.cs");
        Method(quick, "public static QuickCraftEligibility Evaluate(uint player, RecipeType recipeType)")
            .Should().Contain("if (!Craft.TryGetRecipe(recipeType, out var recipe))");
        // ResolveBatchSize is expression-bodied, so its guard is matched in the file.
        quick.Should().Contain("? QuickCraftRules.ResolveBatchSize(requested, recipe, resref => NwnQuickCraftWorld.CountComponent(player, resref))");
        Method(Read("SWLOR.Game.Server", "Service", "CraftService", "Minigame", "NwnCraftSessionWorld.cs"),
                "public string ValidateBlueprint(uint player, uint blueprintItem, RecipeType recipe)")
            .Should().Contain("UnavailableRecipeRules.BlueprintMessage");

        // Research XP: an unregistered recipe has no base XP, so nothing is paid or marked.
        // BaseXp is expression-bodied, so its guard is matched in the file.
        Read("SWLOR.Game.Server", "Service", "CraftService", "Research", "ResearchExperimentService.cs")
            .Should().Contain("public static int? BaseXp(uint player, ResearchJob job) =>")
            .And.Contain("Craft.TryGetRecipe(job.Recipe, out var recipe)");

        // The blueprint item is never written by any of these refusals.
        validate.Should().NotContain("SetLocal").And.NotContain("SetBlueprintDetails");
    }
}
