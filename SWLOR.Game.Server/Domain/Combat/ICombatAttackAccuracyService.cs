using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The attacker's side of the native attack roll: the attacker's accuracy and the circumstance, range and combat mode
    /// modifiers. Moved from <c>Native/AttackRollAccuracy</c>; <see cref="ICombatCreatureAttackRollService"/> rolls against them.
    /// </summary>
    public interface ICombatAttackAccuracyService
    {
        /// <summary>The attacker's accuracy for this roll, before the circumstance, range and combat mode modifiers.</summary>
        int GetAttackerAccuracy(CNWSCreature attacker, CNWSCreature defender, CNWSObject targetObject,
            CNWSItem weapon, AbilityDetail queuedAbility, SkillType abilitySkillType, int techniqueAccuracy,
            RangedWeaponAttackContext.Roll shot);

        /// <summary>The circumstance bonus, the ranged distance modifier and the Power Attack penalty of this roll.</summary>
        int GetAccuracyModifiers(uint attackType, CNWSCreature attacker, CNWSCreature defender, CNWSItem weapon);
    }
}
