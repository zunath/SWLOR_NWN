using System.Collections.Generic;
using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The movement of the attack action: the move toward the target and the queueing of it, the blocked-line movement plan with
    /// the ranged arc reposition, the combat leash cancel and the two per-creature tables the attack action keeps. Moved from
    /// <c>NativeSinks/OnAIActionAttackObjectSink</c> and <c>Native/OnAIActionAttackObject</c>. The attack action sink and the
    /// combat round part reach it.
    /// </summary>
    public interface ICombatAttackMovementService
    {
        /// <summary>When each creature's last attack resolved; an entry is the start of its swing delay.</summary>
        Dictionary<uint, DateTime> CreatureAttackDelays { get; }

        /// <summary>The side a ranged attacker circles to when its line is blocked, by creature.</summary>
        Dictionary<uint, float> RangedRepositionDirections { get; }

        /// <summary>
        /// The engine marks "no recorded attack position" with the zero vector, which is also a valid position. Attackers that
        /// record exactly (0, 0, 0) are kept here with the target they were closing on, so the can't-reach check still sees
        /// their recorded position.
        /// </summary>
        Dictionary<uint, uint> OriginAttackPositionTargets { get; }

        /// <summary>Starts the combat leash evade when the creature was pulled too far from home, and ends the attack on its target.</summary>
        bool TryCancelAttackForCombatLeash(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint target);

        /// <summary>Picks a new target, gives up, or queues the movement the attacker needs to reach or see the target.</summary>
        int MoveTowardAttackTarget(CNWSCreature pCreature, CNWSObjectActionNode pNode, CGameObject pGameObject,
            CNWSObject pTarget, CNWSArea pTargetArea, uint oidAttackTarget, Vector vTargetPosition,
            float fDesiredAttackRange, float fMaxAttackRange, int bClearLineOfAttack, bool bOutsideAttackRange,
            bool usesRangedWeapon);
    }
}
