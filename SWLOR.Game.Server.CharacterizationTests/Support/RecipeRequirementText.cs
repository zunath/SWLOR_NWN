using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.CharacterizationTests.Support;

/// <summary>
/// The text a recipe requirement shows the player. The crafting service writes it and reads no service for it, so it is built
/// with none. Master's requirements carry their own text, so the parity run swaps in the master version of this file
/// (tools/Refactor/MasterOverlay, see MasterCopy.ps1).
/// </summary>
internal static class RecipeRequirementText
{
    private static readonly CraftService Craft = new(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);

    public static string Of(IRecipeRequirement requirement) => Craft.GetRecipeRequirementText(requirement);
}
