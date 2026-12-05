using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.Domain.Character
{
    public class PerkRequirementBeastRole: IPerkRequirement
    {
        public BeastRoleType RequiredRole { get; }

        public PerkRequirementBeastRole(BeastRoleType requiredRole)
        {
            RequiredRole = requiredRole;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.BeastRole;
    }
}
