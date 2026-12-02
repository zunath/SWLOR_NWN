using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The roll of a native weapon attack against a creature: the accuracy, the evasion, the hit rate, the deflection and the
    /// settlement of the result. Moved from <c>Native/ResolveAttackRoll.ResolveCreatureTargetRoll</c>;
    /// <see cref="ICombatAttackRollService"/> calls it once the weapon, the skill and the shot are known.
    /// </summary>
    public unsafe interface ICombatCreatureAttackRollService
    {
        /// <summary>Rolls the attack against the creature at <paramref name="pTarget"/> and writes the result to the attack data.</summary>
        void ResolveCreatureTargetRoll(void* pTarget, CNWSCreature attacker, CNWSObject targetObject,
            CNWSCreatureStats attackerStats, CNWSCombatRound pCombatRound, CNWSCombatAttackData pAttackData,
            CNWSItem weapon, SkillType weaponSkillType, SkillType abilitySkillType, AbilityDetail queuedAbility,
            int techniqueAccuracy, RangedWeaponAttackContext.Roll shot);
    }
}
