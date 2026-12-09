using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Captures a weapon's shot values when a weapon action starts, a part of <c>Combat</c>: the paired ranged cycle and the Twin
    /// Pistol ability take it. Static callers reach the container's instance through <c>GameServices.CombatShotProfile</c>.
    /// </summary>
    public interface ICombatShotProfileService
    {
        /// <summary>
        /// The weapon's damage, damage type, accuracy, damage ability and item property fingerprint now, for a shot of
        /// <paramref name="skill"/>; <paramref name="damageAbilityOverride"/> replaces the weapon's own damage ability.
        /// </summary>
        WeaponShotProfile Capture(uint actor, uint weapon, SkillType skill, AbilityType damageAbilityOverride = AbilityType.Invalid);
    }
}
