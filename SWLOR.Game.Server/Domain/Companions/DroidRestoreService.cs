using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Gameplay;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Restoring a summoned droid from its controller: the saved equipment and carried items, the saved appearance, portrait and sound
    /// set, and the closing steps (the spawn script, the generated off-hand rebuild, the equipment snapshot and the delayed heal).
    /// <see cref="IDroidSpawnService"/> calls the three steps in order with the one constructed droid it loaded; the controller data
    /// stays on <see cref="DroidService"/> and the inventory helpers are on <see cref="DroidInventoryService"/>.
    /// </summary>
    public class DroidRestoreService : IDroidRestoreService
    {
        private readonly IRaceService _race;
        private readonly IPowerGloveEquipmentService _powerGloveEquipment;
        private readonly ITwinPistolEquipmentService _twinPistolEquipment;
        private readonly IDroidEquipmentDiagnosticsService _diagnostics;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly IDroidService _droid;
        private readonly IDroidInventoryService _inventory;

        public DroidRestoreService(
            IRaceService race,
            IPowerGloveEquipmentService powerGloveEquipment,
            ITwinPistolEquipmentService twinPistolEquipment,
            IDroidEquipmentDiagnosticsService diagnostics,
            ICombatRecorderService combatRecorder,
            IDroidService droid,
            IDroidInventoryService inventory)
        {
            _race = race;
            _powerGloveEquipment = powerGloveEquipment;
            _twinPistolEquipment = twinPistolEquipment;
            _diagnostics = diagnostics;
            _combatRecorder = combatRecorder;
            _droid = droid;
            _inventory = inventory;
        }

        /// <summary>
        /// Restores the droid's saved equipment and carried items from its controller: equipment first, then the pending retries, then the
        /// carried items, returning the ones the droid cannot take. Saves the constructed droid.
        /// </summary>
        /// <param name="droid">The droid being summoned.</param>
        /// <param name="player">The owner.</param>
        /// <param name="controller">The controller item the droid is saved on.</param>
        /// <param name="constructedDroid">The constructed droid loaded from the controller; its saved items are updated in place.</param>
        public void RestoreInventory(uint droid, uint player, uint controller, ConstructedDroid constructedDroid)
        {
            var savedInventory = constructedDroid.Inventory.ToArray();

            foreach (var (slot, serialized) in constructedDroid.EquippedItems)
            {
                RestoreDroidItem(droid, constructedDroid, serialized, slot);
            }

            // Retry equipment before carried items so equipped gear does not consume repository space.
            foreach (var (key, serialized) in savedInventory
                         .Where(pair => pair.Key.StartsWith(DroidService.PendingItemRestorePrefix, StringComparison.Ordinal))
                         .OrderBy(pair => pair.Key.StartsWith(DroidService.PendingItemRestorePrefix + (int)InventorySlot.Invalid + ":", StringComparison.Ordinal)))
            {
                var identity = key.Substring(DroidService.PendingItemRestorePrefix.Length).Split(':', 2);
                if (identity.Length != 2 || !int.TryParse(identity[0], out var slot) ||
                    slot < (int)InventorySlot.Invalid || slot > (int)InventorySlot.Bolts)
                    continue;

                constructedDroid.Inventory.Remove(key);
                RestoreDroidItem(droid, constructedDroid, serialized, (InventorySlot)slot, identity[1]);
            }

            foreach (var (id, serialized) in savedInventory.Where(pair => !pair.Key.StartsWith(DroidService.PendingItemRestorePrefix, StringComparison.Ordinal)))
            {
                var deserialized = ObjectPlugin.Deserialize(serialized);
                if(!GetIsObjectValid(deserialized))
                    continue;

                if (id.StartsWith(DroidService.PendingItemReturnPrefix, StringComparison.Ordinal) ||
                    !string.IsNullOrWhiteSpace(_inventory.CanGiveItemToDroid(deserialized)))
                {
                    constructedDroid.Inventory.Remove(id);
                    if (ItemPlugin.MoveTo(deserialized, player, true) &&
                        (!GetIsObjectValid(deserialized) || GetItemPossessor(deserialized) == player))
                    {
                        SetDroppableFlag(deserialized, true);
                    }
                    else
                    {
                        var returnId = id.StartsWith(DroidService.PendingItemReturnPrefix, StringComparison.Ordinal)
                            ? id
                            : DroidService.PendingItemReturnPrefix + Guid.NewGuid();
                        constructedDroid.Inventory[returnId] = serialized;
                        DestroyObject(deserialized);
                        SendMessageToPC(player, "Make room in your inventory and summon your droid again to recover its returned items.");
                    }
                    continue;
                }

                // The controller's key is authoritative for older serialized items.
                RestoreDroidItem(droid, constructedDroid, serialized, InventorySlot.Invalid, id, deserialized);
            }
            _droid.SaveConstructedDroid(controller, constructedDroid);
        }

        /// <summary>
        /// Restores the droid's saved body parts, tint overrides, portrait and sound set; the first summon records the portrait and sound set.
        /// </summary>
        /// <param name="droid">The droid being summoned.</param>
        /// <param name="controller">The controller item the droid is saved on.</param>
        /// <param name="constructedDroid">The constructed droid loaded from the controller.</param>
        public void RestoreAppearance(uint droid, uint controller, ConstructedDroid constructedDroid)
        {
            // Appearance
            var defaultDroid = _race.GetDefaultAppearance(RacialType.Droid, Gender.Male);

            SetCreatureBodyPart(CreaturePart.Head,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.Head)
                    ? constructedDroid.AppearanceParts[CreaturePart.Head]
                    : defaultDroid.HeadId,
                droid);

            SetCreatureBodyPart(CreaturePart.Neck,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.Neck)
                    ? constructedDroid.AppearanceParts[CreaturePart.Neck]
                    : defaultDroid.NeckId,
                droid);
            SetCreatureBodyPart(CreaturePart.Torso,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.Torso)
                    ? constructedDroid.AppearanceParts[CreaturePart.Torso]
                    : defaultDroid.TorsoId,
                droid);
            SetCreatureBodyPart(CreaturePart.Pelvis,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.Pelvis)
                    ? constructedDroid.AppearanceParts[CreaturePart.Pelvis]
                    : defaultDroid.PelvisId,
                droid);

            SetCreatureBodyPart(CreaturePart.RightBicep,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.RightBicep)
                    ? constructedDroid.AppearanceParts[CreaturePart.RightBicep]
                    : defaultDroid.RightBicepId,
                droid);
            SetCreatureBodyPart(CreaturePart.RightForearm,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.RightForearm)
                    ? constructedDroid.AppearanceParts[CreaturePart.RightForearm]
                    : defaultDroid.RightForearmId,
                droid);
            SetCreatureBodyPart(CreaturePart.RightHand,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.RightHand)
                    ? constructedDroid.AppearanceParts[CreaturePart.RightHand]
                    : defaultDroid.RightHandId,
                droid);
            SetCreatureBodyPart(CreaturePart.RightThigh,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.RightThigh)
                    ? constructedDroid.AppearanceParts[CreaturePart.RightThigh]
                    : defaultDroid.RightThighId,
                droid);
            SetCreatureBodyPart(CreaturePart.RightShin,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.RightShin)
                    ? constructedDroid.AppearanceParts[CreaturePart.RightShin]
                    : defaultDroid.RightShinId,
                droid);
            SetCreatureBodyPart(CreaturePart.RightFoot,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.RightFoot)
                    ? constructedDroid.AppearanceParts[CreaturePart.RightFoot]
                    : defaultDroid.RightFootId,
                droid);

            SetCreatureBodyPart(CreaturePart.LeftBicep,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.LeftBicep)
                    ? constructedDroid.AppearanceParts[CreaturePart.LeftBicep]
                    : defaultDroid.LeftBicepId,
                droid);
            SetCreatureBodyPart(CreaturePart.LeftForearm,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.LeftForearm)
                    ? constructedDroid.AppearanceParts[CreaturePart.LeftForearm]
                    : defaultDroid.LeftForearmId,
                droid);
            SetCreatureBodyPart(CreaturePart.LeftHand,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.LeftHand)
                    ? constructedDroid.AppearanceParts[CreaturePart.LeftHand]
                    : defaultDroid.LeftHandId,
                droid);
            SetCreatureBodyPart(CreaturePart.LeftThigh,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.LeftThigh)
                    ? constructedDroid.AppearanceParts[CreaturePart.LeftThigh]
                    : defaultDroid.LeftThighId,
                droid);
            SetCreatureBodyPart(CreaturePart.LeftShin,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.LeftShin)
                    ? constructedDroid.AppearanceParts[CreaturePart.LeftShin]
                    : defaultDroid.LeftShinId,
                droid);
            SetCreatureBodyPart(CreaturePart.LeftFoot,
                constructedDroid.AppearanceParts.ContainsKey(CreaturePart.LeftFoot)
                    ? constructedDroid.AppearanceParts[CreaturePart.LeftFoot]
                    : defaultDroid.LeftFootId,
                droid);

            TintMapOverrideLocals.RestoreDroidOverrides(droid, constructedDroid.TintOverrides);

            if (constructedDroid.PortraitId == -1)
            {
                constructedDroid.PortraitId = GetPortraitId(droid);
                _droid.SaveConstructedDroid(controller, constructedDroid);
            }
            else
            {
                SetPortraitId(droid, constructedDroid.PortraitId);
            }

            if (constructedDroid.SoundSetId == -1)
            {
                constructedDroid.SoundSetId = GetSoundset(droid);
                _droid.SaveConstructedDroid(controller, constructedDroid);
            }
            else
            {
                SetSoundset(droid, constructedDroid.SoundSetId);
            }
        }

        /// <summary>
        /// Runs the spawn script, rebuilds the generated off hands, clears the spawning flag, saves the equipment snapshot and schedules the delayed heal.
        /// </summary>
        /// <param name="droid">The droid being summoned.</param>
        public void FinishSpawn(uint droid)
        {
            // Ensure the spawn script gets called as it normally gets skipped
            // because it doesn't exist at the time of the droid being created.
            ExecuteScript(GetEventScript(droid, EventScript.Creature_OnSpawnIn), droid);

            // Generated off hands are never saved; rebuild them from the restored Power Glove or Twin Pistols item.
            _powerGloveEquipment.EnsurePair(droid);
            _twinPistolEquipment.EnsurePair(droid);

            DeleteLocalBool(droid, DroidService.DroidIsSpawning);
            _diagnostics.RememberHands(droid);
            _inventory.SaveItemSnapshot(droid);
            AssignCommand(GetModule(), () =>
            {
                DelayCommand(4f, () =>
                {
                    using var recorderAttribution = _combatRecorder.BeginSetupAttribution(droid);
                    ApplyEffectToObject(DurationType.Instant, EffectHeal(GetMaxHitPoints(droid)), droid);
                });
            });
        }

        private void RestoreDroidItem(uint droid, ConstructedDroid constructedDroid, string serialized,
            InventorySlot slot, string id = null, uint item = OBJECT_INVALID)
        {
            if (!GetIsObjectValid(item))
                item = ObjectPlugin.Deserialize(serialized);

            id ??= GetIsObjectValid(item) ? _inventory.GetDroidItemId(item) : Guid.NewGuid().ToString();
            var retryKey = _droid.GetPendingItemRestoreKey(slot, id);
            if (GetIsObjectValid(item))
                SetLocalString(item, DroidService.DroidItemId, id);

            if (!GetIsObjectValid(item) || !ObjectPlugin.AcquireItem(droid, item) ||
                (GetIsObjectValid(item) && GetItemPossessor(item, true) != droid))
            {
                constructedDroid.Inventory.Remove(id);
                constructedDroid.Inventory[retryKey] = GetIsObjectValid(item) ? ObjectPlugin.Serialize(item) : serialized;
                if (GetIsObjectValid(item))
                    DestroyObject(item);
                SendMessageToPC(GetMaster(droid), "Some droid items could not be restored. They remain saved and will be retried on the next summon.");
                return;
            }

            constructedDroid.Inventory.Remove(retryKey);
            SetDroppableFlag(item, false);
            if (slot != InventorySlot.Invalid && GetIsObjectValid(item) && !GetIsObjectValid(GetItemInSlot(slot, droid)))
                CreaturePlugin.RunEquip(droid, item, slot);
        }
    }
}
