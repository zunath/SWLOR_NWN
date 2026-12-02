using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using ItemProperty = SWLOR.NWN.API.Engine.ItemProperty;

namespace SWLOR.Game.Server.Feature
{
    public static class EquipmentStats
    {
        private delegate void ApplyStatChangeDelegate(uint player, uint item, ItemProperty ip, bool isAdding);
        private static readonly Dictionary<ItemPropertyType, ApplyStatChangeDelegate> _statChangeActions = new();

        /// <summary>
        /// The item property types equipping adds to the wearer.
        /// </summary>
        public static IReadOnlyCollection<ItemPropertyType> HandledPropertyTypes => _statChangeActions.Keys;

        /// <summary>
        /// When the module loads, cache the actions taken for each type of custom item property.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterStatActions()
        {
            _statChangeActions[ItemPropertyType.HPBonus] = ApplyHPBonus;
            _statChangeActions[ItemPropertyType.FP] = ApplyFPBonus;
            _statChangeActions[ItemPropertyType.FPRegen] = ApplyFPRegenBonus;
            _statChangeActions[ItemPropertyType.Stamina] = ApplySTMBonus;
            _statChangeActions[ItemPropertyType.STMRegen] = ApplySTMRegenBonus;
            _statChangeActions[ItemPropertyType.CombatReadiness] = ApplyCombatReadiness;
            _statChangeActions[ItemPropertyType.Attack] = ApplyAttack;
            _statChangeActions[ItemPropertyType.Accuracy] = ApplyAccuracy;
            _statChangeActions[ItemPropertyType.ForceAttack] = ApplyForceAttack;
            _statChangeActions[ItemPropertyType.Defense] = ApplyDefense;
            _statChangeActions[ItemPropertyType.Resistance] = ApplyResistance;
            _statChangeActions[ItemPropertyType.Evasion] = ApplyEvasion;
            _statChangeActions[ItemPropertyType.Control] = ApplyControl;
            _statChangeActions[ItemPropertyType.Craftsmanship] = ApplyCraftsmanship;
            _statChangeActions[ItemPropertyType.CPBonus] = ApplyCPBonus;
            _statChangeActions[ItemPropertyType.Stealth] = ApplyStealth;
            _statChangeActions[ItemPropertyType.Detection] = ApplyDetection;
            _statChangeActions[ItemPropertyType.TrapBonus] = ApplyTrapBonus;
            _statChangeActions[ItemPropertyType.Disarm] = ApplyTrapDisarm;
            _statChangeActions[ItemPropertyType.PoisonBonus] = ApplyPoisonBonus;
            _statChangeActions[ItemPropertyType.Lockpicking] = ApplyLockpicking;
        }

        private static void ReapplyNPCStat(uint npc, ItemPropertyType ipType, int amount, bool isAdding)
        {
            var skin = GetItemInSlot(InventorySlot.CreatureArmor, npc);
            var value = 0;

            for (var ip = GetFirstItemProperty(skin); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(skin))
            {
                var type = GetItemPropertyType(ip);
                if (type == ipType)
                {
                    value += GetItemPropertyCostTableValue(ip);
                }
            }

            if (isAdding)
            {
                value += amount;
            }
            else
            {
                value -= amount;
            }

            if (value <= 0)
            {
                BiowareXP2.IPRemoveMatchingItemProperties(skin, ipType, DurationType.Invalid, -1);
            }
            else
            {
                var itemProperty = ItemPropertyCustom(ipType, -1, value);
                BiowareXP2.IPSafeAddItemProperty(skin, itemProperty, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, true);
            }
        }

        private const string DisplacedRecordStatsVariable = "EQUIPMENT_DISPLACED_RECORD_STATS";
        private const string DisplacedHPBonusVariable = "EQUIPMENT_DISPLACED_HP_BONUS";

        /// <summary>
        /// Returns true if an item has an HP bonus.
        /// </summary>
        private static bool HasHPBonus(uint item)
        {
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.HPBonus)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Remembers that an equip is replacing an item with an HP bonus, so the completed change rebuilds the maximum.
        /// </summary>
        private static void MarkDisplacedHPBonus(uint creature, uint displaced)
        {
            if (GetIsObjectValid(displaced) && HasHPBonus(displaced))
                SetLocalBool(creature, DisplacedHPBonusVariable, true);
        }

