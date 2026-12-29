using System.Collections.Generic;
using System.Runtime.InteropServices;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service;
using NWNX.NET;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.SkillService;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using EffectTypeScript = SWLOR.NWN.API.NWScript.Enum.EffectTypeScript;
using MovementRate = SWLOR.NWN.API.NWScript.Enum.MovementRate;
using StatType = SWLOR.Game.Server.Service.StatService.StatType;

namespace SWLOR.Game.Server.Native
{
    public static unsafe class OnAIActionAttackObject
    {
        private const int ACTION_IN_PROGRESS = 1;
        private const int ACTION_COMPLETE = 2;
        private const int ACTION_FAILED = 3;

        private const int SANCTUARY_SAVE_FAILED = 1;
        private const float CNW_PATHFIND_TOLERANCE = 0.01f;

        private const ushort AISTATE_CREATURE_ABLE_TO_GO_HOSTILE = 0x0080;
        private const ushort AISTATE_CREATURE_USE_HANDS = 0x0004;

        private const int NWANIMBASE_ANIM_PAUSE = 0;
        private const int NWANIMBASE_ANIM_READY = 1;
        private const int NWANIMBASE_ANIM_ATTACK = 9;
        private const int FEEDBACK_ACTION_CANT_REACH_TARGET = 218;

        private const int CSERVERAIMASTER_AIACTION_ATTACKOBJECT = 12;
        private const int CSERVERAIMASTER_AIACTION_CHECKMOVETOOBJECTRADIUS = 17;
        private const int CSERVERAIMASTER_AIACTION_CHANGEFACINGOBJECT = 19;
        private const int CNWSOBJECTACTION_PARAMETER_INTEGER = 1;
        private const int CNWSOBJECTACTION_PARAMETER_FLOAT = 2;
        private const int CNWSOBJECTACTION_PARAMETER_OBJECT = 3;

        private const float RANGED_LINE_REPOSITION_ARC_LENGTH = 2.0f;
        private const float RANGED_LINE_REPOSITION_MAX_ANGLE = 0.7853982f;
        private const float RANGED_LINE_REPOSITION_COMPLETION_RANGE = 0.25f;
        // Side-steps a ranged attacker takes to clear a blocked shot before it walks the path to its target instead.
        // A side-step clears an ally or a pillar; a wall between the two needs the path around it.
        private const int RANGED_LINE_REPOSITION_ATTEMPTS = 2;
        private const float RANGED_LINE_PATH_STEP = 2.0f;

        private const int CNWSCOMBATROUND_TYPE_INVALID = 0;
        private const int CNWSCOMBATROUND_TYPE_ATTACK = 1;
        private const int CNWSCOMBATROUND_TYPE_REACTION = 3;
        private const int CNWSCOMBATROUND_TYPE_COMSTEP = 4;
        private const int CNWSCOMBATROUND_TYPE_COMSTEPFB = 5;
        private const int CNWSCOMBATROUND_TYPE_EQUIP = 6;
        private const int CNWSCOMBATROUND_TYPE_UNEQUIP = 7;
        private const int CNWSCOMBATROUND_TYPE_PARRY = 8;

        private const int WEAPON_ATTACK_TYPE_MAINHAND = 1;
        private const int WEAPON_ATTACK_TYPE_OFFHAND = 2;

        private static readonly Dictionary<uint, DateTime> _creatureAttackDelays = new();
        private static readonly Dictionary<uint, float> _rangedRepositionDirections = new();
        private static readonly Dictionary<uint, (uint Target, int Attempts)> _rangedRepositionAttempts = new();
        // The engine marks "no recorded attack position" with the zero vector, which is also a valid
        // position. Attackers that record exactly (0, 0, 0) are kept here with the target they were
        // closing on, so the can't-reach check still sees their recorded position.
        private static readonly Dictionary<uint, uint> _originAttackPositionTargets = new();

        internal delegate int AIActionAttackObjectHook(void* pCreature, void* pNode);

