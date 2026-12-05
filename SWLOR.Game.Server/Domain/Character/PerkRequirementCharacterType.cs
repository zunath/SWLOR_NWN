using SWLOR.Game.Server.Enumeration;

namespace SWLOR.Game.Server.Domain.Character
{
    public class PerkRequirementCharacterType: IPerkRequirement
    {
        public CharacterType RequiredCharacterType { get; }

        public PerkRequirementCharacterType(CharacterType type)
        {
            RequiredCharacterType = type;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.CharacterType;
    }
}
