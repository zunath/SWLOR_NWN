using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What the result of a native weapon roll settles: the hit and miss branch, then Embattled, the engine's defensive
    /// effects, the Force conversion stance's upkeep, the opening attack modifiers, the queued weapon ability or the attempt
    /// notification, and the combat recording. Moved from <c>Native/AttackRollSettlement</c> and the result branch of
    /// <c>ResolveAttackRoll.ResolveCreatureTargetRoll</c>.
    /// </summary>
    public interface ICombatAttackSettlementService
    {
        /// <summary>Sets the attack result and the attack's side effects from the hit decision: the critical roll for a hit, the avoided-attack tracking and the miss or deflection result otherwise.</summary>
        void ApplyRollResult(CNWSCreature attacker, CNWSCreature defender, CNWSCreatureStats attackerStats,
            CNWSCombatAttackData pAttackData, CNWSItem weapon, SkillType weaponSkillType,
            int autoAttackCycleCriticalRate, bool isHit, bool accuracyEvasionMiss, bool deflected);

        /// <summary>Settles the final result of the roll: Embattled, the defensive effects, the stance, the queued ability or the attempt notification, and the recording.</summary>
        void SettleAttackRoll(CNWSCreature attacker, CNWSCreature defender, CNWSObject targetObject,
            CNWSCombatAttackData pAttackData, CNWSCombatRound pCombatRound, CNWSItem weapon, SkillType weaponSkillType,
            SkillType abilitySkillType, AbilityDetail queuedAbility, RangedWeaponAttackContext.Roll shot, bool isHit,
            int hitRate, int autoAttackCycleCriticalRate);
    }
}
