using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The checks of an ability's activation requirements (FP, stamina and item cost), a part of the ability service: the
    /// activation checks whether the requirements are met, and pays them after the ability starts. The rule types keep only their
    /// values (<see cref="IAbilityActivationRequirement"/>). Static callers reach the container's instance through
    /// <c>GameServices.AbilityRequirementCheck</c>.
    /// </summary>
    public interface IAbilityRequirementCheckService
    {
        /// <summary>
        /// Checks an activation requirement for a player. Returns an empty string when it is met, otherwise the message the
        /// player reads. Throws <see cref="System.ArgumentOutOfRangeException"/> for a rule type no case handles.
        /// </summary>
        string CheckRequirements(IAbilityActivationRequirement requirement, uint player, AbilityDetail ability = null);

        /// <summary>Pays an activation requirement after the ability starts (FP, stamina or the supply items).</summary>
        void AfterActivationAction(IAbilityActivationRequirement requirement, uint player, AbilityDetail ability = null);
    }
}
