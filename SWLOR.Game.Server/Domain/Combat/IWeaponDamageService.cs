using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Resolves an item's conditional weapon rating before damage formula and proc bonuses. The constants, the damage type reads,
    /// the rating formula and the description are static on <see cref="WeaponDamageService"/>; static callers reach the
    /// container's instance of this interface through <c>GameServices.WeaponDamage</c>.
    /// </summary>
    public interface IWeaponDamageService
    {
        /// <summary>Players, and droids a player commands, receive the natural Single Weapon bonus; dungeon masters do not.</summary>
        bool ReceivesNaturalSingleWeaponBonus(uint creature);

        /// <summary>The natural Single Weapon percent the creature receives, or 0.</summary>
        int GetNaturalSingleWeaponPercent(uint creature);

        /// <summary>The natural Single Weapon percent and the creature's Single Weapon stat.</summary>
        int GetSingleWeaponPercent(uint creature);

        /// <summary>The weapon's DMG with the Single Weapon bonus when the creature wields it alone.</summary>
        int GetEffectiveDMG(uint creature, uint weapon, int? itemDamage = null);

        /// <summary>
        /// Weapon DMG an ability adds. Unarmed abilities strike with both fists, so a Power Glove pair counts its
        /// owned glove twice and two Katars count both Katars. Any other weapons add the main hand's DMG once.
        /// </summary>
        int GetAbilityDMG(uint creature, uint weapon, SkillType abilitySkill);
    }
}
