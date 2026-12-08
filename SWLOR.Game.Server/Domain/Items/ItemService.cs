using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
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
    /// Items: the registered item use actions, equip and use limits, inventory checks, item property text and the base item
    /// type groups (icons and economy flags are on <see cref="ItemDisplayService"/>). The logic that used to be static in
    /// <c>Service.Item</c>, moved here unchanged: the item definition cache, the 2DA cache, the weapon ability mappings and
    /// the base item type groups are this instance's state. The facade keeps the event handlers and forwards every call to the container's instance.
    /// </summary>
    public class ItemService : IItemService
    {
        private readonly ICompanionLookup _companions;
        private readonly IDBService _db;
        private readonly IActivityService _activity;
        private readonly ICombatRecording _combatRecorder;
        private readonly ICraftMinigameRoutingService _craftMinigameRouting;
        private readonly IPerkService _perk;
        private readonly IRecastService _recast;
        private readonly Lazy<ISkillService> _skill;
        private readonly Lazy<ITwinPistolEquipmentService> _twinPistolEquipment;

        public ItemService(
            ICompanionLookup companions,
            IDBService db,
            IActivityService activity,
            ICombatRecording combatRecorder,
            ICraftMinigameRoutingService craftMinigameRouting,
            IPerkService perk,
            IRecastService recast,
            Lazy<ISkillService> skill,
            Lazy<ITwinPistolEquipmentService> twinPistolEquipment)
        {
            _companions = companions;
            _db = db;
            _activity = activity;
            _combatRecorder = combatRecorder;
            _craftMinigameRouting = craftMinigameRouting;
            _perk = perk;
            _recast = recast;
            _skill = skill;
            _twinPistolEquipment = twinPistolEquipment;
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

        private readonly Dictionary<string, ItemDetail> _items = new();
        private readonly Dictionary<int, int[]> _2daCache = new();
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
        /// When the module loads, all item details are loaded into the cache.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void CacheData()
        {
            Load2DACache();
            LoadItemToDamageStatMapping();
            LoadItemToAccuracyStatMapping();
        }
        private void Load2DACache()
        {
            var types = GetItemListDefinitionTypes();

            foreach (var type in types)
            {
                var instance = (IItemListDefinition)Activator.CreateInstance(type);
                var items = instance.BuildItems();

                foreach (var (itemTag, itemDetail) in items)
                {
                    _items[itemTag] = itemDetail;
                }
            }

            Console.WriteLine($"Loaded {_items.Count} items.");

            // Cache 2da values that we need.  Create a new array for each row, otherwise they
            // end up pointing to the same array object (and get overwritten).
            for (var row = 0; row < Get2DARowCount("baseitems"); row++)
            {
                var threatString = Get2DAString("baseitems", "CritThreat", row);
                var multString = Get2DAString("baseitems", "CritHitMult", row);
                var sizeString = Get2DAString("baseitems", "WeaponSize", row);

                var threat = string.IsNullOrWhiteSpace(threatString) ? 1 : Convert.ToInt32(threatString);
                var mult = string.IsNullOrWhiteSpace(multString) ? 1 : Convert.ToInt32(multString);
                var size = string.IsNullOrWhiteSpace(sizeString) ? 1 : Convert.ToInt32(sizeString);

                var values = new int[3];
                values[0] = threat;
                values[1] = mult;
                values[2] = size;

                _2daCache[row] = values;
            }

            Console.WriteLine($"Loaded {_2daCache.Count} base items.");
        }

        /// <summary>
        /// The concrete item list definitions of every loaded assembly. Searching the loaded assemblies needs the whole
        /// server, so a unit test overrides this with the definitions it wants cached. The default is the search
        /// <see cref="CacheData"/> always made, and it stays lazy: each definition is built when the loop reaches it.
        /// </summary>
        protected virtual IEnumerable<Type> GetItemListDefinitionTypes()
        {
            return GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IItemListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);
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
        /// Ensure saved and newly acquired scripted items expose their declared activation action.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleAcquire)]
        public void EnsureAcquiredItemActivation()
        {
            EnsureItemAndContentsActivations(GetModuleItemAcquired());
        }

        /// <summary>
        /// While a hot reload quiesces this build (a <see cref="ReloadHookPhase.Quiesce"/> hook): an item use that is still waiting on its delay is
        /// interrupted, as moving interrupts it (its timing bar stops and the busy flag clears). The closure that would apply the item
        /// and release the player is dropped by the reload, so the player would otherwise stay busy.
        /// </summary>
        [ReloadHook(ReloadHookPhase.Quiesce)]
        public void QuiesceForReload(IReadOnlyList<uint> players)
        {
            foreach (var player in players)
            {
                if (_activity.GetBusyType(player) != ActivityStatusType.UseItem)
                    continue;

                _activity.ClearBusy(player);
                StopTimingBarForReload(player);
            }
        }

        /// <summary>Stops a player's timing bar; on its own so a unit test can answer it.</summary>
        protected virtual void StopTimingBarForReload(uint player) => PlayerPlugin.StopGuiTimingBar(player, string.Empty);

        [PlayerSession(PlayerReload.LoginOnly,
            "The activation item properties stay on the items.")]
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public void EnsureInventoryItemActivations()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            for (var item = GetFirstItemInInventory(player); GetIsObjectValid(item); item = GetNextItemInInventory(player))
                EnsureItemAndContentsActivations(item);
        }

        private void EnsureItemAndContentsActivations(uint item)
        {
            if (!GetIsObjectValid(item))
                return;

            EnsureItemActivation(item);

            // Bags need no activation of their own, but their contents still need repair.
            if (!GetHasInventory(item))
                return;

            for (var child = GetFirstItemInInventory(item); GetIsObjectValid(child); child = GetNextItemInInventory(item))
                EnsureItemAndContentsActivations(child);
        }

        private void EnsureItemActivation(uint item)
        {
            if (!GetIsObjectValid(item) || !_items.TryGetValue(GetTag(item), out var detail) ||
                !detail.ActivationSpell.HasValue)
                return;

            for (var property = GetFirstItemProperty(item); GetIsItemPropertyValid(property); property = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(property) == ItemPropertyType.CastSpell &&
                    GetItemPropertySubType(property) == (int)detail.ActivationSpell.Value)
                    return;
            }

            AddItemProperty(DurationType.Permanent,
                ItemPropertyCastSpell(detail.ActivationSpell.Value, CastSpellNumberUses.UNLIMITED_USE), item);
        }

        /// <summary>
        /// When a registered item is used, run its scripted action instead of native behavior.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemUseBefore)]
        public void UseItem()
        {
            var user = OBJECT_SELF;
            void CheckPosition(uint actionUser, string actionId, Vector3 originalPosition)
            {
                // Action ended, no need to continue checking.
                if (!GetLocalBool(actionUser, actionId)) return;

                var position = GetPosition(actionUser);

                if (position.X != originalPosition.X ||
                    position.Y != originalPosition.Y ||
                    position.Z != originalPosition.Z)
                {
                    _activity.ClearBusy(actionUser);
                    SendMessageToPC(actionUser, "You move and interrupt your action.");
                    PlayerPlugin.StopGuiTimingBar(actionUser, string.Empty);
                    return;
                }

                DelayCommand(0.1f, () => CheckPosition(actionUser, actionId, originalPosition));
            }

            var item = StringToObject(EventsPlugin.GetEventData("ITEM_OBJECT_ID"));
            var itemTag = GetTag(item);

            // Not in the cache. Skip.
            if (!_items.ContainsKey(itemTag))
                return;

            var target = StringToObject(EventsPlugin.GetEventData("TARGET_OBJECT_ID"));
            var area = GetArea(user);
            var targetPositionX = (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_X"));
            var targetPositionY = (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Y"));
            var targetPositionZ = (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Z"));
            var targetPosition = GetIsObjectValid(target) ? GetPosition(target) : Vector3(targetPositionX, targetPositionY, targetPositionZ);
            var targetLocation = GetIsObjectValid(target) ? GetLocation(target) : Location(area, targetPosition, 0.0f);
            var userPosition = GetPosition(user);
            var propertyIndex = Convert.ToInt32(EventsPlugin.GetEventData("ITEM_PROPERTY_INDEX"));
            var itemDetail = _items[itemTag];

            // Bypass the NWN "item use" animation.
            EventsPlugin.SkipEvent();

            // Check item property requirements.
            if (!CanCreatureUseItem(user, item))
            {
                SendMessageToPC(user, "You do not meet the requirements to use this item.");
                return;
            }

            // User is busy
            if (_activity.IsBusy(user))
            {
                SendMessageToPC(user, "You are busy.");
                return;
            }

            // Check recast cooldown
            if (itemDetail.RecastGroup != null && itemDetail.RecastCooldown != null)
            {
                var (isOnRecast, timeToWait) = _recast.IsOnRecastDelay(user, (RecastGroup)itemDetail.RecastGroup);
                if (isOnRecast)
                {
                    SendMessageToPC(user, $"This item can be used in {timeToWait}.");
                    return;
                }
            }

            var validationMessage = itemDetail.ValidateAction == null ? string.Empty : itemDetail.ValidateAction(user, item, target, targetLocation, propertyIndex);

            // Failed validation.
            if(!string.IsNullOrWhiteSpace(validationMessage))
            {
                SendMessageToPC(user, validationMessage);
                return;
            }

            // Send the initialization message, if there is one.
            var initializationMessage = itemDetail.InitializationMessageAction == null
                ? string.Empty
                : itemDetail.InitializationMessageAction(user, item, target, targetLocation, propertyIndex);
            if (!string.IsNullOrWhiteSpace(initializationMessage))
            {
                SendMessageToPC(user, initializationMessage);
            }

            var maxDistance = itemDetail.CalculateDistanceAction?.Invoke(user, item, target, targetLocation, propertyIndex) ?? 3.5f;
            // Distance checks, if necessary for this item.
            if (GetItemPossessor(target) != user && maxDistance > 0.0f)
            {
                // Target is valid - check distance between objects.
                if (GetIsObjectValid(target) &&
                    (GetDistanceBetween(user, target) > maxDistance ||
                     area != GetArea(target)))
                {
                    SendMessageToPC(user, "Your target is too far away.");
                    return;
                }
                // Target is invalid - check distance between locations.
                else if (!GetIsObjectValid(target) &&
                         (GetDistanceBetweenLocations(GetLocation(user), targetLocation) > maxDistance ||
                          area != GetAreaFromLocation(targetLocation)))
                {
                    SendMessageToPC(user, "That location is too far away.");
                    return;
                }
            }

            // Make the user turn to face the target if configured.
            if (itemDetail.UserFacesTarget)
            {
                AssignCommand(user, () => SetFacingPoint(targetPosition));
            }

            var delay = itemDetail.DelayAction?.Invoke(user, item, target, targetLocation, propertyIndex) ?? 0.0f;
            // Play an animation if configured.
            if (itemDetail.ActivationAnimation != Animation.Invalid)
            {
                AssignCommand(user, () => ActionPlayAnimation(itemDetail.ActivationAnimation, 1.0f, delay));
            }

            // Play the timing bar for a player user.
            if (delay > 0.0f &&
                GetIsPC(user))
            {
                PlayerPlugin.StartGuiTimingBar(user, delay);
            }

            // Apply the item's action if specified.
            if (itemDetail.ApplyAction != null)
            {
                var actionId = Guid.NewGuid().ToString();
                _activity.SetBusy(user, ActivityStatusType.UseItem);
                SetLocalBool(user, actionId, true);
                CheckPosition(user, actionId, userPosition);

                DelayCommand(delay + 0.1f, () =>
                {
                    DeleteLocalBool(user, actionId);
                    _activity.ClearBusy(user);

                    var updatedPosition = GetPosition(user);

                    // Check if user has moved.
                    if (userPosition.X != updatedPosition.X ||
                        userPosition.Y != updatedPosition.Y ||
                        userPosition.Z != updatedPosition.Z)
                    {
                        return;
                    }

                    // Rerun validation since things may have changed since the user started the action.
                    validationMessage = itemDetail.ValidateAction == null ? string.Empty : itemDetail.ValidateAction(user, item, target, targetLocation, propertyIndex);
                    if (!string.IsNullOrWhiteSpace(validationMessage))
                    {
                        SendMessageToPC(user, validationMessage);
                        return;
                    }

                    using (_combatRecorder.BeginItemAttribution(user, item))
                        itemDetail.ApplyAction(user, item, target, targetLocation, propertyIndex);

                    if (itemDetail.RecastGroup != null && itemDetail.RecastCooldown != null)
                    {
                        _recast.ApplyRecastDelay(user, (RecastGroup)itemDetail.RecastGroup, (float)itemDetail.RecastCooldown);
                    }

                    // Reduce item charge if specified.
                    var reducesItemCharge = itemDetail.ReducesItemChargeAction?.Invoke(user, item, target, targetLocation, propertyIndex) ?? false;
                    if (reducesItemCharge)
                    {
                        if (_combatRecorder.IsRecording)
                            _combatRecorder.RecordItemChargeUsed(user, item);
                        var charges = GetItemCharges(item) - 1;

                        if (charges <= 0)
                        {
                            DestroyObject(item);
                        }
                        else
                        {
                            SetItemCharges(item, charges);
                        }
                    }
                });
            }
        }

        /// <summary>
        /// Checks all item use limitation properties against a creature's effective requirements.
        /// </summary>
        public bool CanCreatureUseItem(uint creature, uint item)
        {
            var skill = item == GetItemInSlot(InventorySlot.RightHand, creature) &&
                        _twinPistolEquipment.Value.IsActivePair(creature) ? SkillType.TwinPistol : SkillType.Invalid;
            return string.IsNullOrWhiteSpace(GetCreatureItemUseError(creature, item, skill));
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
                    skillType = _twinPistolEquipment.Value.ResolveRequirementSkill(GetBaseItemType(item), skillType,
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
            return _skill.Value.GetCreatureSkillRank(creature, skillType);
        }

        /// <summary>The display name of a skill (the skill service keeps the catalog in a static dictionary).</summary>
        protected virtual string GetSkillName(SkillType skillType)
        {
            return _skill.Value.GetSkillDetails(skillType).Name;
        }

        public string CanEquip(uint creature, uint item, InventorySlot? prospectiveSlot = null)
        {
            var isPlayer = GetIsPC(creature);
            var isDroid = _companions.IsDroid(creature);
            var itemType = GetBaseItemType(item);
            var hands = prospectiveSlot.HasValue
                ? _twinPistolEquipment.Value.GetProspectiveHands(creature, item, prospectiveSlot.Value)
                : (MainHand: GetItemInSlot(InventorySlot.RightHand, creature),
                   OffHand: GetItemInSlot(InventorySlot.LeftHand, creature));
            var pairError = _twinPistolEquipment.Value.GetPairCompatibilityError(
                GetIsObjectValid(hands.MainHand) ? GetBaseItemType(hands.MainHand) : null,
                GetIsObjectValid(hands.OffHand) ? GetBaseItemType(hands.OffHand) : null);
            if ((prospectiveSlot == null || prospectiveSlot is InventorySlot.RightHand or InventorySlot.LeftHand) &&
                !string.IsNullOrEmpty(pairError)) return pairError;

            if (ForceSensitiveWeaponBaseItemTypes.Contains(itemType) &&
                !CanEquipForceSensitiveWeapon(creature))
            {
                return "Only Force Sensitive characters may equip that item.";
            }

            if ((!isPlayer && !isDroid) || GetIsDM(creature) || GetIsDMPossessed(creature))
                return string.Empty;

            if (_craftMinigameRouting.IsAnyCraftWindowOpen(creature))
                return "Items cannot be equipped while crafting.";

            if (itemType == BaseItem.CompanionPistol)
            {
                if (!_twinPistolEquipment.Value.IsLinkedPair(creature, hands.MainHand, item))
                    return "The off-hand pistol is created automatically by equipping a Twin Pistols item.";
                var propertyError = _twinPistolEquipment.Value.GetCompanionPropertyError(item);
                if (!string.IsNullOrEmpty(propertyError)) return propertyError;
            }

            if (_twinPistolEquipment.Value.IsPairItem(item))
            {
                if (GetIsObjectValid(hands.OffHand) &&
                    !_twinPistolEquipment.Value.IsLinkedPair(creature, item, hands.OffHand))
                    return "Twin Pistols require both hands. Unequip your off-hand item first.";
            }

            var paired = GetIsObjectValid(hands.MainHand) && GetIsObjectValid(hands.OffHand) &&
                _twinPistolEquipment.Value.IsPair(GetBaseItemType(hands.MainHand), GetBaseItemType(hands.OffHand));
            var requirementSkill = paired && item == hands.MainHand ? SkillType.TwinPistol : SkillType.Invalid;
            var itemUseError = GetCreatureItemUseError(creature, item, requirementSkill);
            if (!string.IsNullOrWhiteSpace(itemUseError))
                return itemUseError;

            // Pair requirements must pass for both items, whichever hand is equipped first.
            if (paired)
            {
                var companionError = _twinPistolEquipment.Value.GetCompanionPropertyError(hands.OffHand);
                if (!string.IsNullOrEmpty(companionError)) return companionError;
                var mainError = GetCreatureItemUseError(creature, hands.MainHand, SkillType.TwinPistol);
                if (!string.IsNullOrEmpty(mainError)) return mainError;
                var offError = GetCreatureItemUseError(creature, hands.OffHand);
                if (!string.IsNullOrEmpty(offError)) return offError;
            }

            return GetRacialEquipError(creature, item);
        }

        /// <summary>
        /// Checks the Droid-only and no-Droid equip limits of an item.
        /// </summary>
        public string GetRacialEquipError(uint creature, uint item)
        {
            var race = GetRacialType(creature);

            var needsDroidLimitation = race == RacialType.Droid && DroidBaseItemTypes.Contains(GetBaseItemType(item));
            var itemHasDroidIP = false;

            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) != ItemPropertyType.UseLimitationRacialType)
                    continue;

                var limitationRace = (RacialType)GetItemPropertySubType(ip);
                if (limitationRace != RacialType.Droid)
                    continue;

                if (race != RacialType.Droid)
                    return "This item may only be equipped by Droids.";

                if (needsDroidLimitation)
                    itemHasDroidIP = true;
            }

            if (needsDroidLimitation && !itemHasDroidIP)
                return "Droids may not equip that item.";

            return string.Empty;
        }

        public bool CanEquipForceSensitiveWeapon(uint creature)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return true;

            if (_companions.IsDroid(creature) ||
                _companions.GetBeastType(creature) != BeastType.Invalid)
            {
                return false;
            }

            if (!GetIsPC(creature))
                return true;

            var playerId = GetObjectUUID(creature);
            var dbPlayer = _db.Get<Player>(playerId);

            return dbPlayer?.CharacterType == CharacterType.ForceSensitive;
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
