using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;

namespace SWLOR.Game.Server.Service.PerkService
{
    public interface IPerkRequirement
    {
        string CheckRequirements(uint player);

        /// <summary>
        /// Checks the requirement against a player's record and active beast instead of the live character,
        /// for saved characters upgraded outside the engine. Returns the same message as the live check.
        /// </summary>
        string CheckRequirements(Player dbPlayer, Beast activeBeast);
        string RequirementText { get; }

        /// <summary>
        /// The requirement as a character with the given body frame meets it. Only skill requirements differ:
        /// an astromech reads Chassis where a humanoid reads Armor.
        /// </summary>
        string GetRequirementText(BodyFrame frame) => RequirementText;
        PerkRequirementCategory Category { get; }
    }

}
