namespace SWLOR.Game.Server.Domain.Character
{
    public class PerkRequirementBeastLevel: IPerkRequirement
    {
        public int RequiredLevel { get; }

        public PerkRequirementBeastLevel(int requiredLevel)
        {
            RequiredLevel = requiredLevel;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.BeastLevel;
    }
}
