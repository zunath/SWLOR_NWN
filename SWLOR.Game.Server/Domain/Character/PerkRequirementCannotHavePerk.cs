using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Character
{
    public class PerkRequirementCannotHavePerk: IPerkRequirement
    {
        public PerkType CannotHavePerkType { get; }

        public PerkRequirementCannotHavePerk(PerkType cannotHavePerkType)
        {
            CannotHavePerkType = cannotHavePerkType;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.CannotHavePerk;
    }
}
