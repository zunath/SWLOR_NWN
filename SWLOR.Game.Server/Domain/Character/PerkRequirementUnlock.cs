using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Character
{
    public class PerkRequirementUnlock: IPerkRequirement
    {
        public PerkType PerkType { get; }

        public PerkRequirementUnlock(PerkType perkType)
        {
            PerkType = perkType;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.Unlock;
    }
}
