using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using static SWLOR.Game.Server.Native.OnAIActionAttackObject;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The swing of the attack action, moved from <c>NativeSinks/OnAIActionAttackObjectSink</c>: the delay calculation of a swing
    /// and its resolution (attacks per swing and the three cycles), as Readmes/MaintainabilityRefactorNativeHooks.md plans. The
    /// bodies are the originals: the status effect events, the attack timing and the off-hand cycle they reached are the services
    /// they are given.
    /// </summary>
    public unsafe class CombatAttackSwingService : ICombatAttackSwingService
    {
        private readonly IStatusEffectCombatEventService _statusEffectCombatEvent;
        private readonly ICombatAttackTimingService _attackTiming;
        private readonly ICombatOffHandCycleService _offHandCycle;
        private readonly ICombatPairedRangedCycleService _pairedRangedCycle;
        private readonly IWeaponAttackTimingService _weaponAttackTiming;
        private readonly ICombatSwingAnimationService _swingAnimation;

        public CombatAttackSwingService(
            IStatusEffectCombatEventService statusEffectCombatEvent,
            ICombatAttackTimingService attackTiming,
            ICombatOffHandCycleService offHandCycle,
            ICombatSwingAnimationService swingAnimation,
            ICombatPairedRangedCycleService pairedRangedCycle,
            IWeaponAttackTimingService weaponAttackTiming)
        {
            _statusEffectCombatEvent = statusEffectCombatEvent;
            _attackTiming = attackTiming;
            _offHandCycle = offHandCycle;
            _swingAnimation = swingAnimation;
            _pairedRangedCycle = pairedRangedCycle;
            _weaponAttackTiming = weaponAttackTiming;
        }

        public AttackSwing CalculateAttackSwing(CNWSCreature pCreature, uint oidAttackTarget,
            SkillType attackSkillType, SkillType mainSkill, SkillType offSkill, bool isDualWieldCycle,
            bool isTwinPistolCycle)
        {
            var hasLimitedAttackDelayReduction = _statusEffectCombatEvent.TryGetLimitedAttackDelayReduction(
                pCreature.m_idSelf,
                attackSkillType,
                out var limitedAttackDelayReductionPercent,
                out var limitedAttackDelayReductionRemainingAttacks);
            var hasLimitedAttackNoDelay = _statusEffectCombatEvent.TryGetLimitedAttackNoDelay(
                pCreature.m_idSelf,
                attackSkillType,
                out var limitedAttackNoDelayRemainingAttacks);
            var hasArmedNoDelay = _attackTiming.HasTemporaryNextAutoAttackNoDelay(
                pCreature.m_idSelf,
                attackSkillType);
            var useDefaultMinimumDelay = hasArmedNoDelay || hasLimitedAttackNoDelay;

            // Limited Haste is skill-scoped. Supply it to this swing's delay calculation
            // instead of contributing a creature-wide AttackDelayReductionPercent stat.
            // Target-conditional Haste (Flurry Stance against bleeding targets) is part of this
            // swing's base delay, so it applies with and without limited Haste.
            var targetAttackDelayReduction = _attackTiming.GetTargetAttackDelayReduction(
                pCreature.m_idSelf, oidAttackTarget, attackSkillType);
            var calculatedDelayWithoutLimitedReduction =
                _attackTiming.CalculateAttackDelay(pCreature.m_idSelf, targetAttackDelayReduction);
            var calculatedDelay = hasLimitedAttackDelayReduction
                ? _attackTiming.CalculateAttackDelay(pCreature.m_idSelf, limitedAttackDelayReductionPercent + targetAttackDelayReduction)
                : calculatedDelayWithoutLimitedReduction;
            var effectiveAttackDelay = CombatRules.CalculateEffectiveAttackDelay(calculatedDelay, useDefaultMinimumDelay);
            var effectiveDelayWithoutLimitedReduction = CombatRules.CalculateEffectiveAttackDelay(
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
            var unbuffedAttackDelay = CombatRules.CalculateEffectiveAttackDelay(
                calculatedDelayWithoutLimitedReduction,
                false);

            return new AttackSwing(attackSkillType, mainSkill, offSkill, isDualWieldCycle, isTwinPistolCycle,
                useDefaultMinimumDelay, effectiveAttackDelay, unbuffedAttackDelay, effectiveDelayWithoutLimitedReduction,
                limitedDelayReductionRemainingAttacks, limitedNoDelayRemainingAttacks);
        }

        public void ResolveSwing(CNWSCreature pCreature, uint oidTarget, int nTimeAnimation, in AttackSwing swing)
        {
            var attackSkillType = swing.AttackSkillType;
            var mainSkill = swing.MainSkill;
            var offSkill = swing.OffSkill;
            var isDualWieldCycle = swing.IsDualWieldCycle;
            var isTwinPistolCycle = swing.IsTwinPistolCycle;
            var useDefaultMinimumDelay = swing.UseDefaultMinimumDelay;
            var effectiveAttackDelay = swing.EffectiveAttackDelay;
            var unbuffedAttackDelay = swing.UnbuffedAttackDelay;
            var effectiveDelayWithoutLimitedReduction = swing.EffectiveDelayWithoutLimitedReduction;
            var limitedDelayReductionRemainingAttacks = swing.LimitedDelayReductionRemainingAttacks;
            var limitedNoDelayRemainingAttacks = swing.LimitedNoDelayRemainingAttacks;
            // One swing per delay cycle; the swing resolves one or more attacks
            // depending on how far the effective delay sits below the swing floor.
            var nAttacks = 1;
            // Capture the proc's matching hands before consuming its stat source.
            var temporaryNoDelayBudget = _weaponAttackTiming.GetTemporaryNoDelayBudget(
                pCreature.m_idSelf, attackSkillType, mainSkill, offSkill);
            if (useDefaultMinimumDelay)
            {
                _attackTiming.ConsumeNextAutoAttackNoDelay(pCreature.m_idSelf, attackSkillType);
            }

            // Haste batches timed cycles within the animation floor. A melee
            // dual-wield cycle includes both hands; charge limits still count
            // individual rolls. Natural weapons retain their native selection.
            var nWeaponAttackType = pCreature.m_pcCombatRound.GetWeaponAttackType();
            if (nWeaponAttackType == WEAPON_ATTACK_TYPE_MAINHAND ||
                nWeaponAttackType == WEAPON_ATTACK_TYPE_OFFHAND)
            {
                nAttacks = _attackTiming.ConsumeAttacksPerSwing(
                    pCreature.m_idSelf,
                    effectiveAttackDelay,
                    unbuffedAttackDelay,
                    useDefaultMinimumDelay,
                    effectiveDelayWithoutLimitedReduction,
                    limitedDelayReductionRemainingAttacks,
                    limitedNoDelayRemainingAttacks,
                    isDualWieldCycle || isTwinPistolCycle ? 2 : 1,
                    _weaponAttackTiming.GetLimitedBudget(pCreature.m_idSelf, attackSkillType, mainSkill, offSkill, false),
                    _weaponAttackTiming.GetLimitedBudget(pCreature.m_idSelf, attackSkillType, mainSkill, offSkill, true),
                    temporaryNoDelayBudget);

                if (isDualWieldCycle)
                {
                    nAttacks = CombatOffHandCycleService.PrepareDualWieldAttacks(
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
                _pairedRangedCycle.Resolve(pCreature, oidTarget, nAttacks,
                    CombatRules.CalculateAttackSwingDelay(effectiveAttackDelay));
            }
            else if (isDualWieldCycle && nAttacks >= 2)
            {
                _offHandCycle.ResolveDualWield(pCreature, oidTarget, nAttacks,
                    CombatRules.CalculateAttackSwingDelay(effectiveAttackDelay));
            }
            else
            {
                _statusEffectCombatEvent.BeginNativeAttackSwing(pCreature.m_idSelf);
                try
                {
                    var firstAttack = pCreature.m_pcCombatRound.m_nCurrentAttack;
                    pCreature.ResolveAttack(oidTarget, nAttacks, nTimeAnimation);
                    _swingAnimation.Capture(pCreature, firstAttack,
                        CombatRules.CalculateAttackSwingDelay(effectiveAttackDelay));
                }
                finally
                {
                    _statusEffectCombatEvent.EndNativeAttackSwing(pCreature.m_idSelf);
                }
            }
        }
    }
}
