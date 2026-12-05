using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The check of a perk requirement whose rule needs a service above Character (the beast role needs the beast catalog, the quest
    /// the quest registry). The owner of that service registers it with
    /// <see cref="IPerkService.RegisterRequirementCheck"/> from a boot handler, so the perk service names neither
    /// service (the <c>IMusicReplacedListener</c> form). <see cref="Category"/> says which rule type the check answers.
    /// </summary>
    public interface IPerkRequirementCheck
    {
        /// <summary>The category of the rule this check answers.</summary>
        PerkRequirementCategory Category { get; }

        /// <summary>
        /// Checks the rule against a player's record and active beast; the same message as the live check, empty when met.
        /// </summary>
        string CheckRequirements(IPerkRequirement requirement, Player dbPlayer, Beast activeBeast);

        /// <summary>The text the rule shows in the Perks window.</summary>
        string GetRequirementText(IPerkRequirement requirement);
    }
}
