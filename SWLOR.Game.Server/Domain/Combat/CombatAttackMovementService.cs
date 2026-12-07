using System.Collections.Generic;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Extension;
using static SWLOR.Game.Server.Native.OnAIActionAttackObject;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The movement of the attack action, moved from <c>NativeSinks/OnAIActionAttackObjectSink</c> (the move toward the target and
    /// the queueing of it) and <c>Native/OnAIActionAttackObject</c> (the two per-creature tables, the blocked-line movement plan,
    /// the ranged arc reposition, the engine's desired attack range and the combat leash cancel), as
    /// Readmes/MaintainabilityRefactorNativeHooks.md plans. The bodies are the originals: the leash and the attack timing they
    /// reached statically are injected, and the two tables, which were static fields of the hook class, are this instance's own, so
    /// each build has tables of its own as each build's assembly had its own statics.
    /// </summary>
    public unsafe class CombatAttackMovementService : ICombatAttackMovementService
    {
        private readonly Dictionary<uint, DateTime> _creatureAttackDelays = new();
        private readonly Dictionary<uint, float> _rangedRepositionDirections = new();
        private readonly Dictionary<uint, uint> _originAttackPositionTargets = new();

        private readonly ICombatLeash _leash;
        private readonly ICombatAttackTimingService _attackTiming;

        public CombatAttackMovementService(ICombatLeash leash, ICombatAttackTimingService attackTiming)
        {
            _leash = leash;
            _attackTiming = attackTiming;
        }

        /// <summary>When each creature's last attack resolved; an entry is the start of its swing delay.</summary>
        public Dictionary<uint, DateTime> CreatureAttackDelays => _creatureAttackDelays;

        /// <summary>The side a ranged attacker circles to when its line is blocked, by creature.</summary>
        public Dictionary<uint, float> RangedRepositionDirections => _rangedRepositionDirections;

        /// <summary>The target each attacker that recorded exactly (0, 0, 0) was closing on, by creature.</summary>
        public Dictionary<uint, uint> OriginAttackPositionTargets => _originAttackPositionTargets;

        public int MoveTowardAttackTarget(CNWSCreature pCreature, CNWSObjectActionNode pNode,
            CGameObject pGameObject, CNWSObject pTarget, CNWSArea pTargetArea, uint oidAttackTarget, Vector vTargetPosition,
            float fDesiredAttackRange, float fMaxAttackRange, int bClearLineOfAttack, bool bOutsideAttackRange,
            bool usesRangedWeapon)
        {
            if (pCreature.m_bPassiveAttackBehaviour == 1)
            {
                var newTarget = pCreature.GetNewCombatTarget(oidAttackTarget);
                oidAttackTarget = OBJECT_INVALID;

                if (newTarget != null)
                {
                    oidAttackTarget = newTarget.m_idSelf;
                    pCreature.m_bPassiveAttackBehaviour = 1;
                }

                pCreature.ChangeAttackTarget(pNode, oidAttackTarget);
                return (oidAttackTarget != OBJECT_INVALID ? ACTION_IN_PROGRESS : ACTION_FAILED);
            }

            uint oidArea;
            if (pTargetArea != null)
            {
                oidArea = pTargetArea.m_idSelf;
            }
            else
            {
                if (pTarget.AsNWSCreature() != null && pCreature.m_oidEncounter == OBJECT_INVALID)
                {
                    oidArea = pTarget.AsNWSCreature().m_oidDesiredArea;
                    vTargetPosition = pTarget.AsNWSCreature().m_vDesiredAreaLocation;
                }
                else
                {
                    var newTarget = pCreature.GetNewCombatTarget(oidAttackTarget);
                    oidAttackTarget = OBJECT_INVALID;

                    if (newTarget != null)
                    {
                        oidAttackTarget = newTarget.m_idSelf;
                        pCreature.m_bPassiveAttackBehaviour = 1;
                    }

                    pCreature.ChangeAttackTarget(pNode, oidAttackTarget);
                    return (oidAttackTarget != OBJECT_INVALID ? ACTION_IN_PROGRESS : ACTION_FAILED);
                }
            }

            var vLastAttackPosition = pCreature.m_vLastAttackPosition;
            if (HasRecordedAttackPosition(
                    pCreature.m_idSelf,
                    oidAttackTarget,
                    vLastAttackPosition.x,
                    vLastAttackPosition.y,
                    vLastAttackPosition.z) &&
                vLastAttackPosition.HasSameCoordinates(pCreature.m_vPosition))
            {
                if (pCreature.m_bPlayerCharacter == 1)
                {
                    pCreature.SendFeedbackMessage(FEEDBACK_ACTION_CANT_REACH_TARGET);
                }

                CNWSCreature newTarget = null;

                if (!usesRangedWeapon)
                {
                    newTarget = pCreature.GetNewCombatTarget(oidAttackTarget);
                }
                else
                {
                    AlternateRangedRepositionDirection(pCreature.m_idSelf);
                }

                var bUpdateTarget = false;
                if (newTarget != null)
                {
                    oidAttackTarget = newTarget.m_idSelf;
                    pCreature.m_bPassiveAttackBehaviour = 1;
                    bUpdateTarget = true;
                }
                else if (pCreature.m_bPlayerCharacter == 1)
                {
                    oidAttackTarget = OBJECT_INVALID;
                    bUpdateTarget = true;
                }

                if (bUpdateTarget)
                {
                    pCreature.ChangeAttackTarget(pNode, oidAttackTarget);
                    return (oidAttackTarget != OBJECT_INVALID ? ACTION_IN_PROGRESS : ACTION_FAILED);
                }
            }
            else
            {
                var vPosition = pCreature.m_vPosition;
                pCreature.m_vLastAttackPosition = vPosition;
                TrackOriginAttackPosition(
                    pCreature.m_idSelf,
                    oidAttackTarget,
                    vPosition.x,
                    vPosition.y,
                    vPosition.z);
            }

            return QueueMoveToAttackTarget(pCreature, pNode, pGameObject, pTarget, oidAttackTarget, oidArea,
                vTargetPosition, fDesiredAttackRange, fMaxAttackRange, bClearLineOfAttack, bOutsideAttackRange,
                usesRangedWeapon);
        }

        private int QueueMoveToAttackTarget(CNWSCreature pCreature, CNWSObjectActionNode pNode,
            CGameObject pGameObject, CNWSObject pTarget, uint oidAttackTarget, uint oidArea, Vector vTargetPosition,
            float fDesiredAttackRange, float fMaxAttackRange, int bClearLineOfAttack, bool bOutsideAttackRange,
            bool usesRangedWeapon)
        {
            var fMoveToTargetRange = fDesiredAttackRange;
            var fMoveToTargetMaxRange = fMaxAttackRange;
            var fPathMoveRange = fMoveToTargetRange;
            var vMoveTargetPosition = vTargetPosition;
            var bTrackAttackTargetWhileMoving = true;

            if (bClearLineOfAttack == 0)
            {
                float fPersonalSpaceRange;
                if (pTarget.AsNWSCreature() != null)
                {
                    fPersonalSpaceRange = pCreature.m_pcPathfindInformation.m_fCreaturePersonalSpace;
                    fPersonalSpaceRange += pTarget.AsNWSCreature().m_pcPathfindInformation.m_fCreaturePersonalSpace;
                }
                else
                {
                    fPersonalSpaceRange = pCreature.m_pcPathfindInformation.m_fPersonalSpace;
                }

                var movementPlan = CreateBlockedLineMovementPlan(
                    pCreature.m_vPosition.x,
                    pCreature.m_vPosition.y,
                    pCreature.m_vPosition.z,
                    vTargetPosition.x,
                    vTargetPosition.y,
                    vTargetPosition.z,
                    pCreature.m_idSelf,
                    fDesiredAttackRange,
                    fPersonalSpaceRange,
                    bOutsideAttackRange,
                    usesRangedWeapon);
                fMoveToTargetRange = movementPlan.AttackCheckRange;
                fPathMoveRange = movementPlan.PathCompletionRange;
                vMoveTargetPosition = new Vector(
                    movementPlan.DestinationX,
                    movementPlan.DestinationY,
                    movementPlan.DestinationZ);
                bTrackAttackTargetWhileMoving = movementPlan.TrackAttackTarget;

                pCreature.m_pcPathfindInformation.m_bUsePlotGridPath = 1;
            }

            var bRunToTarget = true;
            var bLineOfSightRequired = true;

            void* pOidAttackTarget = &oidAttackTarget;
            pCreature.AddActionToFront(
                CSERVERAIMASTER_AIACTION_ATTACKOBJECT,
                pNode.m_nGroupActionId,
                CNWSOBJECTACTION_PARAMETER_OBJECT,
                pOidAttackTarget);

            pCreature.AddActionToFront(
                CSERVERAIMASTER_AIACTION_CHECKMOVETOOBJECTRADIUS,
                pNode.m_nGroupActionId,
                CNWSOBJECTACTION_PARAMETER_OBJECT, pOidAttackTarget,
                CNWSOBJECTACTION_PARAMETER_INTEGER, &bRunToTarget,
                CNWSOBJECTACTION_PARAMETER_FLOAT, &fMoveToTargetRange,
                CNWSOBJECTACTION_PARAMETER_FLOAT, &fMoveToTargetMaxRange,
                CNWSOBJECTACTION_PARAMETER_INTEGER, &bLineOfSightRequired);

            pCreature.AddActionToFront(
                CSERVERAIMASTER_AIACTION_CHANGEFACINGOBJECT,
                pNode.m_nGroupActionId,
                CNWSOBJECTACTION_PARAMETER_OBJECT, pOidAttackTarget);


            if (pGameObject.AsNWSDoor() != null)
            {
                pCreature.AddMoveToPointActionToFront(
                    pNode.m_nGroupActionId,
                    vMoveTargetPosition,
                    oidArea,
                    OBJECT_INVALID,
                    bRunToTarget ? 1 : 0,
                    fPathMoveRange);
            }
            else
            {
                pCreature.AddMoveToPointActionToFront(
                    pNode.m_nGroupActionId,
                    vMoveTargetPosition,
                    oidArea,
                    bTrackAttackTargetWhileMoving ? oidAttackTarget : OBJECT_INVALID,
                    bRunToTarget ? 1 : 0,
                    fPathMoveRange);
            }


            return ACTION_COMPLETE;
        }

        internal BlockedLineMovementPlan CreateBlockedLineMovementPlan(
            float attackerX,
            float attackerY,
            float attackerZ,
            float targetX,
            float targetY,
            float targetZ,
            uint attackerId,
            float desiredAttackRange,
            float personalSpaceRange,
            bool isOutsideAttackRange,
            bool hasRangedWeapon)
        {
            if (isOutsideAttackRange)
            {
                return new BlockedLineMovementPlan(
                    targetX,
                    targetY,
                    targetZ,
                    desiredAttackRange,
                    desiredAttackRange,
                    true);
            }

            if (!hasRangedWeapon)
            {
                return new BlockedLineMovementPlan(
                    targetX,
                    targetY,
                    targetZ,
                    personalSpaceRange,
                    personalSpaceRange,
                    true);
            }

            var destination = GetRangedLineRepositionDestination(
                attackerX,
                attackerY,
                attackerZ,
                targetX,
                targetY,
                attackerId,
                desiredAttackRange);
            return new BlockedLineMovementPlan(
                destination.X,
                destination.Y,
                destination.Z,
                RANGED_LINE_REPOSITION_COMPLETION_RANGE,
                desiredAttackRange,
                false);
        }

        internal RepositionDestination GetRangedLineRepositionDestination(
            float attackerX,
            float attackerY,
            float attackerZ,
            float targetX,
            float targetY,
            uint attackerId,
            float desiredAttackRange)
        {
            var x = attackerX - targetX;
            var y = attackerY - targetY;
            var radius = MathF.Sqrt(x * x + y * y);
            var direction = GetRangedRepositionDirection(attackerId);
            var maximumArcStep =
                2f * radius * MathF.Sin(RANGED_LINE_REPOSITION_MAX_ANGLE / 2f);

            if (radius <= CNW_PATHFIND_TOLERANCE ||
                maximumArcStep <= RANGED_LINE_REPOSITION_COMPLETION_RANGE)
            {
                return new RepositionDestination(
                    targetX,
                    targetY + direction * desiredAttackRange,
                    attackerZ);
            }

            var angle = MathF.Min(
                RANGED_LINE_REPOSITION_MAX_ANGLE,
                RANGED_LINE_REPOSITION_ARC_LENGTH / radius);
            var cosine = MathF.Cos(angle);
            var sine = MathF.Sin(angle) * direction;

            return new RepositionDestination(
                targetX + x * cosine - y * sine,
                targetY + x * sine + y * cosine,
                attackerZ);
        }

        internal float GetRangedRepositionDirection(uint attackerId)
        {
            return _rangedRepositionDirections.TryGetValue(attackerId, out var direction)
                ? direction
                : (attackerId & 1) == 0
                    ? 1f
                    : -1f;
        }

        internal void AlternateRangedRepositionDirection(uint attackerId)
        {
            _rangedRepositionDirections[attackerId] = -GetRangedRepositionDirection(attackerId);
        }

        internal static float ResolveEngineDesiredAttackRange(
            float desiredAttackRange,
            float maxAttackRange,
            bool usesRangedWeapon)
        {
            if (!usesRangedWeapon ||
                !float.IsNaN(desiredAttackRange) &&
                !float.IsInfinity(desiredAttackRange) &&
                desiredAttackRange > CombatRules.MeleeWeaponEngagementRange)
            {
                return desiredAttackRange;
            }

            if (float.IsNaN(maxAttackRange) ||
                float.IsInfinity(maxAttackRange) ||
                maxAttackRange <= CombatRules.MeleeWeaponEngagementRange)
            {
                return CombatRules.RangedWeaponEngagementRange;
            }

            var maximumUsableRange = maxAttackRange - CNW_PATHFIND_TOLERANCE;
            return Math.Min(CombatRules.RangedWeaponEngagementRange, maximumUsableRange);
        }

        public bool TryCancelAttackForCombatLeash(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint target)
        {
            if (!_leash.TryStartCombatLeashEvade(pCreature.m_idSelf, target))
                return false;

            _creatureAttackDelays.Remove(pCreature.m_idSelf);
            _rangedRepositionDirections.Remove(pCreature.m_idSelf);
            _originAttackPositionTargets.Remove(pCreature.m_idSelf);
            _attackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
            pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
            return true;
        }

        private static bool IsOrigin(float x, float y, float z)
        {
            return x == 0f && y == 0f && z == 0f;
        }

        private bool HasRecordedAttackPosition(uint attackerId, uint target, float lastX, float lastY, float lastZ)
        {
            if (!IsOrigin(lastX, lastY, lastZ))
                return true;

            return _originAttackPositionTargets.TryGetValue(attackerId, out var recordedTarget) &&
                   recordedTarget == target;
        }

        private void TrackOriginAttackPosition(uint attackerId, uint target, float x, float y, float z)
        {
            if (IsOrigin(x, y, z))
                _originAttackPositionTargets[attackerId] = target;
            else
                _originAttackPositionTargets.Remove(attackerId);
        }
    }
}
