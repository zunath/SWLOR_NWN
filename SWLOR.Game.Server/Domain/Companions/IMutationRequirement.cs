namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// One requirement of a mutation recipe. The rule keeps its values; the checks are
    /// <see cref="IBeastIncubationService.CheckRequirements"/> (against a specific incubation job) and
    /// <see cref="BeastIncubationService.GetRequirementDescription"/> (in the abstract, for the incubation field notes).
    /// </summary>
    public interface IMutationRequirement
    {
    }
}
