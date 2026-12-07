using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Domain.Combat.CombatQueuedWeaponAbilityService;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The hit of a queued weapon ability (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md), moved
    /// from <c>UsePerkFeat</c>: the <c>item_on_hit</c> handler, the shared entry point and the hit core, whose state teardown is
    /// <c>CombatQueuedWeaponAbilityService.CompleteQueuedWeaponAbilityHit</c>. Combat reaches the part through
    /// <see cref="IQueuedWeaponAbilityHitListener"/> and never names it: the queued weapon ability part keeps the registered
    /// listeners, and this part registers itself from a boot handler.
    /// </summary>
    public class AbilityQueuedWeaponHitService : IAbilityQueuedWeaponHitService
    {
        private readonly IAbilityImpactState _impactState;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;
        private readonly ICombatQueriesService _combatQueries;
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly IAbilityImpactLifecycleService _abilityImpactLifecycle;
        private readonly ICombatAbilityActivationService _combatAbilityActivation;
        private readonly ICombatAbilityHitRidersService _combatAbilityHitRiders;
        private readonly IMimicryWitnessService _mimicryWitness;

        public AbilityQueuedWeaponHitService(
            IAbilityImpactState impactState,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility,
            ICombatQueriesService combatQueries,
            IAbilityActivationStepsService activationSteps,
            ICombatRecorderService combatRecorder,
            ICombatRecordAbilityService combatRecordAbility,
            IAbilityImpactLifecycleService abilityImpactLifecycle,
            ICombatAbilityActivationService combatAbilityActivation,
            ICombatAbilityHitRidersService combatAbilityHitRiders,
            IMimicryWitnessService mimicryWitness)
        {
            _impactState = impactState;
            _queuedWeaponAbility = queuedWeaponAbility;
            _combatQueries = combatQueries;
            _activationSteps = activationSteps;
            _combatRecorder = combatRecorder;
            _combatRecordAbility = combatRecordAbility;
            _abilityImpactLifecycle = abilityImpactLifecycle;
            _combatAbilityActivation = combatAbilityActivation;
            _combatAbilityHitRiders = combatAbilityHitRiders;
            _mimicryWitness = mimicryWitness;
        }

        /// <summary>
        /// Gives the queued weapon ability part this service as the listener that resolves a captured hit. A reload runs boot
        /// handlers that rerun before it adopts the carried state, so the list is full when the first captured hit arrives.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterQueuedWeaponAbilityHits()
        {
            _queuedWeaponAbility.RegisterQueuedWeaponAbilityHitListener(this);
        }

        /// <summary>
        /// When a player's weapon hits a target, if an ability is queued, that ability will be executed.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemHit)]
        public void ProcessQueuedWeaponAbility()
        {
            ResolveQueuedWeaponAbilityHit(OBJECT_SELF, GetSpellTargetObject(), GetSpellCastItem());
        }

        /// <summary>Shared native/scripted weapon-hit entry point; the reserved launcher owns the ability.</summary>
        public void ResolveQueuedWeaponAbilityHit(uint activator, uint target, uint item)
            => ResolveQueuedWeaponAbilityHitCore(activator, target, item, null, null, null);

        public void ResolveQueuedWeaponAbilityHitCore(uint activator, uint target, uint item,
            string expectedAbilityId, AbilityQueuedWeaponAttack expectedReservation, Action beforeImpact)
        {
            if (!GetIsObjectValid(activator)) return;
            if (expectedAbilityId != null && GetLocalString(activator, ActiveAbilityIdName) != expectedAbilityId) return;

            var targetLocation = GetLocation(target);

            if (expectedReservation != null &&
                (!_impactState.TryGetQueuedWeaponAttack(activator, out var currentReservation) ||
                 !ReferenceEquals(currentReservation, expectedReservation))) return;
            if (_impactState.TryGetQueuedWeaponAttack(activator, out var reservation))
            {
                if (reservation.Weapon != item &&
                    (reservation.Projectile == OBJECT_INVALID || reservation.Projectile != item))
                    return;

                // Ability damage and scaling come from the launcher, even when its projectile
                // delivered the callback. Another hand's item cannot consume this reservation.
                item = reservation.Weapon;
            }

            // If this method was triggered by our own armor (from getting hit), return.
            if (GetBaseItemType(item) == BaseItem.Armor) return;

            var activeAbilityEffectivePerkLevel = GetLocalInt(activator, ActiveAbilityEffectivePerkLevelName);

            if (!_queuedWeaponAbility.TryGetQueuedWeaponAbility(activator, out var abilityDetail))
                return;

            var activeWeaponAbility = (FeatType)GetLocalInt(activator, ActiveAbilityFeatIdName);
            if (!_combatQueries.CanItemTriggerWeaponAbility(item, abilityDetail.SkillType))
                return;

            beforeImpact?.Invoke();
            _activationSteps.HandleStealthBreaking(activator, abilityDetail);
            var impactEnded = false;
            using var recorderAttribution = _combatRecorder.BeginAbilityAttribution(activator, abilityDetail, activeWeaponAbility);
            try
            {
                _impactState.TryGetQueuedWeaponTraits(activator, out var weaponTraits);
                // Ranged item_on_hit arrives through ammunition. The reserved attack
                // weapon, rather than that projectile, owns this activation's budget.
                if (weaponTraits != null && reservation != null)
                    weaponTraits.PrimaryWeapon = reservation.Weapon;
                _abilityImpactLifecycle.BeginAbilityImpact(activator, abilityDetail, triggeringWeapon: item,
                    triggeringWeaponDamage: reservation?.TriggeringWeaponDamage,
                    triggeringWeaponDamageType: reservation?.TriggeringWeaponDamageType,
                    weaponTraits: weaponTraits);
                abilityDetail.ImpactAction?.Invoke(activator, target, activeAbilityEffectivePerkLevel, targetLocation);
                var summary = _abilityImpactLifecycle.EndAbilityImpact(activator);
                impactEnded = true;
                if (_combatRecorder.IsRecording)
                    _combatRecordAbility.RecordAbilityImpact(activator, target, targetLocation, abilityDetail, activeWeaponAbility, summary);
                _combatAbilityActivation.ApplyAbilityActivatedEffects(activator, target, activeWeaponAbility, abilityDetail, summary);
                _combatAbilityHitRiders.ApplyAbilityImpactEffects(activator, summary);

                if (!GetIsPC(activator))
                {
                    _mimicryWitness.OnCreatureAbilityUsed(activator, activeWeaponAbility);
                }
            }
            finally
            {
                if (!impactEnded)
                {
                    _abilityImpactLifecycle.AbortAbilityImpact(activator);
                }

                _queuedWeaponAbility.CompleteQueuedWeaponAbilityHit(activator, abilityDetail);
            }
        }
    }
}
