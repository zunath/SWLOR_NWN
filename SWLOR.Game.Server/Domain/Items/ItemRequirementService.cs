using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the perk, skill and stat use limits of an item, read against a creature's ranks. A part of <see cref="ItemService"/>.
    /// The perk and skill reads sit behind one-line <c>protected virtual</c> methods whose bodies are the original calls.
    /// </summary>
    public class ItemRequirementService : IItemRequirementService
    {
        private readonly IPerkService _perk;
        private readonly ISkillService _skill;

        public ItemRequirementService(IPerkService perk, ISkillService skill)
        {
            _perk = perk;
            _skill = skill;
        }

        public string GetCreatureItemUseError(uint creature, uint item,
            SkillType weaponSkillRequirementOverride = SkillType.Invalid)
        {
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                var type = GetItemPropertyType(ip);

                if (type == ItemPropertyType.UseLimitationPerk)
                {
                    var perkType = (PerkType)GetItemPropertySubType(ip);
                    var levelRequired = GetItemPropertyCostTableValue(ip);

                    if (perkType == PerkType.Invalid)
                        continue;

                    if (GetPerkLevel(creature, perkType) < levelRequired)
                    {
                        var perkName = GetPerkName(perkType);
                        return $"This item requires '{perkName}' level {levelRequired} to use.";
                    }
                }
                else if (type == ItemPropertyType.RequiresSkill)
                {
                    var skillType = (SkillType)GetItemPropertySubType(ip);
                    skillType = ResolveRequirementSkill(GetBaseItemType(item), skillType,
                        weaponSkillRequirementOverride == SkillType.TwinPistol);
                    var rankRequired = GetItemPropertyCostTableValue(ip);

                    if (GetCreatureSkillRank(creature, skillType) < rankRequired)
                    {
                        var skillName = GetSkillName(skillType);
                        return $"This item requires {skillName} rank {rankRequired} to use.";
                    }
                }
                else if (type == ItemPropertyType.RequiresStat)
                {
                    var abilityType = (AbilityType)GetItemPropertySubType(ip);
                    var statRequired = GetItemPropertyCostTableValue(ip);

                    if (CreaturePlugin.GetRawAbilityScore(creature, abilityType) < statRequired)
                    {
                        var abilityNameStrRef = StringToInt(Get2DAString("iprp_reqstat", "Name", (int)abilityType));
                        var abilityName = abilityNameStrRef == 0
                            ? abilityType.ToString()
                            : GetStringByStrRef(abilityNameStrRef);

                        return $"This item requires {abilityName} {statRequired} to use.";
                    }
                }
            }

            return string.Empty;
        }

        /// <summary>Only a paired main-hand pistol's stored Pistol requirement is reinterpreted.</summary>
        public SkillType ResolveRequirementSkill(BaseItem itemType, SkillType requirement, bool paired) =>
            paired && requirement == SkillType.Pistol && itemType is BaseItem.Pistol or BaseItem.Sling
                ? SkillType.TwinPistol
                : requirement;

        /// <summary>The creature's perk level (the perk service reads the database for a player).</summary>
        protected virtual int GetPerkLevel(uint creature, PerkType perkType)
        {
            return _perk.GetPerkLevel(creature, perkType);
        }

        /// <summary>The display name of a perk (the perk service keeps the catalog in a static dictionary).</summary>
        protected virtual string GetPerkName(PerkType perkType)
        {
            return _perk.GetPerkDetails(perkType).Name;
        }

        /// <summary>The creature's skill rank (the skill service reads the database for a player).</summary>
        protected virtual int GetCreatureSkillRank(uint creature, SkillType skillType)
        {
            return _skill.GetCreatureSkillRank(creature, skillType);
        }

        /// <summary>The display name of a skill (the skill service keeps the catalog in a static dictionary).</summary>
        protected virtual string GetSkillName(SkillType skillType)
        {
            return _skill.GetSkillDetails(skillType).Name;
        }
    }
}
