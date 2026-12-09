using SkillType = SWLOR.Game.Server.Domain.Foundation.SkillType;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The skill an equipped weapon attacks with: its base item's attack skill, or Twin Pistol for both items of an active pair.
    /// </summary>
    public interface ISkillWeaponService
    {
        /// <summary>Resolves equipped attack identity without rewriting a weapon's stored requirements.</summary>
        SkillType GetWeaponSkill(uint creature, uint weapon, SkillType? explicitOverride = null);
    }
}
