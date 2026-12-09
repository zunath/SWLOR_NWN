using System.Linq;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Domain.Items.ItemService;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the icons the UIs draw for an item, the economy flags that hide NPC and internal items from players, and whether
    /// an item is a legacy item. A part of <see cref="ItemService"/>; it also answers the item cache's questions
    /// (<see cref="SWLOR.Game.Server.Domain.Foundation.IItemCacheInfo"/>).
    /// </summary>
    public class ItemDisplayService : IItemDisplayService
    {
        /// <summary>
        /// The icon used when no valid icon resource can be resolved for an item. Prevents the
        /// red "missing texture" X from appearing in NUI item lists.
        /// </summary>
        private const string GenericItemIconResref = "iit_smlmisc_001";

        /// <summary>
        /// Determines whether an icon resource actually exists (as either a TGA or DDS texture).
        /// NUI renders a red X for missing textures, so icon resrefs must be verified before use.
        /// </summary>
        /// <param name="resref">The icon resref to check.</param>
        /// <returns>true if the resource exists, false otherwise.</returns>
        private bool IconResourceExists(string resref)
        {
            if (string.IsNullOrWhiteSpace(resref))
                return false;

            return ResManGetAliasFor(resref, ResType.TGA) != string.Empty ||
                   ResManGetAliasFor(resref, ResType.DDS) != string.Empty;
        }

        /// <summary>
        /// Retrieves the icon used on the UIs. Every returned resref is verified to exist as a
        /// texture; unresolvable icons fall back to the base item's default icon and finally to
        /// a generic icon so NUI never renders a red missing-texture X.
        /// </summary>
        /// <param name="item">The item to retrieve the icon for.</param>
        /// <returns>A resref of the icon to use.</returns>
        public string GetIconResref(uint item)
        {
            return ResolveIconResref(item, out _);
        }

        /// <summary>
        /// Retrieves the icon layers to draw on top of each other, bottom first. Three-part weapons such as
        /// lightsabers have one icon per model part, and their base icon shows only the bottom part; every other
        /// item has a single layer, the same as <see cref="GetIconResref"/>.
        /// </summary>
        /// <param name="item">The item to retrieve the icon layers for.</param>
        /// <returns>The bottom, middle and top icons of a three-part weapon, otherwise the single icon.</returns>
        public string[] GetIconLayers(uint item)
        {
            var baseItem = GetBaseItemType(item);
            if (Get2DAString("baseitems", "ModelType", (int)baseItem) == "2")
            {
                // Part icons follow the engine's i<ItemClass>_<part>_<number> convention, which can differ from
                // DefaultIcon. A part's number is its model followed by its color digit, e.g. model 2 color 1 is _021.
                var itemClass = Get2DAString("baseitems", "ItemClass", (int)baseItem);
                var prefix = string.IsNullOrEmpty(itemClass) ? string.Empty : "i" + itemClass;
                var layers = new[] { "b", "m", "t" }
                    .Select((part, index) =>
                    {
                        var number = GetItemAppearance(item, ItemAppearanceType.WeaponModel, index) * 10 +
                                     GetItemAppearance(item, ItemAppearanceType.WeaponColor, index);
                        return $"{prefix}_{part}_{number:000}".ToLower();
                    })
                    .ToArray();
                if (!string.IsNullOrEmpty(prefix) && layers.All(IconResourceExists))
                    return layers;
            }

            return new[] { GetIconResref(item) };
        }

        /// <summary>
        /// Determines whether an item has a real inventory icon, as opposed to falling back to the
        /// generic placeholder icon. Items with no real icon are almost always internal, prop, or
        /// creature items that should not appear on player-facing economy surfaces.
        /// </summary>
        /// <param name="item">The item to check.</param>
        /// <returns>true if a real icon resource resolved, false if the generic fallback was used.</returns>
        public bool HasInventoryIcon(uint item)
        {
            ResolveIconResref(item, out var hasRealIcon);
            return hasRealIcon;
        }

        /// <summary>
        /// Determines whether an item should be hidden from player-facing economy surfaces (contract
        /// objective search, and any future market-style blueprint pickers). Combines creature base
        /// types, the reserved NPC name prefixes, an explicit blueprint opt-out flag, and the absence
        /// of a real inventory icon. This is the single source of truth; callers must not re-derive it.
        /// </summary>
        /// <param name="item">The item to classify.</param>
        /// <returns>true if the item is NPC/creature/internal and should not be shown to players.</returns>
        public bool IsEconomyRestricted(uint item)
        {
            var baseItem = GetBaseItemType(item);
            var name = GetName(item);
            var noEconomy = GetLocalInt(item, NoEconomyVariable) == 1;
            if (IsEconomyRestricted(baseItem, name, noEconomy, hasInventoryIcon: true))
                return true;

            return !HasInventoryIcon(item);
        }

        /// <summary>
        /// Data-only form of the shared economy classifier. Builder tools use this overload while
        /// inspecting UTI data that has not been instantiated by the game engine.
        /// </summary>
        public bool IsEconomyRestricted(
            BaseItem baseItem,
            string name,
            bool noEconomy,
            bool hasInventoryIcon)
        {
            return EconomyRestriction.IsRestricted(baseItem, name, noEconomy, hasInventoryIcon);
        }

        /// <summary>
        /// The name-based portion of <see cref="IsEconomyRestricted"/>, split out so it can be unit
        /// tested without spawning an item. A blank name denotes an internal/unfinished blueprint.
        /// </summary>
        /// <param name="name">The item's display name.</param>
        /// <returns>true if the name marks the item as NPC-only or internal.</returns>
        public bool IsEconomyRestrictedName(string name)
        {
            return EconomyRestriction.IsRestrictedName(name);
        }

        private string ResolveIconResref(uint item, out bool hasRealIcon)
        {
            hasRealIcon = true;
            var baseItem = GetBaseItemType(item);

            if (baseItem == BaseItem.Cloak) // Cloaks use PLTs so their default icon doesn't really work
            {
                if (IconResourceExists("iit_cloak"))
                    return "iit_cloak";
            }
            else if (baseItem == BaseItem.SpellScroll || baseItem == BaseItem.EnchantedScroll)
            {// Scrolls get their icon from the cast spell property
                if (GetItemHasItemProperty(item, ItemPropertyType.CastSpell))
                {
                    for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
                    {
                        if (GetItemPropertyType(ip) == ItemPropertyType.CastSpell)
                        {
                            var spellIcon = Get2DAString("iprp_spells", "Icon", GetItemPropertySubType(ip));
                            if (IconResourceExists(spellIcon))
                                return spellIcon;
                        }
                    }
                }
            }
            else if (Get2DAString("baseitems", "ModelType", (int)baseItem) == "0")
            {// Create the icon resref for simple modeltype items
                var sSimpleModelId = GetItemAppearance(item, ItemAppearanceType.SimpleModel, 0).ToString();
                while (GetStringLength(sSimpleModelId) < 3)
                {
                    sSimpleModelId = "0" + sSimpleModelId;
                }

                // The engine convention for simple-model icons is i<ItemClass>_<model>. This covers
                // custom base items (e.g. DNA, essences) whose DefaultIcon is just iinvalid_2x2.
                var itemClass = Get2DAString("baseitems", "ItemClass", (int)baseItem);
                var classIcon = ("i" + itemClass + "_" + sSimpleModelId).ToLower();
                if (IconResourceExists(classIcon))
                    return classIcon;

                var sDefaultIcon = Get2DAString("baseitems", "DefaultIcon", (int)baseItem);
                switch (baseItem)
                {
                    case BaseItem.MiscSmall:
                    case BaseItem.MiscellaneousSmallStackable:
                    case BaseItem.CraftMaterialSmall:
                        sDefaultIcon = "iit_smlmisc_" + sSimpleModelId;
                        break;
                    case BaseItem.MiscMedium:
                    case BaseItem.MiscMediumStackable:
                    case BaseItem.CraftMaterialMedium:
                    case BaseItem.CraftBase:
                        sDefaultIcon = "iit_midmisc_" + sSimpleModelId;
                        break;
                    case BaseItem.MiscLarge:
                        sDefaultIcon = "iit_talmisc_" + sSimpleModelId;
                        break;
                    case BaseItem.MiscThin:
                    case BaseItem.MiscellaneousThinStackable:
                        sDefaultIcon = "iit_thnmisc_" + sSimpleModelId;
                        break;
                }

                var nLength = GetStringLength(sDefaultIcon);
                if (GetSubString(sDefaultIcon, nLength - 4, 1) == "_")// Some items have a default icon of xx_yyy_001, we strip the last 4 symbols if that is the case
                    sDefaultIcon = GetStringLeft(sDefaultIcon, nLength - 4);
                var sIcon = sDefaultIcon + "_" + sSimpleModelId;
                if (IconResourceExists(sIcon))
                    return sIcon;
            }

            // For everything else use the item's default icon, verified to exist. The iinvalid
            // placeholder icons render as a red X, so they are never acceptable even though the
            // texture technically exists.
            var defaultIcon = Get2DAString("baseitems", "DefaultIcon", (int)baseItem);
            if (!defaultIcon.StartsWith("iinvalid"))
            {
                if (IconResourceExists(defaultIcon))
                    return defaultIcon;

                // Some default icons are stored with a _XXX variant suffix even though the 2DA omits it.
                if (IconResourceExists(defaultIcon + "_001"))
                    return defaultIcon + "_001";
            }

            hasRealIcon = false;
            return GenericItemIconResref;
        }

        /// <summary>
        /// Determines if an item is a legacy item.
        /// </summary>
        /// <param name="item">The item to check.</param>
        /// <returns>true if item is legacy, false otherwise</returns>
        public bool IsLegacyItem(uint item)
        {
            return GetTag(item) == "LEGACY_ITEM";
        }
    }
}
