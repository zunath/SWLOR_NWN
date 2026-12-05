namespace SWLOR.Game.Server.Domain.Companions
{
    public class MutationRequirementMinimumChance: IMutationRequirement
    {
        public int MinimumChanceRequired { get; }

        public MutationRequirementMinimumChance(int minimumChanceRequired)
        {
            MinimumChanceRequired = minimumChanceRequired;
        }
    }
}