        /// <summary>
        /// The equipment records an item's properties feed.
        /// </summary>
        private static EquipmentRecordStats GetRecordStats(uint item)
        {
            var stats = EquipmentRecordStats.None;
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                stats |= EquipmentStatTotals.GetRecordStat(GetItemPropertyType(ip));
            }

            return stats;
        }

        /// <summary>
        /// When an item is equipped, if it has any custom status, apply them now.
        /// This should be run in the "after" event because any restrictions should be checked first.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSWLORItemEquipValidBefore)]
        public static void ApplyStats()
        {
            var creature = OBJECT_SELF;
            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
            var slot = (InventorySlot)Convert.ToInt32(EventsPlugin.GetEventData("SLOT"));

            // The unequip event doesn't fire if an item is being swapped out.
            // If there's an item in the slot, run the stat removals first.
            var existingItemInSlot = GetItemInSlot(slot, creature);
            // Possessed NPCs too: their maximum HP is rebuilt after the change, which names only the incoming item.
            MarkDisplacedHPBonus(creature, existingItemInSlot);
            if (GetIsDM(creature) || GetIsDMPossessed(creature)) return;

            if (GetIsObjectValid(existingItemInSlot))
            {
                ApplyItemStats(creature, existingItemInSlot, false);
                // The after event names only the incoming item; remember the records the displaced one fed.
                SetLocalInt(creature, DisplacedRecordStatsVariable,
                    GetLocalInt(creature, DisplacedRecordStatsVariable) | (int)GetRecordStats(existingItemInSlot));
            }

            ApplyItemStats(creature, item, true);
        }

        /// <summary>
        /// When an item is unequipped, if it has any custom stats, remove them now.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemUnequipBefore)]
        public static void RemoveStats()
        {
            var creature = OBJECT_SELF;
            if (GetIsDM(creature) || GetIsDMPossessed(creature)) return;

            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
            // The native unequip raises this event for any item it is asked to unequip, including one that is
            // no longer worn, such as the second of two queued unequips. Only a worn item has stats to remove.
            if (Item.GetItemSlot(creature, item) == InventorySlot.Invalid)
                return;

            ApplyItemStats(creature, item, false);
        }

