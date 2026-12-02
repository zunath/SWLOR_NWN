using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The defender's side of the native attack roll: the defender's evasion, the hit chance adjustments, and the deflection
    /// roll a weapon hit must pass. Moved from <c>Native/AttackRollDefense</c> and <c>AttackRollAccuracy.GetHitChanceModifier</c>;
    /// <see cref="ICombatCreatureAttackRollService"/> rolls against them.
    /// </summary>
    public interface ICombatAttackDefenseService
    {
        /// <summary>The defender's evasion for this roll, after the side attack's ignore.</summary>
        int GetDefenderEvasion(CNWSCreature attacker, CNWSCreature defender, SkillType abilitySkillType);

        /// <summary>The adjustment to the hit rate: the side attack, the long range ability, the sundered target, the queued ability and the suppression.</summary>
        int GetHitChanceModifier(CNWSCreature attacker, CNWSCreature defender,
            SkillType weaponSkillType, SkillType abilitySkillType, AbilityDetail queuedAbility);

        /// <summary>Rolls the deflection of a weapon hit; a deflection applies its effects and sends its message to each side.</summary>
        DeflectionSource CheckDeflection(
            bool isHit,
            uint attackType,
            SkillType weaponSkillType,
            CNWSCreature attacker,
            CNWSCreature defender);
    }
}
