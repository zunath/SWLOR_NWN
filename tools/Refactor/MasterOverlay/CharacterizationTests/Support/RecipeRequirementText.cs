using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.CharacterizationTests.Support;

/// <summary>
/// Master version of the branch's RecipeRequirementText (see MasterCopy.ps1, "master overlay"): master's recipe requirements
/// carry their own text.
/// </summary>
internal static class RecipeRequirementText
{
    public static string Of(IRecipeRequirement requirement) => requirement.RequirementText;
}
