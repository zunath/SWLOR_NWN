using System.Collections.Generic;
using System.Linq;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Native;
using static SWLOR.Game.Server.Native.OnAIActionAttackObject;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The ready attack of the attack action, moved from <c>NativeSinks/OnAIActionAttackObjectSink</c>: the skills of the swing,
    /// the attack delay gate and the start of the combat round, as Readmes/MaintainabilityRefactorNativeHooks.md plans. The body is
    /// the original: the movement tables, the traits, the swing and the combat round it reached are the services it is given.
    /// </summary>
    public unsafe class CombatAttackReadyService : ICombatAttackReadyService
    {
        private readonly ICombatAttackMovementService _movement;
        private readonly ITwinPistolEquipmentService _twinPistolEquipment;
        private readonly IAttackTargetTraits[] _targetTraits;
        private readonly ISkillService _skill;
        private readonly ISkillWeaponService _skillWeapon;
        private readonly ICombatAttackSwingService _swing;
        private readonly ICombatAttackRoundService _round;
        private readonly ICombatSwingAnimationService _swingAnimation;
        private readonly ICombatAttackWeaponService _attackWeapon;
        private readonly IEquipmentPredicatesService _equipmentPredicates;
        private readonly IWeaponAttackTimingService _weaponAttackTiming;

        public CombatAttackReadyService(
            ICombatAttackMovementService movement,
            ITwinPistolEquipmentService twinPistolEquipment,
            IEnumerable<IAttackTargetTraits> targetTraits,
            ISkillService skill,
            ISkillWeaponService skillWeapon,
            ICombatAttackSwingService swing,
            ICombatAttackRoundService round,
            ICombatSwingAnimationService swingAnimation,
            ICombatAttackWeaponService attackWeapon,
            IEquipmentPredicatesService equipmentPredicates,
            IWeaponAttackTimingService weaponAttackTiming)
        {
            _movement = movement;
            _twinPistolEquipment = twinPistolEquipment;
            _targetTraits = targetTraits.ToArray();
            _skill = skill;
            _skillWeapon = skillWeapon;
            _swing = swing;
            _round = round;
            _swingAnimation = swingAnimation;
            _attackWeapon = attackWeapon;
            _equipmentPredicates = equipmentPredicates;
            _weaponAttackTiming = weaponAttackTiming;
        }

        public int ResolveReadyAttack(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint oidAttackTarget,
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
            var isDualWieldCycle = !usesRangedWeapon && _equipmentPredicates.HasDualWield(pCreature.m_idSelf);
            var isTwinPistolCycle = _twinPistolEquipment.IsActivePair(pCreature.m_idSelf);
            foreach (var traits in _targetTraits)
                traits.RecordTargetChange(pCreature.m_idSelf, oidAttackTarget);
            var currentWeaponAttackType = isDualWieldCycle
                ? WEAPON_ATTACK_TYPE_MAINHAND
                : pCombatRound.GetWeaponAttackType();
            var currentAttackWeapon = pCombatRound.GetCurrentAttackWeapon(
                currentWeaponAttackType);
            if (currentAttackWeapon != null)
            {
                attackSkillType = _skillWeapon.GetWeaponSkill(pCreature.m_idSelf, currentAttackWeapon.m_idSelf);
            }
            var mainSkill = attackSkillType;
            var offSkill = SkillType.Invalid;
            if (isTwinPistolCycle) offSkill = SkillType.TwinPistol;
            if (isDualWieldCycle)
            {
                var offWeapon = _attackWeapon.GetAttackWeapon(pCreature, WEAPON_ATTACK_TYPE_OFFHAND);
                if (offWeapon != null)
                {
                    offSkill = _skill.GetSkillTypeByBaseItem(
                        (SWLOR.NWN.API.NWScript.Enum.Item.BaseItem)offWeapon.m_nBaseItem);
                    // Either hand's scoped timing effect can drive the shared gate. Actual
                    // attack notifications still consume charges using each roll's own skill.
                    attackSkillType = _weaponAttackTiming.GetTimingSkill(pCreature.m_idSelf);
                }
            }

            pCreature.m_vLastAttackPosition = new Vector();
            _movement.OriginAttackPositionTargets.Remove(pCreature.m_idSelf);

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
                        !_swingAnimation.IsPlaying(pCreature))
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
}
