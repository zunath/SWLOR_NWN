using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The result of a native weapon roll that hit: a queued weapon ability's regular hit, or the critical roll with its rate,
    /// the defender's downgrade and critical-hit immunity. Moved from <c>Native/AttackRollCritical.ResolveHitResult</c>.
    /// </summary>
    public interface ICombatAttackCriticalService
    {
        /// <summary>Sets the attack result of a landed weapon roll: a regular hit, or a critical hit when the critical roll beats the immunity and downgrade.</summary>
        void ResolveHitResult(CNWSCreature attacker, CNWSCreature defender,
            CNWSCreatureStats attackerStats, CNWSCombatAttackData pAttackData, CNWSItem weapon,
            SkillType weaponSkillType, int autoAttackCycleCriticalRate);
    }
}
