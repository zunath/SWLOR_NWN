using System.Linq;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The skill whose timing drives a swing and the limited attack timing budgets it spends. The logic that used to be static in
    /// <c>WeaponAttackTiming</c> is moved here unchanged; static callers reach the container's instance through
    /// <c>GameServices.WeaponAttackTiming</c>.
    /// </summary>
    public class WeaponAttackTimingService : IWeaponAttackTimingService
    {
        private readonly ICombatAttackTimingService _combatAttackTiming;
        private readonly ICombatQueriesService _combatQueries;
        private readonly ISkillService _skill;
        private readonly IStatusEffectService _statusEffect;
        private readonly IStatusEffectCombatEventService _statusEffectCombatEvent;
        private readonly IEquipmentPredicatesService _equipmentPredicates;

        public WeaponAttackTimingService(
            ICombatAttackTimingService combatAttackTiming,
            ICombatQueriesService combatQueries,
            ISkillService skill,
            IStatusEffectService statusEffect,
            IStatusEffectCombatEventService statusEffectCombatEvent,
            IEquipmentPredicatesService equipmentPredicates)
        {
            _combatAttackTiming = combatAttackTiming;
            _combatQueries = combatQueries;
            _skill = skill;
            _statusEffect = statusEffect;
            _statusEffectCombatEvent = statusEffectCombatEvent;
            _equipmentPredicates = equipmentPredicates;
        }

        public SkillType GetTimingSkill(uint attacker)
        {
            var main = GetItemInSlot(InventorySlot.RightHand, attacker);
            if (!_equipmentPredicates.HasDualWield(attacker) || GetWeaponRanged(main))
                return _combatQueries.GetEquippedWeaponSkillType(attacker);

            var off = _equipmentPredicates.GetOffhandAttackWeapon(attacker);
            return SelectTimingSkill(attacker, _skill.GetSkillTypeByBaseItem(GetBaseItemType(main)),
                _skill.GetSkillTypeByBaseItem(GetBaseItemType(off)));
        }

        public SkillType SelectTimingSkill(uint attacker, SkillType mainSkill, SkillType offSkill)
        {
            if (mainSkill == offSkill)
                return mainSkill;

            var mainNoDelay = _combatAttackTiming.HasNextAutoAttackNoDelay(attacker, mainSkill);
            var offNoDelay = _combatAttackTiming.HasNextAutoAttackNoDelay(attacker, offSkill);
            if (mainNoDelay != offNoDelay)
                return offNoDelay ? offSkill : mainSkill;

            _statusEffectCombatEvent.TryGetLimitedAttackDelayReduction(attacker, mainSkill, out var mainReduction, out _);
            _statusEffectCombatEvent.TryGetLimitedAttackDelayReduction(attacker, offSkill, out var offReduction, out _);
            return offReduction > mainReduction ? offSkill : mainSkill;
        }

        public LimitedAttackTimingBudget GetLimitedBudget(
            uint attacker, SkillType timingSkill, SkillType mainSkill, SkillType offSkill, bool noDelay)
        {
            if (_combatAttackTiming.IsAttackDelayReductionSuppressed(attacker))
                return default;

            var effects = _statusEffect.GetCreatureStatusEffects(attacker).GetAllEffects();
            var budgets = noDelay
                ? effects.OfType<ILimitedAttackNoDelayStatusEffect>()
                    .Where(effect => effect.RemainingAttacks > 0 && effect.AppliesToSkill(timingSkill))
                    .Select(effect => new LimitedAttackTimingBudget(effect.RemainingAttacks,
                        effect.AppliesToSkill(mainSkill), offSkill != SkillType.Invalid && effect.AppliesToSkill(offSkill)))
                : effects.OfType<ILimitedAttackDelayReductionStatusEffect>()
                    .Where(effect => effect.RemainingAttacks > 0 && effect.AttackDelayReductionPercent > 0 && effect.AppliesToSkill(timingSkill))
                    .Select(effect => new LimitedAttackTimingBudget(effect.RemainingAttacks,
                        effect.AppliesToSkill(mainSkill), offSkill != SkillType.Invalid && effect.AppliesToSkill(offSkill)));
            var attacksPerCycle = offSkill == SkillType.Invalid ? 1 : 2;
            return budgets.OrderBy(budget => budget.RollLimit(attacksPerCycle)).FirstOrDefault();
        }

        public LimitedAttackTimingBudget GetTemporaryNoDelayBudget(
            uint attacker, SkillType timingSkill, SkillType mainSkill, SkillType offSkill)
        {
            if (!_combatAttackTiming.HasTemporaryNextAutoAttackNoDelay(attacker, timingSkill))
                return default;

            return new LimitedAttackTimingBudget(1,
                _combatAttackTiming.HasTemporaryNextAutoAttackNoDelay(attacker, mainSkill),
                offSkill != SkillType.Invalid && _combatAttackTiming.HasTemporaryNextAutoAttackNoDelay(attacker, offSkill));
        }
    }
}
