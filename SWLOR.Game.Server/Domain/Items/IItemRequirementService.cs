using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the perk, skill and stat use limits of an item, read against a creature's ranks.
    /// </summary>
    public interface IItemRequirementService
    {
        /// <summary>
        /// The reason a creature may not use an item (the first unmet perk, skill or stat limitation), or an empty string when it may. Pass SkillType.TwinPistol to check a paired main-hand pistol against the Twin Pistol rank.
        /// </summary>
        string GetCreatureItemUseError(uint creature, uint item, SkillType weaponSkillRequirementOverride = SkillType.Invalid);

        /// <summary>Only a paired main-hand pistol's stored Pistol requirement is reinterpreted.</summary>
        SkillType ResolveRequirementSkill(BaseItem itemType, SkillType requirement, bool paired);
    }
}
