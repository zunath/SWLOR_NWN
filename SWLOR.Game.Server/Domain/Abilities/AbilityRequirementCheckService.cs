using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The checks of an ability's activation requirements (a part of the ability service, Readmes/MaintainabilityRefactorStaticHelpers.md,
    /// P5-12h): the bodies that were the members of <see cref="AbilityRequirementFP"/>, <see cref="AbilityRequirementItem"/> and
    /// <see cref="AbilityRequirementStamina"/>, moved here unchanged. The rule's fields are read as <c>requirement.</c> and the
    /// services it reached through the lookup are this class's fields. A rule type with no case throws at the first check.
    /// </summary>
    public class AbilityRequirementCheckService : IAbilityRequirementCheckService
    {
        private readonly ICombatQueriesService _combatQueries;
        private readonly ICombatResourcesService _combatResources;
        private readonly IStatService _stat;
        private readonly ICacheService _cache;
        private readonly IItemInventoryService _itemInventory;
        private readonly ICombatAbilityBonusService _combatAbilityBonus;
        private readonly IMeleeTechniqueService _meleeTechnique;
        private readonly IPairedRangedTraitsService _pairedRangedTraits;
        private readonly IAbilityTargetCheckService _targetCheck;
        private readonly IAbilityActivationStepsService _activationSteps;

        public AbilityRequirementCheckService(
            ICombatQueriesService combatQueries,
            ICombatResourcesService combatResources,
            IStatService stat,
            ICacheService cache,
            IItemInventoryService itemInventory,
            ICombatAbilityBonusService combatAbilityBonus,
            IMeleeTechniqueService meleeTechnique,
            IPairedRangedTraitsService pairedRangedTraits,
            IAbilityTargetCheckService targetCheck,
            IAbilityActivationStepsService activationSteps)
        {
            _combatQueries = combatQueries;
            _combatResources = combatResources;
            _stat = stat;
            _cache = cache;
            _itemInventory = itemInventory;
            _combatAbilityBonus = combatAbilityBonus;
            _meleeTechnique = meleeTechnique;
            _pairedRangedTraits = pairedRangedTraits;
            _targetCheck = targetCheck;
            _activationSteps = activationSteps;
        }

        /// <summary>
        /// Gives the target checks and the activation steps this checker. They cannot take it through their constructors: it reaches the
        /// combat services that reach the activation, which reaches them. A reload rebuilds all three, so the handler runs again.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterRequirementCheck()
        {
            _targetCheck.RegisterRequirementCheck(this);
            _activationSteps.RegisterRequirementCheck(this);
        }

        public string CheckRequirements(IAbilityActivationRequirement requirement, uint player, AbilityDetail ability = null)
        {
            switch (requirement)
            {
                case AbilityRequirementFP fp:
                    return CheckFPRequirement(fp, player, ability);
                case AbilityRequirementItem item:
                    return CheckItemRequirement(item, player);
                case AbilityRequirementStamina stamina:
                    return CheckStaminaRequirement(stamina, player, ability);
                default:
                    throw new ArgumentOutOfRangeException(nameof(requirement), requirement?.GetType().Name, "No check handles this ability requirement.");
            }
        }

        public void AfterActivationAction(IAbilityActivationRequirement requirement, uint player, AbilityDetail ability = null)
        {
            switch (requirement)
            {
                case AbilityRequirementFP fp:
                    AfterFPActivationAction(fp, player, ability);
                    break;
                case AbilityRequirementItem item:
                    AfterItemActivationAction(item, player);
                    break;
                case AbilityRequirementStamina stamina:
                    AfterStaminaActivationAction(stamina, player, ability);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(requirement), requirement?.GetType().Name, "No check handles this ability requirement.");
            }
        }

        private string CheckFPRequirement(AbilityRequirementFP requirement, uint player, AbilityDetail ability)
        {
            // DMs are assumed to be able to activate.
            if (GetIsDM(player)) return string.Empty;

            var requiredFP = GetAdjustedRequiredFP(requirement, player, ability, false);
            var fp = _stat.GetCurrentFP(player);

            if (fp >= requiredFP) return string.Empty;
            return $"Not enough FP. (Required: {requiredFP})";
        }

        private void AfterFPActivationAction(AbilityRequirementFP requirement, uint player, AbilityDetail ability)
        {
            if (GetIsDM(player)) return;

            var requiredFP = GetAdjustedRequiredFP(requirement, player, ability, true);
            if (requiredFP <= 0)
                return;

            _stat.ReduceFP(player, requiredFP);
            _combatResources.ApplyAbilityFPCostStaminaRestore(player, ability, requiredFP);
        }

        private int GetAdjustedRequiredFP(AbilityRequirementFP requirement, uint player, AbilityDetail ability, bool consumeNextAdjustment)
        {
            var adjusted = _stat.GetAdjustedRequiredFP(player, requirement.RequiredFP);
            if (ability == null || adjusted <= 0)
                return adjusted;

            var skillType = _combatQueries.GetAbilitySkillType(player, ability);
            adjusted += consumeNextAdjustment
                ? _combatResources.ConsumeNextAbilityFPCostAdjustment(player, skillType)
                : _combatResources.GetNextAbilityFPCostAdjustment(player, skillType);

            adjusted = Math.Max(0, adjusted);
            return ApplyDarkForceConversionCostAdjustment(player, ability, adjusted);
        }

        private int ApplyDarkForceConversionCostAdjustment(uint player, AbilityDetail ability, int adjustedCost)
        {
            if (adjustedCost <= 0 || ability.TriggersDarkForceConversion != true)
                return adjustedCost;

            var percentAdjustment = _stat.GetStatAdjustment(player, StatType.DarkForceConversionFPCostPercentAdjustment);
            if (percentAdjustment == 0)
                return adjustedCost;

            var adjusted = (int)Math.Ceiling(adjustedCost * (1 + percentAdjustment / 100f));
            return Math.Max(0, adjusted);
        }

        private string CheckItemRequirement(AbilityRequirementItem requirement, uint player)
        {
            if (GetIsDM(player) || !GetIsPC(player))
                return string.Empty;

            var total = 0;
            foreach (var item in GetMatchingItems(requirement, player))
            {
                total += GetItemStackSize(item);
                if (total >= requirement.Quantity)
                    return string.Empty;
            }

            var itemName = _cache.GetItemNameByResref(requirement.ItemResref);
            return requirement.Quantity == 1
                ? $"Requires {itemName}."
                : $"Requires {requirement.Quantity} {itemName}.";
        }

        private void AfterItemActivationAction(AbilityRequirementItem requirement, uint player)
        {
            if (GetIsDM(player) || !GetIsPC(player))
                return;

            if (ShouldPreserveItem(requirement, player))
                return;

            // Supplies may be split across several stacks and bags, so drain stacks until the cost is paid.
            var remaining = requirement.Quantity;
            foreach (var item in GetMatchingItems(requirement, player))
            {
                var amount = Math.Min(remaining, GetItemStackSize(item));
                if (amount > 0 && _itemInventory.ReduceItemStack(item, amount))
                    remaining -= amount;

                if (remaining <= 0)
                    return;
            }
        }

        /// <summary>
        /// Every stack with the required tag in the player's inventory, including stacks inside bags.
        /// Each inventory is read in full before any bag is opened, so nested iteration never resets
        /// an iterator that is still in use.
        /// </summary>
        private List<uint> GetMatchingItems(AbilityRequirementItem requirement, uint player)
        {
            var matches = new List<uint>();
            var seen = new HashSet<uint>();
            var inventories = new Queue<uint>();
            inventories.Enqueue(player);

            while (inventories.Count > 0)
            {
                var owner = inventories.Dequeue();
                var contents = new List<uint>();
                for (var item = GetFirstItemInInventory(owner); GetIsObjectValid(item); item = GetNextItemInInventory(owner))
                    contents.Add(item);

                foreach (var item in contents)
                {
                    if (!seen.Add(item))
                        continue;

                    if (GetTag(item) == requirement.ItemResref)
                        matches.Add(item);

                    if (GetHasInventory(item))
                        inventories.Enqueue(item);
                }
            }

            return matches;
        }

        private bool ShouldPreserveItem(AbilityRequirementItem requirement, uint player)
        {
            if (requirement.PreserveChanceStatType == StatType.Invalid)
                return false;

            var chance = _stat.GetStatAdjustment(player, requirement.PreserveChanceStatType);
            return chance > 0 && Domain.Foundation.Random.D100(1) <= chance;
        }

        private string CheckStaminaRequirement(AbilityRequirementStamina requirement, uint player, AbilityDetail ability)
        {
            // DMs are assumed to be able to activate.
            if (GetIsDM(player)) return string.Empty;

            var requiredSTM = GetRequiredStaminaForCheck(requirement, player, ability);
            var stamina = _stat.GetCurrentStamina(player);

            if (stamina >= requiredSTM) return string.Empty;
            return $"Not enough stamina. (Required: {requiredSTM})";
        }

        private void AfterStaminaActivationAction(AbilityRequirementStamina requirement, uint player, AbilityDetail ability)
        {
            if (GetIsDM(player)) return;

            var requiredSTM = GetRequiredStaminaForActivation(requirement, player, ability);
            if (requiredSTM > 0)
            {
                _stat.ReduceStamina(player, requiredSTM);
            }

            _combatResources.ApplyAbilityStaminaCostFPRestore(player, ability, requiredSTM);
        }

        private int GetRequiredStaminaForCheck(AbilityRequirementStamina requirement, uint player, AbilityDetail ability)
        {
            var abilitySkillType = _combatQueries.GetAbilitySkillType(player, ability);
            var requiredSTM = ability != null && abilitySkillType != SkillType.Invalid && _combatAbilityBonus.HasNextAbilityNoStaminaCost(player, abilitySkillType)
                ? 0
                : requirement.RequiredSTM;

            return ApplyStaminaAdjustments(player, ability, requiredSTM, false);
        }

        private int GetRequiredStaminaForActivation(AbilityRequirementStamina requirement, uint player, AbilityDetail ability)
        {
            var abilitySkillType = _combatQueries.GetAbilitySkillType(player, ability);
            var requiredSTM = ability != null && abilitySkillType != SkillType.Invalid && _combatAbilityBonus.ConsumeNextAbilityNoStaminaCost(player, abilitySkillType)
                ? 0
                : requirement.RequiredSTM;

            return ApplyStaminaAdjustments(player, ability, requiredSTM, true);
        }

        private int ApplyStaminaAdjustments(uint player, AbilityDetail ability, int requiredSTM, bool consumeNextAdjustment)
        {
            if (ability == null || requiredSTM <= 0)
                return requiredSTM;

            var abilitySkillType = _combatQueries.GetAbilitySkillType(player, ability);
            var percentAdjustment = _stat.GetStatAdjustment(player, StatType.AbilityStaminaCostPercentAdjustment);
            requiredSTM = (int)Math.Ceiling(requiredSTM * (1 + percentAdjustment / 100f));

            var adjustment = _combatAbilityBonus.GetAbilityStaminaCostFlatAdjustment(player, ability);
            adjustment += consumeNextAdjustment
                ? _combatAbilityBonus.ConsumeNextSkillAbilityStaminaCostAdjustment(player, abilitySkillType, ability.IsHostileAbility)
                : _combatAbilityBonus.GetNextSkillAbilityStaminaCostAdjustment(player, abilitySkillType, ability.IsHostileAbility);
            adjustment += consumeNextAdjustment
                ? _combatAbilityBonus.ConsumeNextAbilityStaminaCostAdjustment(player, ability.EffectiveLevelPerkType)
                : _combatAbilityBonus.GetNextAbilityStaminaCostAdjustment(player, ability.EffectiveLevelPerkType);
            // Cool Under Fire discounts only a cost that remains positive after all
            // other adjustments. Its own discount may reduce that cost to zero.
            requiredSTM = Math.Max(0, requiredSTM + adjustment);
            if (SWLOR.Game.Server.Domain.Combat.WeaponAbilityTraitPolicy.IsEligibleCostReduction(abilitySkillType, requiredSTM))
            {
                requiredSTM += _pairedRangedTraits.GetAbilityStaminaCostAdjustment(player);
                if (consumeNextAdjustment)
                    _pairedRangedTraits.ConsumeAbilityStaminaDiscount(player);
            }
            requiredSTM = Math.Max(0, requiredSTM);
            return requiredSTM - _meleeTechnique.GetStaminaDiscount(player, ability, requiredSTM, consumeNextAdjustment);
        }
    }
}
