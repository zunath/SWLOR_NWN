using System.Runtime.InteropServices;
using NWN.Native.API;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Native;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using static SWLOR.Game.Server.Composition.GameServices;
using static SWLOR.Game.Server.Native.OnAIActionAttackObject;
using static SWLOR.Game.Server.Domain.Combat.CombatAttackMovementService;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Replaces the engine's attack action: the creature's auto-attack decision, movement, reach and attack cycle.
/// <see cref="OnAIActionAttackObject"/> installs the hook and keeps the constants and the engine geometry this body reads;
/// the movement, the combat round and the swing are the Combat parts it is given. The engine function is never called.
/// </summary>
public sealed unsafe class OnAIActionAttackObjectSink : IOnAIActionAttackObjectSink
{

    private readonly ICombatOffHandCycleService _offHandCycle;
    private readonly ICombatAttackMovementService _movement;
    private readonly ICombatAttackRoundService _round;
    private readonly ICombatAttackSwingService _swing;

    public OnAIActionAttackObjectSink(
        ICombatOffHandCycleService offHandCycle,
        ICombatAttackMovementService movement,
        ICombatAttackRoundService round,
        ICombatAttackSwingService swing)
    {
        _offHandCycle = offHandCycle;
        _movement = movement;
        _round = round;
        _swing = swing;
    }

