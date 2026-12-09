using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the base item type groups, the weapon ability mappings and the item flags every domain reads (icons and
    /// economy flags are on <see cref="IItemDisplayService"/>, use limits on <see cref="IItemRequirementService"/>, equip
    /// rules on <see cref="IItemEquipService"/>, the registered item use actions on <see cref="IItemUseService"/> and the inventory and
    /// stack operations and the item property text on <see cref="IItemInventoryService"/>).
    /// </summary>
    public interface IItemService : IAttackWeaponTypes
    {
        /// <summary>
        /// When the module loads, the weapon ability mappings are loaded. The item definitions load just before, in
        /// <see cref="IItemUseService.CacheItemDefinitions"/>.
        /// </summary>
        void CacheData();

        /// <summary>
        /// Retrieves the ability type tied to a particular base item type for the purposes of damage calculation.
        /// If the base item does not have an associated ability type, AbilityType.Invalid will be returned.
        /// </summary>
        /// <param name="itemType">The item type</param>
        /// <returns>The ability type or AbilityType.Invalid if none is associated with the item.</returns>
        AbilityType GetWeaponDamageAbilityType(BaseItem itemType);

        /// <summary>
        /// Retrieves the ability type tied to a particular base item type for the purposes of accuracy calculation.
        /// If the base item does not have an associated ability type, AbilityType.Invalid will be returned.
        /// </summary>
        /// <param name="itemType">The item type</param>
        /// <returns>The ability type or AbilityType.Invalid if none is associated with the item.</returns>
        AbilityType GetWeaponAccuracyAbilityType(BaseItem itemType);

        /// <summary>
        /// Retrieves the list of weapon base item types.
        /// </summary>
        List<BaseItem> WeaponBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of armor base item types.
        /// </summary>
        List<BaseItem> ArmorBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of shield base item types.
        /// </summary>
        List<BaseItem> ShieldBaseItemTypes { get; }

        /// <summary>
        /// True when the item is valid and its base item type is one of the given types.
        /// </summary>
        bool IsBaseItemType(uint item, IReadOnlyCollection<BaseItem> baseItemTypes);

        /// <summary>Weapons whose two striking ends share one equipped item.</summary>
        bool IsDoubleWeaponType(BaseItem baseItem);

        /// <summary>
        /// True when the native item exists and its base item type is one of the given types.
        /// </summary>
        bool IsBaseItemType(global::NWN.Native.API.CNWSItem item, IReadOnlyCollection<BaseItem> baseItemTypes);

        /// <summary>
        /// Retrieves the list of Vibroblade base item types.
        /// </summary>
        List<BaseItem> VibrobladeBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Vibroknife base item types.
        /// </summary>
        List<BaseItem> VibroknifeBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Lightsaber base item types.
        /// </summary>
        List<BaseItem> LightsaberBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Heavy Vibroblade base item types.
        /// </summary>
        List<BaseItem> HeavyVibrobladeBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Spear base item types.
        /// </summary>
        List<BaseItem> SpearBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Twin Blade base item types.
        /// </summary>
        List<BaseItem> TwinBladeBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Saberstaff base item types.
        /// </summary>
        List<BaseItem> SaberstaffBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of base item types restricted to Force Sensitive characters.
        /// </summary>
        List<BaseItem> ForceSensitiveWeaponBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Katar base item types.
        /// </summary>
        List<BaseItem> KatarBaseItemTypes { get; }

        /// <summary>Equipped hand-to-hand weapons. Armor-slot gloves remain armor.</summary>
        List<BaseItem> PowerGloveBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Staff base item types.
        /// </summary>
        List<BaseItem> StaffBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Pistol base item types.
        /// </summary>
        List<BaseItem> PistolBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Throwing Weapon base item types.
        /// </summary>
        List<BaseItem> ThrowingWeaponBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Rifle base item types.
        /// </summary>
        List<BaseItem> RifleBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of one-hand melee weapon base item types.
        /// These are physical equip categories, not skill categories.
        /// </summary>
        List<BaseItem> OneHandedMeleeItemTypes { get; }

        /// <summary>
        /// Retrieves the list of two-handed melee weapon base item types.
        /// These are physical equip categories, not skill categories.
        /// </summary>
        List<BaseItem> TwoHandedMeleeItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Creature base item types.
        /// </summary>
        List<BaseItem> CreatureBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Droid base item types.
        /// These are items which require the Use Limitation Race: Droid item property in order to be equipped by a Droid.
        /// </summary>
        List<BaseItem> DroidBaseItemTypes { get; }

        /// <summary>
        /// Returns the cumulative DMG value on a given item.
        /// A minimum of 1 is always returned.
        /// No checks for item type are made in this method.
        /// </summary>
        /// <param name="item">The item to check.</param>
        /// <returns>The DMG rating, or 1 if not found.</returns>
        int GetDMG(uint item);

        /// <summary>
        /// Returns true if <see cref="PlayerProducedItemVariable"/> is set (e.g. crafting stamped the item).
        /// </summary>
        bool IsPlayerProducedItem(uint item);
    }
}
