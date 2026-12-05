using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Character
{
    public class PerkRequirementMustHavePerk: IPerkRequirement
    {
        public PerkType MustHavePerkType { get; }
        public int MustHavePerkLevel { get; }

        public PerkRequirementMustHavePerk(PerkType mustHavePerkType, int mustHavePerkLevel = 1)
        {
            MustHavePerkType = mustHavePerkType;
            MustHavePerkLevel = mustHavePerkLevel;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.MustHavePerk;
    }
}
