namespace SWLOR.Game.Server.Domain.Crafting
{
    /// <summary>
    /// A requirement of a recipe. The rule keeps its values; the checks (met or not, the requirement text) are
    /// <see cref="ICraftService.CheckRecipeRequirement"/> and <see cref="ICraftService.GetRecipeRequirementText"/>.
    /// </summary>
    public interface IRecipeRequirement
    {
    }
}
