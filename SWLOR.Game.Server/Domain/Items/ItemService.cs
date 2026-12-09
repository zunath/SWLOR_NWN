using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the base item type groups, the weapon ability mappings and the item flags every domain reads (icons and economy flags are on
    /// <see cref="ItemDisplayService"/>, use limits on <see cref="ItemRequirementService"/>, equip rules on
    /// <see cref="ItemEquipService"/>, the registered item use actions on <see cref="ItemUseService"/> and the inventory and stack
    /// operations and the item property text on <see cref="ItemInventoryService"/>). The weapon ability mappings and
    /// the base item type groups are this instance's state.
    /// </summary>
    public class ItemService : IItemService
    {
        public ItemService()
        {
            _attackWeaponBaseItems = new(_meleeStatMappedBaseItems.Concat(_rangedStatMappedBaseItems));
            ForceSensitiveWeaponBaseItemTypes = LightsaberBaseItemTypes
                .Concat(SaberstaffBaseItemTypes)
                .ToList();
        }

        /// <summary>
        /// NWN local bool: set to true on crafted output so collect objectives can require player-made items.
        /// </summary>
        public const string PlayerProducedItemVariable = "PLAYER_PRODUCED_ITEM";

        /// <summary>The message shown when an item cannot be returned because the player's inventory is full.</summary>
        public const string InventoryFullMessage = "Your inventory is full. Make room and try again.";

        /// <summary>The inventory-full message for window labels too narrow for the full one.</summary>
        public const string InventoryFullShortMessage = "Your inventory is full.";

        /// <summary>The message shown when a closing window keeps the items that did not fit until it is opened again.</summary>
        public const string ItemsHeldMessage = "Your inventory is full. Items that did not fit stay at the station; open it again after making room.";

        private readonly Dictionary<BaseItem, AbilityType> _itemToDamageAbilityMapping = new();
        private readonly Dictionary<BaseItem, AbilityType> _itemToAccuracyAbilityMapping = new();
        private readonly IReadOnlyList<BaseItem> _meleeStatMappedBaseItems = new[]
        {
            BaseItem.BastardSword,
            BaseItem.BattleAxe,
            BaseItem.Dagger,
            BaseItem.HandAxe,
            BaseItem.Kama,
            BaseItem.Katana,
            BaseItem.Kukri,
            BaseItem.LightFlail,
            BaseItem.LightHammer,
            BaseItem.LightMace,
            BaseItem.Longsword,
            BaseItem.MorningStar,
            BaseItem.Rapier,
            BaseItem.Scimitar,
            BaseItem.ShortSword,
            BaseItem.Sickle,
            BaseItem.Whip,
            BaseItem.Lightsaber,
            BaseItem.Electroblade,
            BaseItem.DireMace,
            BaseItem.DwarvenWarAxe,
            BaseItem.GreatAxe,
            BaseItem.GreatSword,
            BaseItem.Halberd,
            BaseItem.HeavyFlail,
            BaseItem.Scythe,
            BaseItem.Trident,
            BaseItem.WarHammer,
            BaseItem.ShortSpear,
            BaseItem.TwoBladedSword,
            BaseItem.DoubleAxe,
            BaseItem.Saberstaff,
            BaseItem.TwinElectroBlade,
            BaseItem.Club,
            BaseItem.Bracer,
            BaseItem.Gloves,
            BaseItem.QuarterStaff,
            BaseItem.Katar,
            BaseItem.PowerGlove,
            BaseItem.CreatureBludgeonWeapon,
            BaseItem.CreaturePierceWeapon,
            BaseItem.CreatureSlashPierceWeapon,
            BaseItem.CreatureSlashWeapon,
        };
        private readonly IReadOnlyList<BaseItem> _rangedStatMappedBaseItems = new[]
        {
            BaseItem.Cannon,
            BaseItem.Rifle,
            BaseItem.Longbow,
            BaseItem.Pistol,
            BaseItem.LegacyPistol,
            BaseItem.Arrow,
            BaseItem.Bolt,
            BaseItem.Bullet,
            BaseItem.Sling,
            BaseItem.CompanionPistol,
            BaseItem.Grenade,
            BaseItem.Shuriken,
            BaseItem.ThrowingAxe,
            BaseItem.Dart,
        };
        // Available before module cache loading, unlike the ability mapping dictionaries.
        private readonly HashSet<BaseItem> _attackWeaponBaseItems;

        /// <summary>
        /// When the module loads, the weapon ability mappings are loaded. The item definitions load just before, in
        /// <see cref="IItemUseService.CacheItemDefinitions"/>.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void CacheData()
        {
            LoadItemToDamageStatMapping();
            LoadItemToAccuracyStatMapping();
        }

        private void LoadItemToDamageStatMapping()
        {
            foreach (var itemType in _meleeStatMappedBaseItems)
            {
                _itemToDamageAbilityMapping[itemType] = AbilityType.Might;
            }

            foreach (var itemType in _rangedStatMappedBaseItems)
            {
                _itemToDamageAbilityMapping[itemType] = AbilityType.Perception;
            }

            Console.WriteLine($"Loaded {_itemToDamageAbilityMapping.Count} item to damage ability mappings.");
        }

        private void LoadItemToAccuracyStatMapping()
        {
            foreach (var itemType in _meleeStatMappedBaseItems)
            {
                _itemToAccuracyAbilityMapping[itemType] = AbilityType.Perception;
            }

            foreach (var itemType in _rangedStatMappedBaseItems)
            {
                _itemToAccuracyAbilityMapping[itemType] = AbilityType.Agility;
            }

            Console.WriteLine($"Loaded {_itemToAccuracyAbilityMapping.Count} item to accuracy ability mappings.");
        }

        /// <summary>
        /// Retrieves the ability type tied to a particular base item type for the purposes of damage calculation.
        /// If the base item does not have an associated ability type, AbilityType.Invalid will be returned.
        /// </summary>
        /// <param name="itemType">The item type</param>
        /// <returns>The ability type or AbilityType.Invalid if none is associated with the item.</returns>
        public AbilityType GetWeaponDamageAbilityType(BaseItem itemType)
        {
            return !_itemToDamageAbilityMapping.ContainsKey(itemType)
                ? AbilityType.Invalid
                : _itemToDamageAbilityMapping[itemType];
        }

        /// <summary>
        /// Retrieves the ability type tied to a particular base item type for the purposes of accuracy calculation.
        /// If the base item does not have an associated ability type, AbilityType.Invalid will be returned.
        /// </summary>
        /// <param name="itemType">The item type</param>
        /// <returns>The ability type or AbilityType.Invalid if none is associated with the item.</returns>
        public AbilityType GetWeaponAccuracyAbilityType(BaseItem itemType)
        {
            return !_itemToAccuracyAbilityMapping.ContainsKey(itemType)
                ? AbilityType.Invalid
                : _itemToAccuracyAbilityMapping[itemType];
        }

        /// <summary>
        /// Retrieves the list of weapon base item types.
        /// </summary>
        public List<BaseItem> WeaponBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.BastardSword,
            BaseItem.Longsword,
            BaseItem.Katana,
            BaseItem.Scimitar,
            BaseItem.BattleAxe,
            BaseItem.Dagger,
            BaseItem.Rapier,
            BaseItem.ShortSword,
            BaseItem.Kukri,
            BaseItem.Sickle,
            BaseItem.Whip,
            BaseItem.HandAxe,
            BaseItem.Lightsaber,
            BaseItem.Electroblade,
            BaseItem.GreatAxe,
            BaseItem.GreatSword,
            BaseItem.DwarvenWarAxe,
            BaseItem.Halberd,
            BaseItem.Scythe,
            BaseItem.ShortSpear,
            BaseItem.Trident,
            BaseItem.DoubleAxe,
            BaseItem.TwoBladedSword,
            BaseItem.Saberstaff,
            BaseItem.TwinElectroBlade,
            BaseItem.Katar,
            BaseItem.PowerGlove,
            BaseItem.QuarterStaff,
            BaseItem.LightMace,
            BaseItem.Pistol,
            BaseItem.LegacyPistol,
            BaseItem.Sling,
            BaseItem.CompanionPistol,
            BaseItem.ThrowingAxe,
            BaseItem.Shuriken,
            BaseItem.Dart,
            BaseItem.Cannon,
            BaseItem.Longbow,
            BaseItem.Rifle,
        };

        /// <summary>
        /// Retrieves the list of armor base item types.
        /// </summary>
        public List<BaseItem> ArmorBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Armor,
            BaseItem.Helmet,
            BaseItem.Cloak,
            BaseItem.Belt,
            BaseItem.Amulet,
            BaseItem.Boots,
            BaseItem.LargeShield,
            BaseItem.SmallShield,
            BaseItem.TowerShield,
            BaseItem.Gloves,
            BaseItem.Bracer,
            BaseItem.Ring
        };

        /// <summary>
        /// Retrieves the list of shield base item types.
        /// </summary>
        public List<BaseItem> ShieldBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.LargeShield,
            BaseItem.SmallShield,
            BaseItem.TowerShield
        };

        public bool IsBaseItemType(uint item, IReadOnlyCollection<BaseItem> baseItemTypes)
        {
            return GetIsObjectValid(item) && baseItemTypes.Contains(GetBaseItemType(item));
        }

        /// <summary>Includes every weapon profile read by combat, including natural weapons and unarmed gear.</summary>
        public bool IsAttackWeaponType(BaseItem baseItem)
        {
            return _attackWeaponBaseItems.Contains(baseItem);
        }

        /// <summary>Weapons whose two striking ends share one equipped item.</summary>
        public bool IsDoubleWeaponType(BaseItem baseItem)
        {
            return TwinBladeBaseItemTypes.Contains(baseItem) || SaberstaffBaseItemTypes.Contains(baseItem);
        }

        public bool IsBaseItemType(global::NWN.Native.API.CNWSItem item, IReadOnlyCollection<BaseItem> baseItemTypes)
        {
            return item != null && baseItemTypes.Contains((BaseItem)item.m_nBaseItem);
        }

        /// <summary>
        /// Retrieves the list of Vibroblade base item types.
        /// </summary>
        public List<BaseItem> VibrobladeBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.BastardSword,
            BaseItem.Longsword,
            BaseItem.Katana,
            BaseItem.Scimitar,
            BaseItem.BattleAxe
        };

        /// <summary>
        /// Retrieves the list of Vibroknife base item types.
        /// </summary>
        public List<BaseItem> VibroknifeBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Dagger,
            BaseItem.Rapier,
            BaseItem.ShortSword,
            BaseItem.Kukri,
            BaseItem.Sickle,
            BaseItem.Whip,
            BaseItem.HandAxe,
        };

        /// <summary>
        /// Retrieves the list of Lightsaber base item types.
        /// </summary>
        public List<BaseItem> LightsaberBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Lightsaber,
            BaseItem.Electroblade
        };

        /// <summary>
        /// Retrieves the list of Heavy Vibroblade base item types.
        /// </summary>
        public List<BaseItem> HeavyVibrobladeBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.DireMace,
            BaseItem.GreatAxe,
            BaseItem.GreatSword,
            BaseItem.DwarvenWarAxe,
            BaseItem.HeavyFlail,
            BaseItem.WarHammer
        };

        /// <summary>
        /// Retrieves the list of Spear base item types.
        /// </summary>
        public List<BaseItem> SpearBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Halberd,
            BaseItem.Scythe,
            BaseItem.ShortSpear,
            BaseItem.Trident
        };

        /// <summary>
        /// Retrieves the list of Twin Blade base item types.
        /// </summary>
        public List<BaseItem> TwinBladeBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.DoubleAxe,
            BaseItem.TwoBladedSword
        };

        /// <summary>
        /// Retrieves the list of Saberstaff base item types.
        /// </summary>
        public List<BaseItem> SaberstaffBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Saberstaff,
            BaseItem.TwinElectroBlade
        };

        /// <summary>
        /// Retrieves the list of base item types restricted to Force Sensitive characters.
        /// </summary>
        public List<BaseItem> ForceSensitiveWeaponBaseItemTypes { get; }

        /// <summary>
        /// Retrieves the list of Katar base item types.
        /// </summary>
        public List<BaseItem> KatarBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Katar
        };

        /// <summary>Equipped hand-to-hand weapons. Armor-slot gloves remain armor.</summary>
        public List<BaseItem> PowerGloveBaseItemTypes { get; } = new()
        {
            BaseItem.PowerGlove
        };

        /// <summary>
        /// Retrieves the list of Staff base item types.
        /// </summary>
        public List<BaseItem> StaffBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.QuarterStaff,
            BaseItem.LightMace,
            BaseItem.Club,
            BaseItem.MorningStar,
            BaseItem.LightFlail,
            BaseItem.LightHammer
        };

        /// <summary>
        /// Retrieves the list of Pistol base item types.
        /// </summary>
        public List<BaseItem> PistolBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Pistol,
            BaseItem.LegacyPistol,
            BaseItem.Sling
        };

        /// <summary>
        /// Retrieves the list of Throwing Weapon base item types.
        /// </summary>
        public List<BaseItem> ThrowingWeaponBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.ThrowingAxe,
            BaseItem.Shuriken,
            BaseItem.Dart
        };

        /// <summary>
        /// Retrieves the list of Rifle base item types.
        /// </summary>
        public List<BaseItem> RifleBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.Longbow,
            BaseItem.Rifle,
            BaseItem.Cannon
        };

        /// <summary>
        /// Retrieves the list of one-hand melee weapon base item types.
        /// These are physical equip categories, not skill categories.
        /// </summary>
        public List<BaseItem> OneHandedMeleeItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.BastardSword,
            BaseItem.Longsword,
            BaseItem.Katana,
            BaseItem.Scimitar,
            BaseItem.BattleAxe,
            BaseItem.Dagger,
            BaseItem.Rapier,
            BaseItem.ShortSword,
            BaseItem.Kukri,
            BaseItem.Sickle,
            BaseItem.Whip,
            BaseItem.HandAxe,
            BaseItem.Lightsaber,
            BaseItem.Electroblade,
            BaseItem.ShortSpear,
            BaseItem.Katar,
            BaseItem.PowerGlove,
        };

        /// <summary>
        /// Retrieves the list of two-handed melee weapon base item types.
        /// These are physical equip categories, not skill categories.
        /// </summary>
        public List<BaseItem> TwoHandedMeleeItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.GreatAxe,
            BaseItem.GreatSword,
            BaseItem.DwarvenWarAxe,
            BaseItem.Halberd,
            BaseItem.Scythe,
            BaseItem.Trident,
            BaseItem.DoubleAxe,
            BaseItem.TwoBladedSword,
            BaseItem.Saberstaff,
            BaseItem.QuarterStaff,
            BaseItem.LightMace
        };

        /// <summary>
        /// Retrieves the list of Creature base item types.
        /// </summary>
        public List<BaseItem> CreatureBaseItemTypes { get; } = new List<BaseItem>
        {
            BaseItem.CreatureBludgeonWeapon,
            BaseItem.CreatureSlashWeapon,
            BaseItem.CreaturePierceWeapon,
            BaseItem.CreatureSlashPierceWeapon
        };

        /// <summary>
        /// Retrieves the list of Droid base item types.
        /// These are items which require the Use Limitation Race: Droid item property in order to be equipped by a Droid.
        /// </summary>
        public List<BaseItem> DroidBaseItemTypes { get; } = new List<BaseItem>()
        {
            BaseItem.Armor,
            BaseItem.Helmet,
            BaseItem.Cloak,
            BaseItem.Belt,
            BaseItem.Amulet,
            BaseItem.Boots,
            BaseItem.Gloves,
            BaseItem.Bracer,
            BaseItem.Ring
        };

        /// <summary>
        /// Blueprint local variable that explicitly excludes an item from player-facing economy surfaces.
        /// Set this on NPC-only blueprints that a normal player item is otherwise indistinguishable from
        /// (a real base type, a real icon, and no [NPC] name), such as the "Specialist" NPC weapons.
        /// </summary>
        public const string NoEconomyVariable = "NO_ECONOMY";

        /// <summary>
        /// Returns the cumulative DMG value on a given item.
        /// A minimum of 1 is always returned.
        /// No checks for item type are made in this method.
        /// </summary>
        /// <param name="item">The item to check.</param>
        /// <returns>The DMG rating, or 1 if not found.</returns>
        public int GetDMG(uint item)
        {
            var dmg = 0;
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.DMG)
                {
                    dmg += GetItemPropertyCostTableValue(ip);
                }
            }

            if (dmg < 1)
                dmg = 1;

            return dmg;
        }

        /// <summary>
        /// Returns true if <see cref="PlayerProducedItemVariable"/> is set (e.g. crafting stamped the item).
        /// </summary>
        public bool IsPlayerProducedItem(uint item)
        {
            return GetLocalBool(item, PlayerProducedItemVariable);
        }
    }
}