        // ReSharper disable once NotAccessedField.Local
        private static AIActionAttackObjectHook _callOriginal;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterHook()
        {
            delegate* unmanaged<void*, void*, int> pHook = &HandleOnAIActionAttackObject;
            var functionPtr = NativeLibrary.GetExport(
                NativeLibrary.GetMainProgramHandle(), "_ZN12CNWSCreature20AIActionAttackObjectEP20CNWSObjectActionNode");
            var hookPtr = NWNXAPI.RequestFunctionHook(
                functionPtr,
                (IntPtr)pHook,
                -1000000);
            _callOriginal = Marshal.GetDelegateForFunctionPointer<AIActionAttackObjectHook>((IntPtr)hookPtr);
        }

        [UnmanagedCallersOnly]
        private static int HandleOnAIActionAttackObject(void* creature, void* node)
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
                var attackSkillType = Combat.GetEquippedWeaponSkillType(pCreature.m_idSelf);
                var isPlayerCreature = pCreature.m_bPlayerCharacter == 1;
                var usesRangedWeapon = isPlayerCreature
                    ? pCreature.GetRangeWeaponEquipped() == 1
                    : Combat.IsRangedWeaponSkill(attackSkillType);

                // Clean up attack delay entry if creature no longer exists
                if (_creatureAttackDelays.ContainsKey(pCreature.m_idSelf) && !GetIsObjectValid(pCreature.m_idSelf))
                {
                    _creatureAttackDelays.Remove(pCreature.m_idSelf);
                    ForgetRangedReposition(pCreature.m_idSelf);
                    _originAttackPositionTargets.Remove(pCreature.m_idSelf);
                    Combat.ClearAttackSwingDebt(pCreature.m_idSelf);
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
                    if (_creatureAttackDelays.ContainsKey(pCreature.m_idSelf))
                    {
                        _creatureAttackDelays.Remove(pCreature.m_idSelf);
                    }

                    ForgetRangedReposition(pCreature.m_idSelf);

                    Combat.ClearAttackSwingDebt(pCreature.m_idSelf);

                    pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
                    return ACTION_FAILED;
                }

                if (!WeaponAttackEligibility.IsAllowed(pCreature.m_idSelf,
                        GetItemInSlot(InventorySlot.RightHand, pCreature.m_idSelf), WeaponAttackPhase.Start))
                {
                    _creatureAttackDelays.Remove(pCreature.m_idSelf);
                    ForgetRangedReposition(pCreature.m_idSelf);
                    Combat.ClearAttackSwingDebt(pCreature.m_idSelf);
                    WeaponAttackCycle.CancelPendingHand(pCreature.m_idSelf);
                    pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
                    return ACTION_FAILED;
                }

                var equipmentError = TwinPistolEquipmentValidation.GetUnusableEquipmentError(pCreature.m_idSelf);
                if (!string.IsNullOrEmpty(equipmentError))
                {
                    PairedRangedAttackCycle.Cancel(pCreature.m_idSelf);
                    Combat.ClearAttackSwingDebt(pCreature.m_idSelf);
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

                if (bTargetActive)
                {
                    var pTarget = pGameObject.AsNWSObject();
                    if (TryCancelAttackForCombatLeash(pCreature, pNode, oidAttackTarget))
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
                            Combat.GetWeaponEngagementRange(attackSkillType),
                            fMaxAttackRange,
                            usesRangedWeapon);
                    fMaxAttackRange = ResolveMaximumAttackRange(
                        fDesiredAttackRange,
                        fMaxAttackRange,
                        usesRangedWeapon,
                        !isPlayerCreature && usesRangedWeapon && FollowsAtEngagementRange(pCreature.m_idSelf));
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
                                               vDelta.LengthSquared() > Sqr(fMaxAttackRange + CNW_PATHFIND_TOLERANCE));

