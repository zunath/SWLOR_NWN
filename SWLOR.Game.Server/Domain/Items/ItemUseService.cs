using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the registered item use actions (the cached item definitions, the delayed use with its timing bar and the reload
    /// quiesce that ends it) and the repair of the activation action of scripted items on acquire and on login. A part of
    /// <see cref="ItemService"/>; the item definitions and the 2DA values are this instance's caches, refilled by
    /// <see cref="CacheItemDefinitions"/> in each generation.
    /// </summary>
    public class ItemUseService : IItemUseService
    {
        private readonly IActivityService _activity;
        private readonly ICombatRecording _combatRecorder;
        private readonly IRecastDelays _recast;
        private readonly IItemInventoryService _itemInventory;

        public ItemUseService(
            IActivityService activity,
            ICombatRecording combatRecorder,
            IRecastDelays recast,
            IItemInventoryService itemInventory)
        {
            _activity = activity;
            _combatRecorder = combatRecorder;
            _recast = recast;
            _itemInventory = itemInventory;
        }

        private readonly Dictionary<string, ItemDetail> _items = new();
        private readonly Dictionary<int, int[]> _2daCache = new();

        /// <summary>
        /// When the module loads, all item details are loaded into the cache. It runs just before
        /// <see cref="IItemService.CacheData"/> in the same pass, so the boot log keeps its order.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void CacheItemDefinitions()
        {
            Load2DACache();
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
        /// <see cref="CacheItemDefinitions"/> always made, and it stays lazy: each definition is built when the loop reaches it.
        /// </summary>
        protected virtual IEnumerable<Type> GetItemListDefinitionTypes()
        {
            return GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IItemListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);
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
            if (!_itemInventory.CanCreatureUseItem(user, item))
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

                DelayCommand(delay + 0.1f, () => CompleteItemUse(user, item, target, targetLocation, propertyIndex, itemDetail, actionId, userPosition, validationMessage));
            }
        }

        private void CheckPosition(uint actionUser, string actionId, Vector3 originalPosition)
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

        private void CompleteItemUse(uint user, uint item, uint target, Location targetLocation, int propertyIndex, ItemDetail itemDetail, string actionId, Vector3 userPosition, string validationMessage)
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
        }
    }
}