        /// <summary>
        /// Adds or removes every stat an item grants its wearer, exactly as equipping or unequipping it does.
        /// A Power Glove's stats count once per hand.
        /// </summary>
        /// <param name="creature">The wearer</param>
        /// <param name="item">The equipped item</param>
        /// <param name="isAdding">If true, the item's stats are added, if false they're removed</param>
        public static void ApplyItemStats(uint creature, uint item, bool isAdding)
        {
            var baseItem = GetBaseItemType(item);
            if (baseItem == BaseItem.CompanionPistol) return;
            var copies = PowerGloveEquipment.GetEquipmentStatCopies(baseItem);
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (!_statChangeActions.TryGetValue(GetItemPropertyType(ip), out var action)) continue;
                for (var copy = 0; copy < copies; copy++)
                    action(creature, item, ip, isAdding);
            }
        }

        /// <summary>
        /// Adds or removes one amount of a stat for an equipped item, as a property of that size would on equip or unequip.
        /// </summary>
        /// <param name="creature">The wearer</param>
        /// <param name="item">The equipped item the amount belongs to</param>
        /// <param name="type">The stat's item property type</param>
        /// <param name="subtype">The property subtype, such as the Defense damage type</param>
        /// <param name="amount">The amount to add or remove</param>
        /// <param name="isAdding">If true, the amount is added, if false it's removed</param>
        public static void ApplyStatAmount(uint creature, uint item, ItemPropertyType type, int subtype, int amount, bool isAdding)
        {
            var baseItem = GetBaseItemType(item);
            if (baseItem == BaseItem.CompanionPistol) return;
            if (amount <= 0 || !_statChangeActions.TryGetValue(type, out var action))
                return;
            for (var copy = 0; copy < PowerGloveEquipment.GetEquipmentStatCopies(baseItem); copy++)
                action(creature, item, ItemPropertyCustom(type, subtype, amount), isAdding);
        }

        [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        public static void RefreshCombatReadinessAfterEquipmentChange()
        {
            // The native slots now describe the completed change. Reconciliation
            // also handles failed attempts and repeated events without delta drift.
            Stat.RefreshCombatReadinessEquipment(OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        public static void RefreshMaxHPAfterEquipmentChange()
        {
            // HP bonuses are added and removed before the change completes, so a failed change
            // leaves the record off. Rebuild it from the slots.
            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
            // The incoming item, or the one it replaced (the swap raises no unequip event for it).
            var displacedHPBonus = GetLocalBool(OBJECT_SELF, DisplacedHPBonusVariable);
            DeleteLocalBool(OBJECT_SELF, DisplacedHPBonusVariable);
            if (!displacedHPBonus && !HasHPBonus(item))
                return;

            // NPCs, including one a DM possesses, add nothing before the change: rebuild from the worn gear now.
            if (Stat.IsNPCHitPointHolder(OBJECT_SELF))
            {
                Stat.RefreshNPCMaxHitPoints(OBJECT_SELF);
                return;
            }

            // The status window refreshed before the change, from the uncorrected maximum.
            if (Stat.RefreshPlayerMaxHP(OBJECT_SELF))
                Gui.PublishRefreshEvent(OBJECT_SELF, new PlayerStatusRefreshEvent(PlayerStatusRefreshEvent.StatType.HP));
        }

        [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        public static void RefreshEquipmentRecordsAfterEquipmentChange()
        {
            // Every record summed from gear is added and removed before the change completes.
            // Rebuild the ones this item, and any item it displaced, feed from the slots.
            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
            var stats = GetRecordStats(item) | (EquipmentRecordStats)GetLocalInt(OBJECT_SELF, DisplacedRecordStatsVariable);
            DeleteLocalInt(OBJECT_SELF, DisplacedRecordStatsVariable);

            var corrected = Stat.RefreshPlayerEquipmentStats(OBJECT_SELF, stats);
            // The status window refreshed before the change, from the uncorrected maximums.
            if (corrected.HasFlag(EquipmentRecordStats.FP))
                Gui.PublishRefreshEvent(OBJECT_SELF, new PlayerStatusRefreshEvent(PlayerStatusRefreshEvent.StatType.FP));
            if (corrected.HasFlag(EquipmentRecordStats.Stamina))
                Gui.PublishRefreshEvent(OBJECT_SELF, new PlayerStatusRefreshEvent(PlayerStatusRefreshEvent.StatType.STM));
        }

        /// <summary>
        /// Applies or removes an HP bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change.</param>
        /// <param name="isAdding">If true, we're adding the HP, if false we're removing it</param>
        private static void ApplyHPBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            // An NPC's maximum HP is rebuilt from its worn gear once the change completes
            // (RefreshMaxHPAfterEquipmentChange), so only players add and remove it here.
            if (GetIsDM(creature) || GetIsDMPossessed(creature) || !GetIsPC(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);
            var playerId = GetObjectUUID(creature);
            var dbPlayer = DB.Get<Player>(playerId);

            if (isAdding)
            {
                Stat.AdjustPlayerMaxHP(dbPlayer, creature, amount);
            }
            else
            {
                Stat.AdjustPlayerMaxHP(dbPlayer, creature, -amount);
            }

            DB.Set(dbPlayer);
        }

        /// <summary>
        /// Applies or removes an FP bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the FP, if false we're removing it</param>
        private static void ApplyFPBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustPlayerMaxFP(dbPlayer, amount, creature);
                }
                else
                {
                    Stat.AdjustPlayerMaxFP(dbPlayer, -amount, creature);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.FP, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes an FP Regen bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the FP Regen, if false we're removing it</param>
        private static void ApplyFPRegenBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustFPRegen(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustFPRegen(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.FPRegen, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes a STM bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the FP, if false we're removing it</param>
        private static void ApplySTMBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustPlayerMaxSTM(dbPlayer, amount, creature);
                }
                else
                {
                    Stat.AdjustPlayerMaxSTM(dbPlayer, -amount, creature);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Stamina, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes a STM Regen bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the FP Regen, if false we're removing it</param>
        private static void ApplySTMRegenBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustSTMRegen(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustSTMRegen(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.STMRegen, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes a combat readiness bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the bonus, if false we're removing it.</param>
        private static void ApplyCombatReadiness(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            // Player equipment totals are refreshed after the native operation.
            // Updating them during validation can persist a change that never occurs.
            if (GetIsPC(creature) || GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);
            ReapplyNPCStat(creature, ItemPropertyType.CombatReadiness, amount, isAdding);
        }

        /// <summary>
        /// Applies or removes attack bonuses. This affects the end result of the damage calculation (not to be confused with Accuracy, which affects the chance to hit).
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the attack, if false we're removing it.</param>
        private static void ApplyAttack(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustAttack(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustAttack(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Attack, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes accuracy granted by non-weapon equipment, which applies to every attack.
        /// Accuracy on a weapon only applies to that weapon's attacks, so it is read from the weapon when attacking instead.
        /// Creature skins are skipped because their accuracy is read directly as the NPC's total.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the accuracy, if false we're removing it.</param>
        private static void ApplyAccuracy(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var baseItemType = GetBaseItemType(item);
            if (Item.IsAttackWeaponType(baseItemType) || baseItemType == BaseItem.CreatureItem)
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustAccuracy(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustAccuracy(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Accuracy, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes force attack bonuses. This affects the end result of the damage calculation (not to be confused with Accuracy, which affects the chance to hit).
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the force attack, if false we're removing it.</param>
        private static void ApplyForceAttack(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustForceAttack(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustForceAttack(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.ForceAttack, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes defense toward a particular damage type on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the defense, if false we're removing it.</param>
        private static void ApplyDefense(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);
            var damageType = (CombatDamageType)GetItemPropertySubType(ip);
            if (!damageType.IsDefenseDamageType())
                return;

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustDefense(dbPlayer, damageType, amount);
                }
                else
                {
                    Stat.AdjustDefense(dbPlayer, damageType, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                var skin = GetItemInSlot(InventorySlot.CreatureArmor, creature);
                var value = 0;
                for (var defenseIP = GetFirstItemProperty(skin); GetIsItemPropertyValid(defenseIP); defenseIP = GetNextItemProperty(skin))
                {
                    if (GetItemPropertyType(defenseIP) == ItemPropertyType.Defense)
                    {
                        var subType = (CombatDamageType)GetItemPropertySubType(defenseIP);

                        if (subType == damageType)
                        {
                            value += GetItemPropertyCostTableValue(defenseIP);
                        }
                    }
                }

                if (isAdding)
                {
                    value += amount;
                }
                else
                {
                    value -= amount;
                }

                if (value <= 0)
                {
                    BiowareXP2.IPRemoveMatchingItemProperties(skin, ItemPropertyType.Defense, DurationType.Invalid, (int)damageType);
                }
                else
                {
                    var newIP = ItemPropertyCustom(ItemPropertyType.Defense, (int)damageType, value);
                    BiowareXP2.IPSafeAddItemProperty(skin, newIP, 0f, AddItemPropertyPolicy.ReplaceExisting, true, false);
                }
            }
        }

        /// <summary>
        /// Applies or removes resistance toward a particular elemental or status type on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the resistance, if false we're removing it.</param>
        private static void ApplyResistance(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = Resistance.DecodeItemPropertyCostTableValue(GetItemPropertyCostTableValue(ip));
            var resistanceType = (ResistanceType)GetItemPropertySubType(ip);
            if (!Resistance.IsValidResistanceType(resistanceType))
                return;

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Resistance.AdjustResistance(dbPlayer, resistanceType, amount);
                }
                else
                {
                    Resistance.AdjustResistance(dbPlayer, resistanceType, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                var skin = GetItemInSlot(InventorySlot.CreatureArmor, creature);
                var value = 0;
                for (var resistanceIP = GetFirstItemProperty(skin); GetIsItemPropertyValid(resistanceIP); resistanceIP = GetNextItemProperty(skin))
                {
                    if (GetItemPropertyType(resistanceIP) == ItemPropertyType.Resistance)
                    {
                        var subType = (ResistanceType)GetItemPropertySubType(resistanceIP);

                        if (subType == resistanceType)
                        {
                            value += Resistance.DecodeItemPropertyCostTableValue(GetItemPropertyCostTableValue(resistanceIP));
                        }
                    }
                }

                if (isAdding)
                {
                    value += amount;
                }
                else
                {
                    value -= amount;
                }

                if (value == 0)
                {
                    BiowareXP2.IPRemoveMatchingItemProperties(skin, ItemPropertyType.Resistance, DurationType.Invalid, (int)resistanceType);
                }
                else
                {
                    var newIP = ItemPropertyCustom(
                        ItemPropertyType.Resistance,
                        (int)resistanceType,
                        Resistance.EncodeItemPropertyCostTableValue(value));
                    BiowareXP2.IPSafeAddItemProperty(skin, newIP, 0f, AddItemPropertyPolicy.ReplaceExisting, true, false);
                }
            }
        }

        /// <summary>
        /// Applies or removes evasion on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the evasion, if false we're removing it.</param>
        private static void ApplyEvasion(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustEvasion(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustEvasion(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Evasion, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes stealth on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the stealth, if false we're removing it.</param>
        private static void ApplyStealth(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustStealth(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustStealth(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Stealth, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes detection on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the detection, if false we're removing it.</param>
        private static void ApplyDetection(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustDetection(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustDetection(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Detection, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes trap bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the trap bonus, if false we're removing it.</param>
        private static void ApplyTrapBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustTrapBonus(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustTrapBonus(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.TrapBonus, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes trap disarm on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the trap disarm, if false we're removing it.</param>
        private static void ApplyTrapDisarm(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustTrapDisarm(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustTrapDisarm(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Disarm, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes poison bonus on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the poison bonus, if false we're removing it.</param>
        private static void ApplyPoisonBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustPoisonBonus(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustPoisonBonus(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.PoisonBonus, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes lockpicking on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the lockpicking, if false we're removing it.</param>
        private static void ApplyLockpicking(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);

                if (isAdding)
                {
                    Stat.AdjustLockpicking(dbPlayer, amount);
                }
                else
                {
                    Stat.AdjustLockpicking(dbPlayer, -amount);
                }

                DB.Set(dbPlayer);
            }
            else
            {
                ReapplyNPCStat(creature, ItemPropertyType.Lockpicking, amount, isAdding);
            }
        }

        /// <summary>
        /// Applies or removes control on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding control, if false we're removing it.</param>
        private static void ApplyControl(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);
                var subType = GetItemPropertySubType(ip);
                var skillType = SkillType.Invalid;

                // Types are defined in iprp_crafttype.2da
                switch (subType)
                {
                    case 1:
                        skillType = SkillType.Smithery;
                        break;
                    case 2:
                        skillType = SkillType.Engineering;
                        break;
                    case 3:
                        skillType = SkillType.Fabrication;
                        break;
                    case 4:
                        skillType = SkillType.Agriculture;
                        break;
                }

                if (skillType == SkillType.Invalid)
                {
                    throw new Exception($"Unable to determine skill type for {nameof(ApplyControl)}");
                }

                if (isAdding)
                {
                    Stat.AdjustControl(dbPlayer, skillType, amount);
                }
                else
                {
                    Stat.AdjustControl(dbPlayer, skillType, -amount);
                }

                DB.Set(dbPlayer);
            }
        }

        /// <summary>
        /// Applies or removes craftsmanship on a creature.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding craftsmanship, if false we're removing it.</param>
        private static void ApplyCraftsmanship(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);
                var subType = GetItemPropertySubType(ip);
                var skillType = SkillType.Invalid;

                // Types are defined in iprp_crafttype.2da
                switch (subType)
                {
                    case 1:
                        skillType = SkillType.Smithery;
                        break;
                    case 2:
                        skillType = SkillType.Engineering;
                        break;
                    case 3:
                        skillType = SkillType.Fabrication;
                        break;
                    case 4:
                        skillType = SkillType.Agriculture;
                        break;
                }
                if (isAdding)
                {
                    Stat.AdjustCraftsmanship(dbPlayer, skillType, amount);
                }
                else
                {
                    Stat.AdjustCraftsmanship(dbPlayer, skillType, -amount);
                }

                DB.Set(dbPlayer);
            }
        }
        /// <summary>
        /// Applies or removes CP bonuses on a player.
        /// </summary>
        /// <param name="creature">The creature to adjust</param>
        /// <param name="item">The item being equipped or unequipped</param>
        /// <param name="ip">The item property associated with this change</param>
        /// <param name="isAdding">If true, we're adding the CP bonus, if false we're removing it.</param>
        private static void ApplyCPBonus(uint creature, uint item, ItemProperty ip, bool isAdding)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var amount = GetItemPropertyCostTableValue(ip);

            if (GetIsPC(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);
                var subType = GetItemPropertySubType(ip);
                var skillType = SkillType.Invalid;

                // Types are defined in iprp_crafttype.2da
                switch (subType)
                {
                    case 1:
                        skillType = SkillType.Smithery;
                        break;
                    case 2:
                        skillType = SkillType.Engineering;
                        break;
                    case 3:
                        skillType = SkillType.Fabrication;
                        break;
                    case 4:
                        skillType = SkillType.Agriculture;
                        break;
                }
                if (isAdding)
                {
                    Stat.AdjustCPBonus(dbPlayer, skillType, amount);
                }
                else
                {
                    Stat.AdjustCPBonus(dbPlayer, skillType, -amount);
                }

                DB.Set(dbPlayer);
            }
        }
    }
}