    public int AttackObject(void* creature, void* node)
    {
        return ServerManager.Executor.ExecuteInScriptContext(() =>
        {
            var pCreature = CNWSCreature.FromPointer(creature);
            if (UsePerkFeat.SuppressesAutoAttacks(pCreature.m_idSelf)) return ACTION_IN_PROGRESS;
            var pNode = CNWSObjectActionNode.FromPointer(node);
            var pArea = pCreature.GetArea();
            PairedRangedTraits.RecordTargetChange(pCreature.m_idSelf, (uint)pNode.m_pParameter[0]);
            PairedRangedTraits.Reconcile(pCreature.m_idSelf);
            OrdinaryAttackTraits.RecordTargetChange(pCreature.m_idSelf, (uint)pNode.m_pParameter[0]);
            OrdinaryAttackTraits.Reconcile(pCreature.m_idSelf);
            var attackSkillType = GameServices.CombatQueries.GetEquippedWeaponSkillType(pCreature.m_idSelf);
            var isPlayerCreature = pCreature.m_bPlayerCharacter == 1;
            var usesRangedWeapon = isPlayerCreature
                ? pCreature.GetRangeWeaponEquipped() == 1
                : CombatRules.IsRangedWeaponSkill(attackSkillType);

            // Clean up attack delay entry if creature no longer exists
            if (_movement.CreatureAttackDelays.ContainsKey(pCreature.m_idSelf) && !GetIsObjectValid(pCreature.m_idSelf))
            {
                _movement.CreatureAttackDelays.Remove(pCreature.m_idSelf);
                _movement.RangedRepositionDirections.Remove(pCreature.m_idSelf);
                GameServices.CombatAttackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
            }

            // This action was just run... reset
            // the combat round update time.
            // - BKH - May/21/02
            pCreature.m_nLastCombatRoundUpdate = 6000;

            if (pCreature.GetDead() == 1 ||
                pCreature.GetIsPCDying() == 1 ||
                !IsAIState(AISTATE_CREATURE_ABLE_TO_GO_HOSTILE, pCreature) ||
                !IsAIState(AISTATE_CREATURE_USE_HANDS, pCreature))
            {
                // Clean up attack delay entry when creature can no longer attack
                if (_movement.CreatureAttackDelays.ContainsKey(pCreature.m_idSelf))
                {
                    _movement.CreatureAttackDelays.Remove(pCreature.m_idSelf);
                }

                _movement.RangedRepositionDirections.Remove(pCreature.m_idSelf);

                GameServices.CombatAttackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);

                pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
                return ACTION_FAILED;
            }

            if (!WeaponAttackEligibility.IsAllowed(pCreature.m_idSelf,
                    GetItemInSlot(InventorySlot.RightHand, pCreature.m_idSelf), WeaponAttackPhase.Start))
            {
                _movement.CreatureAttackDelays.Remove(pCreature.m_idSelf);
                _movement.RangedRepositionDirections.Remove(pCreature.m_idSelf);
                GameServices.CombatAttackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
                _offHandCycle.CancelPendingHand(pCreature.m_idSelf);
                pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
                return ACTION_FAILED;
            }

            var equipmentError = TwinPistolEquipmentValidation.GetUnusableEquipmentError(pCreature.m_idSelf);
            if (!string.IsNullOrEmpty(equipmentError))
            {
                _offHandCycle.Cancel(pCreature.m_idSelf);
                GameServices.CombatAttackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
                pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
                SendMessageToPC(pCreature.m_idSelf, ColorToken.Red(equipmentError));
                return ACTION_FAILED;
            }

            var oidAttackTarget = (uint)pNode.m_pParameter[0];

            // You cannot attack yourself
            if (oidAttackTarget == pCreature.m_idSelf)
            {
                pCreature.SetAnimation(NWANIMBASE_ANIM_PAUSE);
                return ACTION_FAILED;
            }

            var pGameObject = (CGameObject)NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(oidAttackTarget);

            var bTargetActive = IsActiveAttackTarget(pCreature, pGameObject, oidAttackTarget);

            if (bTargetActive)
            {
                var approachResult = ApproachAttackTarget(pCreature, pNode, pArea, pGameObject, oidAttackTarget,
                    attackSkillType, isPlayerCreature, usesRangedWeapon);
                if (approachResult != ContinueAttackAction)
                {
                    return approachResult;
                }
            }

            return ResolveReadyAttack(pCreature, pNode, oidAttackTarget, bTargetActive, attackSkillType,
                usesRangedWeapon);
        });
    }

    private static bool IsActiveAttackTarget(CNWSCreature pCreature, CGameObject pGameObject, uint oidAttackTarget)
    {
        var bTargetActive = false;
        if (pGameObject != null)
        {
            if (pGameObject.AsNWSObject() != null)
            {
                if (pGameObject.AsNWSObject().GetDead() == 0)
                {
                    bTargetActive = true;
                }

                if (pGameObject.AsNWSCreature() != null &&
                    pGameObject.AsNWSCreature().GetDead() == 0 &&
                    pGameObject.AsNWSCreature().m_bPlayerCharacter == 1 &&
                    pGameObject.AsNWSCreature().GetIsPCDying() == 1)
                {
                    bTargetActive = true;
                }

                // If the target is invisible and we can't see or hear them,
                // then they aren't an acceptable target.
                var pVisNode = pCreature.GetVisibleListElement(oidAttackTarget);
                if (pVisNode != null)
                {
                    if (pVisNode.m_nSanctuary == SANCTUARY_SAVE_FAILED ||
                        (pVisNode.m_bInvisible == 1 &&
                         pVisNode.m_bHeard == 0 &&
                         pVisNode.m_bSeen == 0))
                    {
                        bTargetActive = false;
                    }
                }
                else
                {
                    if (pGameObject.AsNWSCreature() != null &&
                        pCreature.m_bPlayerCharacter == 1)
                    {
                        bTargetActive = false;
                    }
                }
            }
        }

        return bTargetActive;
    }

    private int ApproachAttackTarget(CNWSCreature pCreature, CNWSObjectActionNode pNode, CNWSArea pArea,
        CGameObject pGameObject, uint oidAttackTarget, SkillType attackSkillType, bool isPlayerCreature,
        bool usesRangedWeapon)
    {
        var pTarget = pGameObject.AsNWSObject();
        if (_movement.TryCancelAttackForCombatLeash(pCreature, pNode, oidAttackTarget))
        {
            return ACTION_FAILED;
        }

        var vTargetPosition = pTarget.m_vPosition;
        var pTargetArea = pTarget.GetArea();

        var fMaxAttackRange = pCreature.MaxAttackRange(oidAttackTarget);
        var fDesiredAttackRange = isPlayerCreature
            ? ResolveEngineDesiredAttackRange(
                pCreature.DesiredAttackRange(oidAttackTarget),
                fMaxAttackRange,
                usesRangedWeapon)
            : ResolveWeaponEngagementRange(
                CombatRules.GetWeaponEngagementRange(attackSkillType),
                fMaxAttackRange,
                usesRangedWeapon);
        fMaxAttackRange = ResolveMaximumAttackRange(
            fDesiredAttackRange,
            fMaxAttackRange,
            usesRangedWeapon);
        if (pCreature.m_oidAttemptedAttackTarget == OBJECT_INVALID)
        {
            pCreature.m_oidAttemptedAttackTarget = oidAttackTarget;
        }

        const float fUseRange = 0;

        if (pGameObject.AsNWSCreature() != null)
        {
            var pFUseRange = Marshal.AllocHGlobal(sizeof(float));

            try
            {
                Marshal.StructureToPtr(fUseRange, pFUseRange, false);
                pCreature.GetUseRange(oidAttackTarget, vTargetPosition, (float*)pFUseRange);
            }
            finally
            {
                Marshal.FreeHGlobal(pFUseRange);
            }
        }

        var bClearLineOfAttack = 0;

        if (pArea != null && pArea == pTargetArea)
        {
            bClearLineOfAttack = pCreature.CheckAttackClearLineToTarget(oidAttackTarget, vTargetPosition, pArea);
        }

        var vDelta = new Vector(
                pCreature.m_vPosition.x - vTargetPosition.x,
                pCreature.m_vPosition.y - vTargetPosition.y,
                pCreature.m_vPosition.z - vTargetPosition.z
            );
        var bOutsideAttackRange = (pTargetArea != pArea ||
                                   MagnitudeSquared(vDelta) > Sqr(fMaxAttackRange + CNW_PATHFIND_TOLERANCE));

        if (bOutsideAttackRange || bClearLineOfAttack == 0)
        {
            return _movement.MoveTowardAttackTarget(pCreature, pNode, pGameObject, pTarget, pTargetArea, oidAttackTarget,
                vTargetPosition, fDesiredAttackRange, fMaxAttackRange, bClearLineOfAttack, bOutsideAttackRange,
                usesRangedWeapon);
        }

        return ContinueAttackAction;
    }


    private int ResolveReadyAttack(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint oidAttackTarget,
        bool bTargetActive, SkillType attackSkillType, bool usesRangedWeapon)
    {
        _movement.RangedRepositionDirections.Remove(pCreature.m_idSelf);

        // Preserve the engine action's cleanup, target validation, leash, and pathing
        // behavior before requiring a combat round. The active round is only needed once
        // this action is ready to resolve a swing.
        var pCombatRound = pCreature.m_pcCombatRound;
        if (pCombatRound == null)
        {
            pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
            return ACTION_FAILED;
        }

        // The equipped-weapon skill above is the safe pre-round fallback used for range
        // and pathing. At resolution time, prefer the weapon for the actual main-hand or
        // off-hand swing so skill-scoped limited effects consume the correct charge.
        var isDualWieldCycle = !usesRangedWeapon && EquipmentPredicates.HasDualWield(pCreature.m_idSelf);
        var isTwinPistolCycle = TwinPistolEquipment.IsActivePair(pCreature.m_idSelf);
        PairedRangedTraits.RecordTargetChange(pCreature.m_idSelf, oidAttackTarget);
        OrdinaryAttackTraits.RecordTargetChange(pCreature.m_idSelf, oidAttackTarget);
        var currentWeaponAttackType = isDualWieldCycle
            ? WEAPON_ATTACK_TYPE_MAINHAND
            : pCombatRound.GetWeaponAttackType();
        var currentAttackWeapon = pCombatRound.GetCurrentAttackWeapon(
            currentWeaponAttackType);
        if (currentAttackWeapon != null)
        {
            attackSkillType = GameServices.Skill.GetWeaponSkill(pCreature.m_idSelf, currentAttackWeapon.m_idSelf);
        }
        var mainSkill = attackSkillType;
        var offSkill = SkillType.Invalid;
        if (isTwinPistolCycle) offSkill = SkillType.TwinPistol;
        if (isDualWieldCycle)
        {
            var offWeapon = WeaponAttackCycle.GetAttackWeapon(pCreature, WEAPON_ATTACK_TYPE_OFFHAND);
            if (offWeapon != null)
            {
                offSkill = GameServices.Skill.GetSkillTypeByBaseItem(
                    (SWLOR.NWN.API.NWScript.Enum.Item.BaseItem)offWeapon.m_nBaseItem);
                // Either hand's scoped timing effect can drive the shared gate. Actual
                // attack notifications still consume charges using each roll's own skill.
                attackSkillType = WeaponAttackTiming.GetTimingSkill(pCreature.m_idSelf);
            }
        }

        pCreature.m_vLastAttackPosition = new Vector();

        // Check if target is dead - if so, skip delay and handle immediately
        var pTargetObject = (CGameObject)NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(oidAttackTarget);
        var bTargetDead = false;
        if (pTargetObject != null)
        {
            if (pTargetObject.AsNWSObject() != null && pTargetObject.AsNWSObject().GetDead() == 1)
            {
                bTargetDead = true;
            }
            else if (pTargetObject.AsNWSCreature() != null &&
                     pTargetObject.AsNWSCreature().m_bPlayerCharacter == 1 &&
                     pTargetObject.AsNWSCreature().GetIsPCDying() == 1)
            {
                bTargetDead = true;
            }
        }

        var swing = _swing.CalculateAttackSwing(pCreature, oidAttackTarget, attackSkillType, mainSkill, offSkill,
            isDualWieldCycle, isTwinPistolCycle);

        // Check attack delay before starting or processing combat
        // First attack is always instant, subsequent attacks respect delay
        // Skip delay check if target is dead
        if (_movement.CreatureAttackDelays.ContainsKey(pCreature.m_idSelf) &&
            !bTargetDead)
        {
            // Swings cannot animate faster than the engine's base delay. Effective delays
            // below it are honored by resolving multiple attacks within a single swing.
            var swingDelay = CombatRules.CalculateAttackSwingDelay(swing.EffectiveAttackDelay);
            var timeSinceLastAttack = (Clock.UtcNow - _movement.CreatureAttackDelays[pCreature.m_idSelf]).TotalMilliseconds;

            if (timeSinceLastAttack < swingDelay)
            {
                // Return to the ready pose after the native damage phase. Client burst
                // refresh and consecutive melee playback are handled independently by
                // WeaponAttackAnimation, including cycles at the animation floor.
                if (pCreature.m_pcCombatRound.m_bRoundPaused == 0 &&
                    pCreature.m_nAnimation == NWANIMBASE_ANIM_ATTACK &&
                    !WeaponAttackAnimation.IsPlaying(pCreature))
                {
                    pCreature.SetAnimation(NWANIMBASE_ANIM_READY);
                }

                // Still in delay period, return in progress
                return ACTION_IN_PROGRESS;
            }
        }

        if (pCreature.m_pcCombatRound.m_bRoundStarted == 0)
        {
            pCreature.m_pcCombatRound.StartCombatRound(oidAttackTarget);
            pCreature.m_pcCombatRound.m_nRoundLength = 1000;
        }

        if (pCreature.m_pcCombatRound.m_bRoundPaused == 0)
        {
            return _round.ProcessUnpausedCombatRound(pCreature, pNode, oidAttackTarget, bTargetActive, in swing);
        }

        return ACTION_IN_PROGRESS;
    }
}
