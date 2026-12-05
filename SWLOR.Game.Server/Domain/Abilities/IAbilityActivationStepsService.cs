using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The steps every ability activation shares (part of the UsePerkFeat split). Static callers reach the container's instance
    /// through <c>GameServices.AbilityActivationSteps</c>.
    /// </summary>
    public interface IAbilityActivationStepsService
    {
        /// <summary>The target to resume attacking after the cast: a companion's authorized target, the queued attack target or the enmity target.</summary>
        uint GetResumeAttackTarget(uint activator, uint target, AbilityDetail ability);

        /// <summary>Clears the idle bonus snapshots the activation took.</summary>
        void ClearAbilityActivationIdleSnapshots(uint activator);

        /// <summary>Forgets the creature's current cast when it is the given activation.</summary>
        void ClearActiveAbilityActivation(uint activator, string activationId);

        /// <summary>Whether the target of a committed delayed impact is still a legal one.</summary>
        bool IsDelayedImpactTargetValid(uint activator, uint target, Location targetLocation, AbilityDetail ability);

        /// <summary>Schedules the attack resume after the delay.</summary>
        void ResumeAttackAfterDelay(uint activator, uint target, float delay, bool clearActions = true);

        /// <summary>Resumes the creature's attack through the registered listener; an empty list throws.</summary>
        void ResumeAttack(uint activator, uint target, bool clearActions = true);

        /// <summary>
        /// Registers who resumes a creature's attack. Registering the same listener twice keeps one entry; the list holds a service
        /// instance, so a reload rebuilds it through the boot handler that registers the listener.
        /// </summary>
        void RegisterAttackResumeListener(IAbilityAttackResumeListener listener);

        /// <summary>
        /// Registers who pays the activation requirements. The checker registers itself from a boot handler, because it reaches the
        /// combat services that reach the activation, which reaches these steps; a reload rebuilds the instance, so the handler runs again.
        /// </summary>
        void RegisterRequirementCheck(IAbilityRequirementCheckService check);

        /// <summary>Breaks stealth and invisibility effects if the ability is configured to do so.</summary>
        void HandleStealthBreaking(uint activator, AbilityDetail ability);

        /// <summary>Applies effects to the activator for each requirement.</summary>
        void ApplyRequirementEffects(uint activator, uint target, AbilityDetail ability, FeatType feat);

        /// <summary>Shows the telegraphs of the activation's targeting and returns their ids.</summary>
        List<string> DisplayActivationTargetingTelegraphs(uint activator, uint target, Location targetLocation, AbilityDetail ability, float activationDelay);

        /// <summary>Cancels the telegraphs of an activation.</summary>
        void CancelActivationTargetingTelegraphs(List<string> telegraphIds);
    }
}
