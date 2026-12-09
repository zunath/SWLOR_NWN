using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// What examining a ship or a ship module item shows (a part of <c>Space</c>): a module's description added to the item's and
    /// the perks a module or a ship requires added as item properties. The ship and module catalog comes from the stay part
    /// (<c>ISpaceService</c>).
    /// </summary>
    public class SpaceExamineService : ISpaceExamineService
    {
        private readonly ISpaceService _space;

        public SpaceExamineService(ISpaceService space)
        {
            _space = space;
        }

        /// <summary>
        /// When a ship module item is examined,
        /// append the configured description to the item's description and add prerequisite perk item properties.
        /// </summary>
        [NWNEventHandler(ScriptName.OnExamineObjectBefore)]
        public void ExamineShipModuleItem()
        {
            ApplyShipModuleExamineDetails(StringToObject(EventsPlugin.GetEventData("EXAMINEE_OBJECT_ID")));
        }

        /// <summary>
        /// Applies ship and ship module examine details to an item.
        /// </summary>
        public void ApplyExamineDetails(uint item)
        {
            ApplyShipModuleExamineDetails(item);
            ApplyShipExamineDetails(item);
        }

        /// <summary>
        /// Combines an item's authored description with its ship module description. An item with no
        /// authored description reports its base item's placeholder text, which is dropped.
        /// </summary>
        public string BuildShipModuleDescription(string originalDescription, string baseItemDescription, string moduleDescription)
        {
            var original = originalDescription?.Trim() ?? string.Empty;
            if (original.Length == 0 || original == (baseItemDescription?.Trim() ?? string.Empty))
                return moduleDescription;

            return $"{original}\n{moduleDescription}";
        }

        private void ApplyShipModuleExamineDetails(uint item)
        {
            // Must be an item
            if (GetObjectType(item) != ObjectType.Item) return;

            // Tag must be registered with the system.
            var itemTag = GetTag(item);
            if (!_space.IsRegisteredShipModule(itemTag)) return;

            var moduleDetail = _space.GetShipModuleDetailByItemTag(itemTag);

            // A description must have been set.
            if (string.IsNullOrWhiteSpace(moduleDetail.Description)) return;

            // Append the ship module's description to the item's description.
            var baseItemDescription = GetStringByStrRef(StringToInt(Get2DAString("baseitems", "Description", (int)GetBaseItemType(item))));
            SetDescription(item, BuildShipModuleDescription(GetDescription(item, true), baseItemDescription, moduleDetail.Description));

            // Apply item properties defined in code.
            foreach (var (perkType, level) in moduleDetail.RequiredPerks)
            {
                var ip = ItemPropertyCustom(ItemPropertyType.UseLimitationPerk, (int)perkType, level);
                BiowareXP2.IPSafeAddItemProperty(item, ip, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, false);
            }
        }

        /// <summary>
        /// When a ship item is examined, add the prerequisite perk item properties.
        /// </summary>
        [NWNEventHandler(ScriptName.OnExamineObjectBefore)]
        public void ExamineShipItem()
        {
            ApplyShipExamineDetails(StringToObject(EventsPlugin.GetEventData("EXAMINEE_OBJECT_ID")));
        }

        private void ApplyShipExamineDetails(uint item)
        {
            // Must be an item
            if (GetObjectType(item) != ObjectType.Item) return;

            // Tag must be registered with the system.
            var itemTag = GetTag(item);
            if (!_space.IsRegisteredShip(itemTag)) return;
            var shipDetail = _space.GetShipDetailByItemTag(itemTag);

            foreach (var (perkType, level) in shipDetail.RequiredPerks)
            {
                var ip = ItemPropertyCustom(ItemPropertyType.UseLimitationPerk, (int)perkType, level);
                BiowareXP2.IPSafeAddItemProperty(item, ip, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, false);
            }
        }
    }
}
