namespace SWLOR.Game.Server.Service.CraftService;

/// <summary>
/// A recipe id saved in player data (a blueprint item's <c>BLUEPRINT_RECIPE_ID</c>, a craft session left at logout) that the running
/// build does not register, as after a rollback that kept the database. Nothing crafts or researches it and nothing throws; the blueprint
/// item and its locals stay as they are, so a build that registers the recipe again uses it as normal.
/// </summary>
public static class UnavailableRecipeRules
{
    public const string RecipeMessage = "This recipe is not available on this server version.";
    public const string BlueprintMessage = "This blueprint's recipe is not available on this server version.";

    /// <summary>True for a recipe id that is set (not <see cref="RecipeType.Invalid"/>) and that the build does not register.</summary>
    public static bool IsUnavailable(RecipeType recipe, Func<RecipeType, bool> isRecipeDefined) =>
        recipe != RecipeType.Invalid && !isRecipeDefined(recipe);

    /// <summary>
    /// Why a craft or research of <paramref name="recipe"/>, with a blueprint for <paramref name="blueprintRecipe"/> (Invalid when there is
    /// none), cannot start on this build, or an empty string when both are registered. The blueprint is named first, since it is what the
    /// player holds.
    /// </summary>
    public static string GetProblem(RecipeType recipe, RecipeType blueprintRecipe, Func<RecipeType, bool> isRecipeDefined)
    {
        if (IsUnavailable(blueprintRecipe, isRecipeDefined))
            return BlueprintMessage;

        if (IsUnavailable(recipe, isRecipeDefined))
            return RecipeMessage;

        return string.Empty;
    }
}
