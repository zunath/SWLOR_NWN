using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Native;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using static SWLOR.Game.Server.Native.OnAIActionAttackObject;
using static SWLOR.Game.Server.Domain.Combat.CombatAttackMovementService;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The attack action, moved from <c>NativeSinks/OnAIActionAttackObjectSink</c>: the creature's auto-attack decision, the check
    /// that its target can still be attacked and the approach into reach, as Readmes/MaintainabilityRefactorNativeHooks.md plans.
    /// The bodies are the originals: the traits, the attack timing, the off-hand cycle, the movement and the ready attack they
    /// reached are the services they are given. The engine function is never called.
    /// </summary>
    public unsafe class CombatAttackActionService : ICombatAttackActionService
    {
        private readonly IAttackTargetTraits[] _targetTraits;
        private readonly ICombatQueriesService _queries;
        private readonly ICombatAttackTimingService _attackTiming;
        private readonly IWeaponAttackEligibilityService _weaponAttackEligibility;
        private readonly ICombatOffHandCycleService _offHandCycle;
        private readonly ICombatPairedRangedCycleService _pairedRangedCycle;
        private readonly ICombatAttackMovementService _movement;
        private readonly ICombatAttackReadyService _ready;
        private readonly IAbilityImpactState _impactState;
        private readonly ITwinPistolEquipmentErrorsService _twinPistolEquipmentErrors;

        public CombatAttackActionService(
            IEnumerable<IAttackTargetTraits> targetTraits,
            ICombatQueriesService queries,
            ICombatAttackTimingService attackTiming,
            IWeaponAttackEligibilityService weaponAttackEligibility,
            ICombatOffHandCycleService offHandCycle,
            ICombatPairedRangedCycleService pairedRangedCycle,
            ICombatAttackMovementService movement,
            ICombatAttackReadyService ready,
            IAbilityImpactState impactState,
            ITwinPistolEquipmentErrorsService twinPistolEquipmentErrors)
        {
            _targetTraits = targetTraits.ToArray();
            _queries = queries;
            _attackTiming = attackTiming;
            _weaponAttackEligibility = weaponAttackEligibility;
            _offHandCycle = offHandCycle;
            _pairedRangedCycle = pairedRangedCycle;
            _movement = movement;
            _ready = ready;
            _impactState = impactState;
            _twinPistolEquipmentErrors = twinPistolEquipmentErrors;
        }

        public int AttackObject(void* creature, void* node)
        {
            return ServerManager.Executor.ExecuteInScriptContext(() =>
            {
                var pCreature = CNWSCreature.FromPointer(creature);
                if (_impactState.SuppressesAutoAttacks(pCreature.m_idSelf)) return ACTION_IN_PROGRESS;
                var pNode = CNWSObjectActionNode.FromPointer(node);
                var pArea = pCreature.GetArea();
                foreach (var traits in _targetTraits)
                {
                    traits.RecordTargetChange(pCreature.m_idSelf, (uint)pNode.m_pParameter[0]);
                    traits.Reconcile(pCreature.m_idSelf);
                }
                var attackSkillType = _queries.GetEquippedWeaponSkillType(pCreature.m_idSelf);
                var isPlayerCreature = pCreature.m_bPlayerCharacter == 1;
                var usesRangedWeapon = isPlayerCreature
                    ? pCreature.GetRangeWeaponEquipped() == 1
                    : CombatRules.IsRangedWeaponSkill(attackSkillType);

                // Clean up attack delay entry if creature no longer exists
                if (_movement.CreatureAttackDelays.ContainsKey(pCreature.m_idSelf) && !GetIsObjectValid(pCreature.m_idSelf))
                {
                    _movement.CreatureAttackDelays.Remove(pCreature.m_idSelf);
                    _movement.RangedRepositionDirections.Remove(pCreature.m_idSelf);
                    _movement.OriginAttackPositionTargets.Remove(pCreature.m_idSelf);
                    _attackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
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

                    _attackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);

                    pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
                    return ACTION_FAILED;
                }

                if (!_weaponAttackEligibility.IsAllowed(pCreature.m_idSelf,
                        GetItemInSlot(InventorySlot.RightHand, pCreature.m_idSelf), WeaponAttackPhase.Start))
                {
                    _movement.CreatureAttackDelays.Remove(pCreature.m_idSelf);
                    _movement.RangedRepositionDirections.Remove(pCreature.m_idSelf);
                    _attackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
                    _offHandCycle.CancelPendingHand(pCreature.m_idSelf);
                    pCreature.ChangeAttackTarget(pNode, OBJECT_INVALID);
                    return ACTION_FAILED;
                }

                var equipmentError = _twinPistolEquipmentErrors.GetUnusableEquipmentError(pCreature.m_idSelf);
                if (!string.IsNullOrEmpty(equipmentError))
                {
                    _pairedRangedCycle.Cancel(pCreature.m_idSelf);
                    _attackTiming.ClearAttackSwingDebt(pCreature.m_idSelf);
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

                return _ready.ResolveReadyAttack(pCreature, pNode, oidAttackTarget, bTargetActive, attackSkillType,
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
                                       vDelta.LengthSquared() > Sqr(fMaxAttackRange + CNW_PATHFIND_TOLERANCE));

            if (bOutsideAttackRange || bClearLineOfAttack == 0)
            {
                return _movement.MoveTowardAttackTarget(pCreature, pNode, pGameObject, pTarget, pTargetArea, oidAttackTarget,
                    vTargetPosition, fDesiredAttackRange, fMaxAttackRange, bClearLineOfAttack, bOutsideAttackRange,
                    usesRangedWeapon);
            }

            return ContinueAttackAction;
        }
    }
}
