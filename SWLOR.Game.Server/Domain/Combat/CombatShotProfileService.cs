using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Captures a weapon's shot values when a weapon action starts, a part of <c>Combat</c>. The factory that used to be the static
    /// <c>WeaponShotProfile.Capture</c> is moved here unchanged; the record stays data.
    /// </summary>
    public class CombatShotProfileService : ICombatShotProfileService
    {
        private readonly ICombatQueriesService _combatQueries;
        private readonly ICombatRatingService _combatRating;
        private readonly IWeaponDamageService _weaponDamage;

        public CombatShotProfileService(
            ICombatQueriesService combatQueries,
            ICombatRatingService combatRating,
            IWeaponDamageService weaponDamage)
        {
            _combatQueries = combatQueries;
            _combatRating = combatRating;
            _weaponDamage = weaponDamage;
        }

        public WeaponShotProfile Capture(uint actor, uint weapon, SkillType skill,
            AbilityType damageAbilityOverride = AbilityType.Invalid)
        {
            var ability = damageAbilityOverride == AbilityType.Invalid
                ? _combatQueries.GetWeaponDamageAbilityType(actor, GetBaseItemType(weapon)) : damageAbilityOverride;
            for (var property = GetFirstItemProperty(weapon); GetIsItemPropertyValid(property);
                 property = GetNextItemProperty(weapon))
                if (GetItemPropertyType(property) == ItemPropertyType.DamageStat)
                    ability = (AbilityType)GetItemPropertySubType(property);
            var accuracy = _combatRating.GetAccuracy(actor, weapon, AbilityType.Agility, skill);
            var powerAttackPenalty = GetActionMode(actor, ActionMode.PowerAttack) ? 5 :
                GetActionMode(actor, ActionMode.ImprovedPowerAttack) ? 10 : 0;
            return new WeaponShotProfile(weapon, skill, _weaponDamage.GetEffectiveDMG(actor, weapon),
                WeaponDamageService.GetDamageType(weapon), accuracy, accuracy + powerAttackPenalty, ability, WeaponShotProfile.Fingerprint(weapon));
        }
    }
}
