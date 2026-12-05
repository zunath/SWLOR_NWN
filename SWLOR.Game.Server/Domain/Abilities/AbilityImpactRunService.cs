using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The impact of an ability and its sound (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat</c> unchanged: the impact's sound, its lifecycle, the completion effects and the release of the impact's tracking and stamina context.
    /// </summary>
    public class AbilityImpactRunService : IAbilityImpactRunService
    {
        private readonly ICombatRecorderService _combatRecorder;
        private readonly IStealthService _stealth;
        private readonly IAbilityImpactLifecycleService _abilityImpactLifecycle;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly ICombatAbilityActivationService _combatAbilityActivation;
        private readonly ICombatAbilityHitRidersService _combatAbilityHitRiders;
        private readonly IMimicryWitnessService _mimicryWitness;
        private readonly ICombatResourcesService _combatResources;
        private readonly IMeleeTechniqueService _meleeTechnique;

        public AbilityImpactRunService(
            ICombatRecorderService combatRecorder,
            IStealthService stealth,
            IAbilityImpactLifecycleService abilityImpactLifecycle,
            ICombatRecordAbilityService combatRecordAbility,
            ICombatAbilityActivationService combatAbilityActivation,
            ICombatAbilityHitRidersService combatAbilityHitRiders,
            IMimicryWitnessService mimicryWitness,
            ICombatResourcesService combatResources,
            IMeleeTechniqueService meleeTechnique)
        {
            _combatRecorder = combatRecorder;
            _stealth = stealth;
            _abilityImpactLifecycle = abilityImpactLifecycle;
            _combatRecordAbility = combatRecordAbility;
            _combatAbilityActivation = combatAbilityActivation;
            _combatAbilityHitRiders = combatAbilityHitRiders;
            _mimicryWitness = mimicryWitness;
            _combatResources = combatResources;
            _meleeTechnique = meleeTechnique;
        }

        public void PlayAbilitySound(uint activator, string soundResref)
        {
            if (!GetIsObjectValid(activator) ||
                string.IsNullOrWhiteSpace(soundResref))
            {
                return;
            }

            // PlaySound is queued as an action on the activator, so it is dropped by the
            // ClearAllActions/animation/attack-resume actions around an ability. Send the
            // sound straight to each nearby player instead.
            const float HearingRange = 30f;

            if (GetIsPC(activator))
                PlayerPlugin.PlaySound(activator, soundResref, activator);

            // A hidden activator hears its own ability; nobody nearby does.
            if (_stealth.IsConcealed(activator))
                return;

            var nth = 1;
            var nearby = GetNearestCreature(CreatureType.PlayerCharacter, 1, activator, nth);
            while (GetIsObjectValid(nearby) && GetDistanceBetween(activator, nearby) <= HearingRange)
            {
                if (nearby != activator)
                    PlayerPlugin.PlaySound(nearby, soundResref, activator);

                nth++;
                nearby = GetNearestCreature(CreatureType.PlayerCharacter, 1, activator, nth);
            }
        }

        /// <summary>
        /// Runs an ability's impact with its activation-marker snapshots, applies completion
        /// effects, and releases impact tracking and stamina context even if execution fails.
        /// </summary>
        public void ExecuteAbilityImpact(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation,
            IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs = null,
            WeaponAbilityTraitActivation weaponTraits = null)
        {
            var impactEnded = false;
            using var recorderAttribution = _combatRecorder.BeginAbilityAttribution(activator, ability, feat);
            try
            {
                PlayAbilitySound(activator, ability.ImpactSound);
                _abilityImpactLifecycle.BeginAbilityImpact(
                    activator,
                    ability,
                    activationAreaTelegraphs: activationAreaTelegraphs, weaponTraits: weaponTraits);
                ability.ImpactAction?.Invoke(activator, target, ability.AbilityLevel, targetLocation);
                var summary = _abilityImpactLifecycle.EndAbilityImpact(activator);
                impactEnded = true;
                if (_combatRecorder.IsRecording)
                    _combatRecordAbility.RecordAbilityImpact(activator, target, targetLocation, ability, feat, summary);

                _combatAbilityActivation.ApplyAbilityActivatedEffects(activator, target, feat, ability, summary);
                _combatAbilityHitRiders.ApplyAbilityImpactEffects(activator, summary);

                if (!GetIsPC(activator))
                {
                    _mimicryWitness.OnCreatureAbilityUsed(activator, feat);
                }
            }
            finally
            {
                if (!impactEnded)
                {
                    _abilityImpactLifecycle.AbortAbilityImpact(activator);
                }

                _combatResources.CompleteAbilityStaminaCostContext(activator, ability);
                _meleeTechnique.AbortActivation(activator);
            }
        }
    }
}
