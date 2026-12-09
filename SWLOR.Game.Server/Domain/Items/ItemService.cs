using System.Collections.Generic;
using System.Linq;
using System.Text;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: inventory checks, item property text and the base item type groups (icons and economy flags are on
    /// <see cref="ItemDisplayService"/>, use limits on <see cref="ItemRequirementService"/>, equip rules on
    /// <see cref="ItemEquipService"/> and the registered item use actions on <see cref="ItemUseService"/>). The logic that used to be static in
    /// <c>Service.Item</c>, moved here unchanged: the weapon ability mappings and
    /// the base item type groups are this instance's state. The facade keeps the event handlers and forwards every call to the container's instance.
    /// </summary>
    public class ItemService : IItemService
    {
        private readonly ICombatRecording _combatRecorder;
        private readonly ITwinPistolPairQuery _twinPistolEquipment;
        private readonly IItemRequirementService _itemRequirement;

        public ItemService(
            ICombatRecording combatRecorder,
            ITwinPistolPairQuery twinPistolEquipment,
            IItemRequirementService itemRequirement)
        {
            _combatRecorder = combatRecorder;
            _twinPistolEquipment = twinPistolEquipment;
            _itemRequirement = itemRequirement;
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
        /// Checks all item use limitation properties against a creature's effective requirements.
        /// </summary>
        public bool CanCreatureUseItem(uint creature, uint item)
        {
            var skill = item == GetItemInSlot(InventorySlot.RightHand, creature) &&
                        _twinPistolEquipment.IsActivePair(creature) ? SkillType.TwinPistol : SkillType.Invalid;
            return string.IsNullOrWhiteSpace(_itemRequirement.GetCreatureItemUseError(creature, item, skill));
        }

        /// <summary>
        /// Returns an item to a target.
        /// </summary>
        /// <param name="target">The target receiving the item.</param>
        /// <param name="item">The item being returned.</param>
        public void ReturnItem(uint target, uint item)
        {
            if (GetHasInventory(item))
            {
                var possessor = GetItemPossessor(item);
                AssignCommand(possessor, () =>
                {
                    ActionGiveItem(item, target);
                });
            }
            else
            {
                CopyItem(item, target, true);
                DestroyObject(item);
            }
        }

        /// <summary>
        /// Returns the number of items in an object's inventory.
        /// Returns -1 if target does not have an inventory
        /// </summary>
        /// <param name="obj">The object to check</param>
        /// <returns>-1 if obj doesn't have an inventory, otherwise returns the number of items in the inventory</returns>
        public int GetInventoryItemCount(uint obj)
        {
            if (!GetHasInventory(obj)) return -1;

            var count = 0;
            var item = GetFirstItemInInventory(obj);
            while (GetIsObjectValid(item))
            {
                count++;
                item = GetNextItemInInventory(obj);
            }

            return count;
        }

        /// <summary>
        /// True when the engine finds room for the item in the creature's own inventory grid. Acquiring an item that
        /// has no room can remove items the creature already carries, so check this before ObjectPlugin.AcquireItem.
        /// A matching carried stack does not count as room: with no free cell the engine removes that stack instead of
        /// merging into it.
        /// </summary>
        public virtual unsafe bool FitsInInventory(uint creature, uint item)
        {
            var server = global::NWN.Native.API.NWNXLib.g_pAppManager.m_pServerExoApp;
            var repository = server.GetGameObject(creature)?.AsNWSCreature()?.m_pcItemRepository;
            var nativeItem = server.GetItemByGameObjectID(item);
            if (repository == null || nativeItem == null)
                return false;

            byte x = 0, y = 0;
            return repository.FindPosition(nativeItem, &x, &y) != 0;
        }

        /// <summary>
        /// Moves an item that nothing holds, such as a deserialized copy, into the creature's inventory when it has room.
        /// Otherwise destroys the item and returns false, so the caller keeps the record it came from.
        /// </summary>
        public bool TryAcquireItem(uint creature, uint item)
        {
            if (GetIsObjectValid(item) && FitsInInventory(creature, item) && ObjectPlugin.AcquireItem(creature, item))
                return true;

            if (GetIsObjectValid(item))
                DestroyObject(item);
            return false;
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
        /// Builds a string containing all of the item properties on an item.
        /// </summary>
        /// <param name="item">The item to use.</param>
        /// <returns>A string containing all of the item properties.</returns>
        public string BuildItemPropertyString(uint item)
        {
            var sb = new StringBuilder();

            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                BuildSingleItemPropertyString(sb, ip);
                sb.Append("\n");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Builds a list of strings containing all of the item properties on an item.
        /// </summary>
        /// <param name="item">The item to use.</param>
        /// <returns>A list containing all of the item properties.</returns>
        public GuiBindingList<string> BuildItemPropertyList(uint item)
        {
            var list = new GuiBindingList<string>();
            var sb = new StringBuilder();
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                BuildSingleItemPropertyString(sb, ip);
                list.Add(sb.ToString());
                sb.Clear();
            }

            return list;
        }

        /// <summary>
        /// Builds a list of strings containing all of the item properties on an i tem.
        /// </summary>
        /// <param name="itemProperties">The list of item properties to use.</param>
        /// <returns>A list containing all of the item properties.</returns>
        public GuiBindingList<string> BuildItemPropertyList(List<ItemProperty> itemProperties)
        {
            var list = new GuiBindingList<string>();
            var sb = new StringBuilder();
            foreach (var ip in itemProperties)
            {
                BuildSingleItemPropertyString(sb, ip);
                list.Add(sb.ToString());
                sb.Clear();
            }

            return list;
        }

        private void BuildSingleItemPropertyString(StringBuilder sb, ItemProperty ip)
        {
            var typeId = (int)GetItemPropertyType(ip);
            var gameStringRef = Get2DAString("itempropdef", "GameStrRef", typeId);
            if (string.IsNullOrWhiteSpace(gameStringRef))
                return;

            var name = GetStringByStrRef(Convert.ToInt32(gameStringRef));
            sb.Append(name);

            var subTypeId = GetItemPropertySubType(ip);
            if (subTypeId != -1)
            {
                var subTypeResref = Get2DAString("itempropdef", "SubTypeResRef", typeId);
                var strRefId = StringToInt(Get2DAString(subTypeResref, "Name", subTypeId));
                if (strRefId != 0)
                {
                    var text = $" {GetStringByStrRef(strRefId)}";
                    sb.Append(text);
                }
            }

            var param1 = GetItemPropertyParam1(ip);
            if (param1 != -1)
            {
                var paramResref = Get2DAString("iprp_paramtable", "TableResRef", param1);
                var strRef = StringToInt(Get2DAString(paramResref, "Name", GetItemPropertyParam1Value(ip)));
                if (strRef != 0)
                {
                    var text = $" {GetStringByStrRef(strRef)}";
                    sb.Append(text);
                }
            }

            var costTable = GetItemPropertyCostTable(ip);
            if (costTable != -1)
            {
                var costTableResref = Get2DAString("iprp_costtable", "Name", costTable);
                var strRef = StringToInt(Get2DAString(costTableResref, "Name", GetItemPropertyCostTableValue(ip)));
                if (strRef != 0)
                {
                    var text = $" {GetStringByStrRef(strRef)}";
                    sb.Append(text);
                }
            }
        }

        /// <summary>
        /// Determines whether an item can be stored persistently in the database.
        /// </summary>
        /// <param name="player">The player attempting to persistently store the item.</param>
        /// <param name="item">The item being stored.</param>
        /// <returns>An error message if validation fails, otherwise an empty string if it succeeds.</returns>
        public string CanBePersistentlyStored(uint player, uint item)
        {
            var resref = GetResRef(item);
            string[] disallowedResrefs = { ICompanionLookup.DroidControlItemResref };

            if (GetItemPossessor(item) != player)
            {
                return "Item must be in your inventory.";
            }

            if (GetHasInventory(item))
            {
                return "Containers cannot be stored.";
            }

            if (GetBaseItemType(item) == BaseItem.Gold)
            {
                return "Credits cannot be placed inside.";
            }

            if (GetItemCursedFlag(item))
            {
                return "That item cannot be stored.";
            }

            if (disallowedResrefs.Contains(resref))
            {
                return "That item cannot be stored.";
            }

            for (var index = 0; index < NumberOfInventorySlots; index++)
            {
                if (GetItemInSlot((InventorySlot)index, player) == item)
                {
                    return "Unequip the item first.";
                }
            }

            return string.Empty;
        }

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
        /// Reduces an item stack by a specific amount.
        /// If there are not enough items in the stack to reduce, false will be returned.
        /// If the stack size of the item will reach 0, the item is destroyed and true will be returned.
        /// If the stack size will reach a number greater than 0, the item's stack size will be updated and true will be returned.
        /// </summary>
        /// <param name="item">The item to adjust</param>
        /// <param name="reduceBy">The amount to reduce by. Absolute value is used to determine this value.</param>
        /// <returns>true if successfully reduced or destroyed, false otherwise</returns>
        public bool ReduceItemStack(uint item, int reduceBy)
        {
            var amount = Math.Abs(reduceBy);
            var stackSize = GetItemStackSize(item);

            // Have to reduce by at least one.
            if (amount <= 0)
                return false;

            // Stack size cannot be smaller than the amount we're reducing by.
            if (stackSize < amount)
                return false;

            if (_combatRecorder.IsRecording)
                _combatRecorder.RecordItemStackReduced(item, amount);

            var remaining = stackSize - amount;
            if (remaining <= 0)
            {
                DestroyObject(item);
                return true;
            }
            else
            {
                SetItemStackSize(item, remaining);
                return true;
            }
        }

        /// <summary>
        /// Returns true if <see cref="PlayerProducedItemVariable"/> is set (e.g. crafting stamped the item).
        /// </summary>
        public bool IsPlayerProducedItem(uint item)
        {
            return GetLocalBool(item, PlayerProducedItemVariable);
        }

        /// <summary>
        /// Retrieves the item slot of a specific item.
        /// If the item isn't equipped, InventorySlot.Invalid will be returned.
        /// </summary>
        /// <param name="creature">The creature to check.</param>
        /// <param name="item">The item to search for.</param>
        /// <returns>The inventory slot of the item or InventorySlot.Invalid if not equipped.</returns>
        public InventorySlot GetItemSlot(uint creature, uint item)
        {
            var slot = InventorySlot.Invalid;

            if (GetItemInSlot(InventorySlot.Head, creature) == item) slot = InventorySlot.Head;
            if (GetItemInSlot(InventorySlot.Chest, creature) == item) slot = InventorySlot.Chest;
            if (GetItemInSlot(InventorySlot.Boots, creature) == item) slot = InventorySlot.Boots;
            if (GetItemInSlot(InventorySlot.Arms, creature) == item) slot = InventorySlot.Arms;
            if (GetItemInSlot(InventorySlot.RightHand, creature) == item) slot = InventorySlot.RightHand;
            if (GetItemInSlot(InventorySlot.LeftHand, creature) == item) slot = InventorySlot.LeftHand;
            if (GetItemInSlot(InventorySlot.Cloak, creature) == item) slot = InventorySlot.Cloak;
            if (GetItemInSlot(InventorySlot.LeftRing, creature) == item) slot = InventorySlot.LeftRing;
            if (GetItemInSlot(InventorySlot.RightRing, creature) == item) slot = InventorySlot.RightRing;
            if (GetItemInSlot(InventorySlot.Neck, creature) == item) slot = InventorySlot.Neck;
            if (GetItemInSlot(InventorySlot.Belt, creature) == item) slot = InventorySlot.Belt;
            if (GetItemInSlot(InventorySlot.Arrows, creature) == item) slot = InventorySlot.Arrows;
            if (GetItemInSlot(InventorySlot.Bullets, creature) == item) slot = InventorySlot.Bullets;
            if (GetItemInSlot(InventorySlot.Bolts, creature) == item) slot = InventorySlot.Bolts;
            if (GetItemInSlot(InventorySlot.CreatureLeft, creature) == item) slot = InventorySlot.CreatureLeft;
            if (GetItemInSlot(InventorySlot.CreatureRight, creature) == item) slot = InventorySlot.CreatureRight;
            if (GetItemInSlot(InventorySlot.CreatureBite, creature) == item) slot = InventorySlot.CreatureBite;
            if (GetItemInSlot(InventorySlot.CreatureArmor, creature) == item) slot = InventorySlot.CreatureArmor;

            return slot;
        }

    }
}
