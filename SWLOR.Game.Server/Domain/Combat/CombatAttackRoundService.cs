using NWN.Native.API;
using SWLOR.Game.Server.Core;
using static SWLOR.Game.Server.Native.OnAIActionAttackObject;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The combat round of the attack action, moved from <c>NativeSinks/OnAIActionAttackObjectSink</c>: the unpaused round, the
    /// pending combat round action and the pending attack, as Readmes/MaintainabilityRefactorNativeHooks.md plans. The bodies are
    /// the originals: the delay and reposition tables, the leash cancel, the attack timing and the swing they reached are the
    /// parts they are given.
    /// </summary>
    public unsafe class CombatAttackRoundService : ICombatAttackRoundService
    {
        private readonly ICombatAttackMovementService _movement;
        private readonly ICombatAttackTimingService _attackTiming;
        private readonly ICombatAttackSwingService _swing;

        public CombatAttackRoundService(
            ICombatAttackMovementService movement,
            ICombatAttackTimingService attackTiming,
            ICombatAttackSwingService swing)
        {
            _movement = movement;
            _attackTiming = attackTiming;
            _swing = swing;
        }

        public int ProcessUnpausedCombatRound(CNWSCreature pCreature, CNWSObjectActionNode pNode,
            uint oidAttackTarget, bool bTargetActive, in AttackSwing swing)
        {
            if (pCreature.m_pcCombatRound.GetActionPending() == 1)
            {
                var pPendingAction = pCreature.m_pcCombatRound.GetAction();

                if (pPendingAction != null)
                {
                    var pendingResult = ProcessPendingAction(pCreature, pNode, pPendingAction, oidAttackTarget,
                        ref bTargetActive, in swing);
                    if (pendingResult != ContinueAttackAction)
                    {
                        return pendingResult;
                    }

                    pPendingAction.Dispose();
                    pPendingAction = null;
                }
            }
            else if (bTargetActive)
            {
                // Build the next combat action only after the current attack has finished its damage phase.
                pCreature.m_pcCombatRound.RecomputeRound();
            }

            if (bTargetActive == false)
            {
                _movement.RangedRepositionDirections.Remove(pCreature.m_idSelf);
                var newTarget = pCreature.GetNewCombatTarget(oidAttackTarget);
                oidAttackTarget = OBJECT_INVALID;

                if (newTarget != null)
                {
                    oidAttackTarget = newTarget.m_idSelf;
                    pCreature.m_bPassiveAttackBehaviour = 1;
                }

                pCreature.ChangeAttackTarget(pNode, oidAttackTarget);

                return (oidAttackTarget != OBJECT_INVALID
                    ? ACTION_IN_PROGRESS
                    : ACTION_FAILED);
            }

            return ACTION_IN_PROGRESS;
        }

        private int ProcessPendingAction(CNWSCreature pCreature, CNWSObjectActionNode pNode,
            CNWSCombatRoundAction pPendingAction, uint oidAttackTarget, ref bool bTargetActive, in AttackSwing swing)
        {
            var nActionType = pPendingAction.m_nActionType;
            var oidTarget = pPendingAction.m_oidTarget;
            var nTimeAnimation = pPendingAction.m_nAnimationTime;

            if (!bTargetActive &&
                pCreature.m_pcCombatRound.m_oidNewAttackTarget == OBJECT_INVALID)
            {
                nActionType = CNWSCOMBATROUND_TYPE_INVALID;
            }

            switch (nActionType)
            {
                case CNWSCOMBATROUND_TYPE_ATTACK:
                    {
                        var attackResult = ResolvePendingAttack(pCreature, pNode, pPendingAction, nActionType, oidTarget,
                            oidAttackTarget, nTimeAnimation, ref bTargetActive, in swing);
                        if (attackResult != ContinueAttackAction)
                        {
                            return attackResult;
                        }
                    }
                    break;

                case CNWSCOMBATROUND_TYPE_PARRY:
                    {
                        var nWeaponAttackType = pCreature.m_pcCombatRound.GetWeaponAttackType();
                        if (nWeaponAttackType == WEAPON_ATTACK_TYPE_OFFHAND)
                        {
                            var nAttackValueToUse = pCreature.m_pcCombatRound.m_nOffHandAttacksTaken;

                            pCreature.m_pcCombatRound.m_nOffHandAttacksTaken = nAttackValueToUse + 1;
                        }

                        pCreature.m_pcCombatRound.SetCurrentAttack((byte)(pCreature.m_pcCombatRound.m_nCurrentAttack + 1));
                    }
                    break;

                case CNWSCOMBATROUND_TYPE_COMSTEP:
                case CNWSCOMBATROUND_TYPE_COMSTEPFB:
                    {
                        // Combat stepping disabled - just pause the round
                        pCreature.m_pcCombatRound.SetRoundPaused(1, pCreature.m_idSelf);
                        pCreature.m_pcCombatRound.SetPauseTimer(nTimeAnimation);
                    }
                    break;

                case CNWSCOMBATROUND_TYPE_REACTION:
                    {
                        pCreature.m_pcCombatRound.SetRoundPaused(1, pCreature.m_idSelf);
                        pCreature.m_pcCombatRound.SetPauseTimer(nTimeAnimation);
                    }
                    break;

                case CNWSCOMBATROUND_TYPE_EQUIP:
                    {
                        pCreature.m_pcCombatRound.SetRoundPaused(1, pCreature.m_idSelf);
                        pCreature.m_pcCombatRound.SetPauseTimer(nTimeAnimation);
                        if (pCreature.RunEquip(oidTarget, pPendingAction.m_nInventorySlot) == 1)
                        {
                            pCreature.m_pcCombatRound.RecomputeRound();
                            _movement.CreatureAttackDelays[pCreature.m_idSelf] = Clock.UtcNow;
                            _attackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
                        }
                    }
                    break;

                case CNWSCOMBATROUND_TYPE_UNEQUIP:
                    {
                        pCreature.m_pcCombatRound.SetRoundPaused(1, pCreature.m_idSelf);
                        pCreature.m_pcCombatRound.SetPauseTimer(nTimeAnimation);
                        if (pCreature.RunUnequip(oidTarget, pPendingAction.m_oidTargetRepository, pPendingAction.m_nRepositoryX, pPendingAction.m_nRepositoryY, 0) == 1)
                        {
                            pCreature.m_pcCombatRound.RecomputeRound();
                            _movement.CreatureAttackDelays[pCreature.m_idSelf] = Clock.UtcNow;
                            _attackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
                        }
                    }
                    break;

                default:
                    {
                        // Handle any other action types that might not be explicitly handled
                        // This should rarely be hit with the proper action types above
                    }
                    break;
            }

            return ContinueAttackAction;
        }

        private int ResolvePendingAttack(CNWSCreature pCreature, CNWSObjectActionNode pNode,
            CNWSCombatRoundAction pPendingAction, byte nActionType, uint oidTarget, uint oidAttackTarget,
            int nTimeAnimation, ref bool bTargetActive, in AttackSwing swing)
        {
            var nAnimation = pPendingAction.m_nAnimation;
            var bOverrideAction = false;

            // Our current target is dead or not active, meaning we should not process the action
            // Since attacking a dead body would be kind of silly...
            if (!bTargetActive &&
                pCreature.m_pcCombatRound.m_oidNewAttackTarget == OBJECT_INVALID)
            {
                nActionType = CNWSCOMBATROUND_TYPE_INVALID;
                bOverrideAction = true;
            }

            if (!bOverrideAction)
            {
                pCreature.SetAnimation(nAnimation);

                if (oidAttackTarget != oidTarget)
                {
                    if (pPendingAction.m_bActionRetargettable == 1)
                    {
                        oidTarget = oidAttackTarget;
                    }
                    else
                    {
                        pCreature.m_oidAttemptedAttackTarget = oidTarget;
                    }
                }

                pCreature.m_pcCombatRound.SetRoundPaused(1, pCreature.m_idSelf);

                // Set pause timer for single attack
                pCreature.m_pcCombatRound.SetPauseTimer(nTimeAnimation);

                // If the attack was switched somewhere in the combat code ie: Cleave
                // we grab the new target and stick with it
                if (pCreature.m_pcCombatRound.m_oidNewAttackTarget != OBJECT_INVALID)
                {
                    var oidNewTarget = pCreature.m_pcCombatRound.m_oidNewAttackTarget;
                    pCreature.m_bPassiveAttackBehaviour = 1;
                    pCreature.ChangeAttackTarget(pNode, oidNewTarget);
                    pCreature.m_pcCombatRound.m_oidNewAttackTarget = OBJECT_INVALID;
                    oidTarget = oidNewTarget;
                    bTargetActive = true;
                }

                // This is just in case we've changed targets in mid round... we want to be sure
                // that we're still locked on to the proper target
                if (_movement.TryCancelAttackForCombatLeash(pCreature, pNode, oidTarget))
                {
                    return ACTION_FAILED;
                }

                pCreature.SetLockOrientationToObject(oidTarget);

                // Process the attack (delay already checked at function start)
                var isParalyzed = _attackTiming.HandleParalyze(pCreature.m_idSelf);

                if (isParalyzed)
                {
                    Log.Write(LogGroup.Attack, $"Creature {pCreature.m_idSelf:X8} is paralyzed, recomputing round");
                    pCreature.m_pcCombatRound.RecomputeRound();
                }
                else
                {
                    _swing.ResolveSwing(pCreature, oidTarget, nTimeAnimation, in swing);
                    bTargetActive = true;

                    // Set the delay timestamp after the attack resolves
                    // This ensures the first attack is instant, subsequent attacks respect delay
                    _movement.CreatureAttackDelays[pCreature.m_idSelf] = Clock.UtcNow;
                }
            }

            return ContinueAttackAction;
        }
    }
}