                    if (bOutsideAttackRange || bClearLineOfAttack == 0)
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
                                usesRangedWeapon,
                                GetRangedRepositionAttempts(pCreature.m_idSelf, oidAttackTarget));
                            if (usesRangedWeapon && !movementPlan.TrackAttackTarget)
                                RecordRangedRepositionAttempt(pCreature.m_idSelf, oidAttackTarget);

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
                }

                ForgetRangedReposition(pCreature.m_idSelf);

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
                    attackSkillType = SWLOR.Game.Server.Service.Skill.GetWeaponSkill(pCreature.m_idSelf, currentAttackWeapon.m_idSelf);
                }
                var mainSkill = attackSkillType;
                var offSkill = SkillType.Invalid;
                if (isTwinPistolCycle) offSkill = SkillType.TwinPistol;
                if (isDualWieldCycle)
                {
                    var offWeapon = WeaponAttackCycle.GetAttackWeapon(pCreature, WEAPON_ATTACK_TYPE_OFFHAND);
                    if (offWeapon != null)
                    {
                        offSkill = SWLOR.Game.Server.Service.Skill.GetSkillTypeByBaseItem(
                            (SWLOR.NWN.API.NWScript.Enum.Item.BaseItem)offWeapon.m_nBaseItem);
                        // Either hand's scoped timing effect can drive the shared gate. Actual
                        // attack notifications still consume charges using each roll's own skill.
                        attackSkillType = WeaponAttackTiming.GetTimingSkill(pCreature.m_idSelf);
                    }
                }

                pCreature.m_vLastAttackPosition = new Vector();
                _originAttackPositionTargets.Remove(pCreature.m_idSelf);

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

                var hasLimitedAttackDelayReduction = StatusEffect.TryGetLimitedAttackDelayReduction(
                    pCreature.m_idSelf,
                    attackSkillType,
                    out var limitedAttackDelayReductionPercent,
                    out var limitedAttackDelayReductionRemainingAttacks);
                var hasLimitedAttackNoDelay = StatusEffect.TryGetLimitedAttackNoDelay(
                    pCreature.m_idSelf,
                    attackSkillType,
                    out var limitedAttackNoDelayRemainingAttacks);
                var hasArmedNoDelay = Combat.HasTemporaryNextAutoAttackNoDelay(
                    pCreature.m_idSelf,
                    attackSkillType);
                var useDefaultMinimumDelay = hasArmedNoDelay || hasLimitedAttackNoDelay;

                // Limited Haste is skill-scoped. Supply it to this swing's delay calculation
                // instead of contributing a creature-wide AttackDelayReductionPercent stat.
                // Target-conditional Haste (Flurry Stance against bleeding targets) is part of this
                // swing's base delay, so it applies with and without limited Haste.
                var targetAttackDelayReduction = Combat.GetTargetAttackDelayReduction(
                    pCreature.m_idSelf, oidAttackTarget, attackSkillType);
                var calculatedDelayWithoutLimitedReduction =
                    Combat.CalculateAttackDelay(pCreature.m_idSelf, targetAttackDelayReduction);
                var calculatedDelay = hasLimitedAttackDelayReduction
                    ? Combat.CalculateAttackDelay(pCreature.m_idSelf, limitedAttackDelayReductionPercent + targetAttackDelayReduction)
                    : calculatedDelayWithoutLimitedReduction;
                var effectiveAttackDelay = Combat.CalculateEffectiveAttackDelay(calculatedDelay, useDefaultMinimumDelay);
                var effectiveDelayWithoutLimitedReduction = Combat.CalculateEffectiveAttackDelay(
                    calculatedDelayWithoutLimitedReduction,
                    hasArmedNoDelay);

                var limitedDelayReductionRemainingAttacks = hasLimitedAttackDelayReduction
                    ? limitedAttackDelayReductionRemainingAttacks
                    : 0;
                var limitedNoDelayRemainingAttacks = hasLimitedAttackNoDelay
                    ? limitedAttackNoDelayRemainingAttacks
                    : 0;

                // The delay the attacker would have without a no-delay buff. Lowering the delay to
                // the floor is meaningless for a build already at the floor, so this is passed to
                // ConsumeAttacksPerSwing alongside useDefaultMinimumDelay to guarantee the buff is
                // worth an extra attack either way. Both values are equal for a build already at the
                // floor, so the buff state has to travel separately from the delays.
                var unbuffedAttackDelay = Combat.CalculateEffectiveAttackDelay(
                    calculatedDelayWithoutLimitedReduction,
                    false);

                // Check attack delay before starting or processing combat
                // First attack is always instant, subsequent attacks respect delay
                // Skip delay check if target is dead
                if (_creatureAttackDelays.ContainsKey(pCreature.m_idSelf) &&
                    !bTargetDead)
                {
                    // Swings cannot animate faster than the engine's base delay. Effective delays
                    // below it are honored by resolving multiple attacks within a single swing.
                    var swingDelay = Combat.CalculateAttackSwingDelay(effectiveAttackDelay);
                    var timeSinceLastAttack = (DateTime.UtcNow - _creatureAttackDelays[pCreature.m_idSelf]).TotalMilliseconds;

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
                    if (pCreature.m_pcCombatRound.GetActionPending() == 1)
                    {
                        var pPendingAction = pCreature.m_pcCombatRound.GetAction();

                        if (pPendingAction != null)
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
                                        var nAnimation = pPendingAction.m_nAnimation;
                                        // One swing per delay cycle; the swing resolves one or more attacks
                                        // depending on how far the effective delay sits below the swing floor.
                                        var nAttacks = 1;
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
                                            if (TryCancelAttackForCombatLeash(pCreature, pNode, oidTarget))
                                            {
                                                return ACTION_FAILED;
                                            }

                                            pCreature.SetLockOrientationToObject(oidTarget);

                                            // Process the attack (delay already checked at function start)
                                            var isParalyzed = Combat.HandleParalyze(pCreature.m_idSelf);

                                            if (isParalyzed)
                                            {
                                                Log.Write(LogGroup.Attack, $"Creature {pCreature.m_idSelf:X8} is paralyzed, recomputing round");
                                                pCreature.m_pcCombatRound.RecomputeRound();
                                            }
                                            else
                                            {
                                                // Capture the proc's matching hands before consuming its stat source.
                                                var temporaryNoDelayBudget = WeaponAttackTiming.GetTemporaryNoDelayBudget(
                                                    pCreature.m_idSelf, attackSkillType, mainSkill, offSkill);
                                                if (useDefaultMinimumDelay)
                                                {
                                                    Combat.ConsumeNextAutoAttackNoDelay(pCreature.m_idSelf, attackSkillType);
                                                }

                                                // Haste batches timed cycles within the animation floor. A melee
                                                // dual-wield cycle includes both hands; charge limits still count
                                                // individual rolls. Natural weapons retain their native selection.
                                                var nWeaponAttackType = pCreature.m_pcCombatRound.GetWeaponAttackType();
                                                if (nWeaponAttackType == WEAPON_ATTACK_TYPE_MAINHAND ||
                                                    nWeaponAttackType == WEAPON_ATTACK_TYPE_OFFHAND)
                                                {
                                                    nAttacks = Combat.ConsumeAttacksPerSwing(
                                                        pCreature.m_idSelf,
                                                        effectiveAttackDelay,
                                                        unbuffedAttackDelay,
                                                        useDefaultMinimumDelay,
                                                        effectiveDelayWithoutLimitedReduction,
                                                        limitedDelayReductionRemainingAttacks,
                                                        limitedNoDelayRemainingAttacks,
                                                        isDualWieldCycle || isTwinPistolCycle ? 2 : 1,
                                                        WeaponAttackTiming.GetLimitedBudget(pCreature.m_idSelf, attackSkillType, mainSkill, offSkill, false),
                                                        WeaponAttackTiming.GetLimitedBudget(pCreature.m_idSelf, attackSkillType, mainSkill, offSkill, true),
                                                        temporaryNoDelayBudget);

                                                    if (isDualWieldCycle)
                                                    {
                                                        nAttacks = WeaponAttackCycle.PrepareDualWieldAttacks(
                                                            pCreature.m_pcCombatRound, nAttacks);
                                                    }
                                                    else if (!isTwinPistolCycle && nAttacks > 1)
                                                    {
                                                        if (nWeaponAttackType == WEAPON_ATTACK_TYPE_OFFHAND)
                                                        {
                                                            pCreature.m_pcCombatRound.m_nOffHandAttacks += nAttacks - 1;
                                                        }
                                                        else
                                                        {
                                                            pCreature.m_pcCombatRound.m_nOnHandAttacks += nAttacks - 1;
                                                        }
                                                    }
                                                }

                                                if (isTwinPistolCycle)
                                                {
                                                    PairedRangedAttackCycle.Resolve(pCreature, oidTarget, nAttacks,
                                                        Combat.CalculateAttackSwingDelay(effectiveAttackDelay));
                                                }
                                                else if (isDualWieldCycle && nAttacks >= 2)
                                                {
                                                    WeaponAttackCycle.ResolveDualWield(pCreature, oidTarget, nAttacks,
                                                        Combat.CalculateAttackSwingDelay(effectiveAttackDelay));
                                                }
                                                else
                                                {
                                                    StatusEffect.BeginNativeAttackSwing(pCreature.m_idSelf);
                                                    try
                                                    {
                                                        var firstAttack = pCreature.m_pcCombatRound.m_nCurrentAttack;
                                                        pCreature.ResolveAttack(oidTarget, nAttacks, nTimeAnimation);
                                                        WeaponAttackAnimation.Capture(pCreature, firstAttack,
                                                            Combat.CalculateAttackSwingDelay(effectiveAttackDelay));
                                                    }
                                                    finally
                                                    {
                                                        StatusEffect.EndNativeAttackSwing(pCreature.m_idSelf);
                                                    }
                                                }
                                                bTargetActive = true;

                                                // Set the delay timestamp after the attack resolves
                                                // This ensures the first attack is instant, subsequent attacks respect delay
                                                _creatureAttackDelays[pCreature.m_idSelf] = DateTime.UtcNow;
                                            }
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
                                            _creatureAttackDelays[pCreature.m_idSelf] = DateTime.UtcNow;
                                            Combat.ClearAttackSwingDebt(pCreature.m_idSelf);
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
                                            _creatureAttackDelays[pCreature.m_idSelf] = DateTime.UtcNow;
                                            Combat.ClearAttackSwingDebt(pCreature.m_idSelf);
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
                        ForgetRangedReposition(pCreature.m_idSelf);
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
                }

                return ACTION_IN_PROGRESS;
            });
        }

        private static BlockedLineMovementPlan CreateBlockedLineMovementPlan(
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
            bool hasRangedWeapon,
            int rangedRepositionAttempts)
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

            // Side-steps did not clear the shot, so something solid stands between the two: walk the path
            // toward the target one short leg at a time. Each leg ends closer to the target, and the attack
            // action checks the line again, so the attacker fires as soon as the line clears.
            if (rangedRepositionAttempts >= RANGED_LINE_REPOSITION_ATTEMPTS)
            {
                var offsetX = attackerX - targetX;
                var offsetY = attackerY - targetY;
                var distance = MathF.Sqrt(offsetX * offsetX + offsetY * offsetY);
                return new BlockedLineMovementPlan(
                    targetX,
                    targetY,
                    targetZ,
                    MathF.Max(personalSpaceRange, distance - RANGED_LINE_PATH_STEP),
                    desiredAttackRange,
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

        private static RepositionDestination GetRangedLineRepositionDestination(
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

        private static float GetRangedRepositionDirection(uint attackerId)
        {
            return _rangedRepositionDirections.TryGetValue(attackerId, out var direction)
                ? direction
                : (attackerId & 1) == 0
                    ? 1f
                    : -1f;
        }

        private static void AlternateRangedRepositionDirection(uint attackerId)
        {
            _rangedRepositionDirections[attackerId] = -GetRangedRepositionDirection(attackerId);
        }

        private static int GetRangedRepositionAttempts(uint attackerId, uint target)
        {
            return _rangedRepositionAttempts.TryGetValue(attackerId, out var record) && record.Target == target
                ? record.Attempts
                : 0;
        }

        private static void RecordRangedRepositionAttempt(uint attackerId, uint target)
        {
            _rangedRepositionAttempts[attackerId] = (target, GetRangedRepositionAttempts(attackerId, target) + 1);
        }

        private static void ForgetRangedReposition(uint attackerId)
        {
            _rangedRepositionDirections.Remove(attackerId);
            _rangedRepositionAttempts.Remove(attackerId);
        }

        private readonly record struct BlockedLineMovementPlan(
            float DestinationX,
            float DestinationY,
            float DestinationZ,
            float PathCompletionRange,
            float AttackCheckRange,
            bool TrackAttackTarget);

        private readonly record struct RepositionDestination(float X, float Y, float Z);

        private static float ResolveWeaponEngagementRange(
            float weaponEngagementRange,
            float maxAttackRange,
            bool usesRangedWeapon)
        {
            if (!usesRangedWeapon)
                return weaponEngagementRange;

            if (float.IsNaN(maxAttackRange) ||
                float.IsInfinity(maxAttackRange) ||
                maxAttackRange <= CNW_PATHFIND_TOLERANCE)
            {
                return weaponEngagementRange;
            }

            var maximumUsableRange = maxAttackRange - CNW_PATHFIND_TOLERANCE;
            return Math.Min(weaponEngagementRange, maximumUsableRange);
        }

        private static float ResolveEngineDesiredAttackRange(
            float desiredAttackRange,
            float maxAttackRange,
            bool usesRangedWeapon)
        {
            if (!usesRangedWeapon ||
                !float.IsNaN(desiredAttackRange) &&
                !float.IsInfinity(desiredAttackRange) &&
                desiredAttackRange > Combat.MeleeWeaponEngagementRange)
            {
                return desiredAttackRange;
            }

            if (float.IsNaN(maxAttackRange) ||
                float.IsInfinity(maxAttackRange) ||
                maxAttackRange <= Combat.MeleeWeaponEngagementRange)
            {
                return Combat.RangedWeaponEngagementRange;
            }

            var maximumUsableRange = maxAttackRange - CNW_PATHFIND_TOLERANCE;
            return Math.Min(Combat.RangedWeaponEngagementRange, maximumUsableRange);
        }

        private static float ResolveMaximumAttackRange(
            float desiredAttackRange,
            float maxAttackRange,
            bool usesRangedWeapon,
            bool followsAtEngagementRange)
        {
            if (!usesRangedWeapon)
                return maxAttackRange;

            // An enemy gunner closes to its engagement range and follows a target that backs away from it,
            // as a melee attacker follows to its reach, instead of firing from wherever it stands.
            if (followsAtEngagementRange)
                return desiredAttackRange;

            if (float.IsNaN(maxAttackRange) ||
                float.IsInfinity(maxAttackRange) ||
                maxAttackRange <= CNW_PATHFIND_TOLERANCE)
            {
                return desiredAttackRange;
            }

            return Math.Max(maxAttackRange, desiredAttackRange);
        }

        /// <summary>
        /// Whether a ranged NPC keeps its target inside its engagement range by following it. Associates of a
        /// player (droids, beasts, companions) hold the position their owner gives them, and a creature that
        /// cannot move keeps firing from where it stands, since an attack it cannot close for never fires again.
        /// </summary>
        private static bool FollowsAtEngagementRange(uint creature)
        {
            if (GetIsObjectValid(GetMaster(creature)) ||
                GetMovementRate(creature) == (int)MovementRate.Immobile ||
                Stat.GetStatAdjustment(creature, StatType.MovementSpeedDisabled) > 0)
            {
                return false;
            }

            for (var effect = GetFirstEffect(creature); GetIsEffectValid(effect); effect = GetNextEffect(creature))
            {
                switch (GetEffectType(effect))
                {
                    case EffectTypeScript.CutsceneImmobilize:
                    case EffectTypeScript.Entangle:
                    case EffectTypeScript.Paralyze:
                    case EffectTypeScript.CutsceneParalyze:
                    case EffectTypeScript.Petrify:
                        return false;
                }
            }

            return true;
        }

        private static bool TryCancelAttackForCombatLeash(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint target)
        {
            if (!AI.TryStartCombatLeashEvade(pCreature.m_idSelf, target))
                return false;

            _creatureAttackDelays.Remove(pCreature.m_idSelf);
            ForgetRangedReposition(pCreature.m_idSelf);
            Combat.ClearAttackSwingDebt(pCreature.m_idSelf);
            pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
            return true;
        }

        private static bool IsOrigin(float x, float y, float z)
        {
            return x == 0f && y == 0f && z == 0f;
        }

        private static bool HasRecordedAttackPosition(uint attackerId, uint target, float lastX, float lastY, float lastZ)
        {
            if (!IsOrigin(lastX, lastY, lastZ))
                return true;

            return _originAttackPositionTargets.TryGetValue(attackerId, out var recordedTarget) &&
                   recordedTarget == target;
        }

        private static void TrackOriginAttackPosition(uint attackerId, uint target, float x, float y, float z)
        {
            if (IsOrigin(x, y, z))
                _originAttackPositionTargets[attackerId] = target;
            else
                _originAttackPositionTargets.Remove(attackerId);
        }

        private static float Sqr(float x)
        {
            return x * x;
        }

        private static bool IsAIState(ushort nAIState, CNWSCreature pCreature)
        {
            return ((pCreature.m_nAIState & nAIState) == nAIState);
        }
    }
}
