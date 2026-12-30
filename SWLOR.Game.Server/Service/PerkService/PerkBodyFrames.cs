using System.Linq;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Extension;

namespace SWLOR.Game.Server.Service.PerkService
{
    /// <summary>
    /// Which perks a body frame can ever take, so the Perks window lists only those.
    /// </summary>
    public static class PerkBodyFrames
    {
        /// <summary>
        /// Whether a character with the given body frame can ever take a perk: its line belongs to that body, and
        /// its first rank asks for no skill the body can never train. Dual Wield and Doublehand need hands (they ask
        /// for the humanoid Armor skill itself, not the astromech's Chassis), so an astromech is never offered them.
        /// </summary>
        public static bool IsOpenTo(PerkDetail perk, BodyFrame frame)
        {
            var category = perk.Category.GetAttribute<PerkCategoryType, PerkCategoryAttribute>();
            if (category != null && !category.BodyFrameRestriction.Allows(frame))
                return false;

            if (perk.PerkLevels.Count == 0)
                return true;

            return perk.PerkLevels
                .OrderBy(level => level.Key)
                .First().Value.Requirements
                .OfType<PerkRequirementSkill>()
                .All(requirement => requirement.CanBeMetBy(frame));
        }
    }
}
