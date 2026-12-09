using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Gameplay;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Player droids: the logic and state that used to be static in <c>Service.Droid</c>, moved here unchanged. The event
    /// handlers run on the container's instance; static callers reach it through <c>GameServices.Droid</c>. The droid event
    /// handlers are on <see cref="DroidEventService"/>, the despawn and death code is on <see cref="DroidDespawnService"/>,
    /// summoning is on <see cref="DroidSpawnService"/> and <see cref="DroidRestoreService"/>, and the item sync and the saved item
    /// snapshot are on <see cref="DroidInventoryService"/>.
    /// </summary>
    public class DroidService : IDroidService
    {
        private readonly DroidControllerReader _reader;
        private readonly IItemInventoryService _itemInventory;

        public DroidService(IItemInventoryService itemInventory, IDroidInstructionsService instructions)
        {
            _itemInventory = itemInventory;
            _reader = new DroidControllerReader(instructions);
        }

        private readonly Dictionary<DroidPersonalityType, IDroidPersonality> _droidPersonalities = new();

        public const string DroidResref = "pc_droid";
        public const string DroidControlItemResref = ICompanionLookup.DroidControlItemResref;
        public const string DroidObjectVariable = "ACTIVE_DROID";
        public const string DroidControlItemVariable = DroidControllerReader.DroidControlItemVariable;
        private const string ConstructedDroidVariable = DroidControllerReader.ConstructedDroidVariable;
        public const string DroidIsSpawning = "DROID_IS_SPAWNING";
        public const string DroidItemId = "DROID_ITEM_ID";
        // Keep undeliverable returns in the existing inventory payloads so item migrations still visit them.
        public const string PendingItemReturnPrefix = "DROID_RETURN_ITEM:";
        public const string PendingItemRestorePrefix = "DROID_RESTORE_ITEM:";
        public const float RecastDelaySeconds = 1800f;

        public string GetInstructionDiscValidationError(uint user, uint item)
        {
            if (!GetIsObjectValid(item) || GetItemPossessor(item) != user)
                return "Select an instruction disc from your inventory.";

            if (GetResRef(item) == DroidControlItemResref)
                return "A droid controller cannot be used as an instruction disc.";

            for (var property = GetFirstItemProperty(item); GetIsItemPropertyValid(property); property = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(property) == ItemPropertyType.DroidInstruction)
                    return string.Empty;
            }

            return "That item is not a droid instruction disc.";
        }

        /// <summary>
        /// When the module loads, cache all relevant droid data into memory.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void CacheData()
        {
            CachePersonalities();
        }


        /// <summary>
        /// The personality that speaks a droid's phrases, from the table built at module load.
        /// </summary>
        /// <param name="type">The personality type saved on the droid.</param>
        public IDroidPersonality GetPersonality(DroidPersonalityType type) => _droidPersonalities[type];

        private void CachePersonalities()
        {
            _droidPersonalities[DroidPersonalityType.Geeky] = new DroidGeekyPersonality();
            _droidPersonalities[DroidPersonalityType.Prissy] = new DroidPrissyPersonality();
            _droidPersonalities[DroidPersonalityType.Sarcastic] = new DroidSarcasticPersonality();
            _droidPersonalities[DroidPersonalityType.Slang] = new DroidSlangPersonality();
            _droidPersonalities[DroidPersonalityType.Bland] = new DroidBlandPersonality();
            _droidPersonalities[DroidPersonalityType.Worshipful] = new DroidWorshipfulPersonality();
        }

        /// <summary>
        /// Determines if a creature is a droid.
        /// </summary>
        /// <param name="creature">The creature to check</param>
        /// <returns>true if droid, false otherwise</returns>
        public bool IsDroid(uint creature)
        {
            return GetResRef(creature) == DroidResref;
        }

        /// <summary>
        /// Whether a creature is an enemy or NPC machine (droid, robot, or construct) and so cannot bleed.
        /// Player characters and player droids keep their normal Bleed behavior.
        /// </summary>
        public bool IsBloodlessMachine(uint creature)
        {
            if (GetIsPC(creature) || IsDroid(creature))
                return false;

            var racialType = GetRacialType(creature);
            return racialType == RacialType.Droid ||
                   racialType == RacialType.Robot ||
                   racialType == RacialType.Construct;
        }

        /// <summary>
        /// Whether a droid is still being summoned and restoring its saved equipment.
        /// </summary>
        public bool IsSpawning(uint droid) => GetLocalBool(droid, DroidIsSpawning);

        /// <summary>
        /// Retrieves the controller item associated with a droid.
        /// If not found, OBJECT_INVALID will be returned.
        /// </summary>
        /// <param name="droid">The droid to check</param>
        /// <returns>The controller item or OBJECT_INVALID.</returns>
        public uint GetControllerItem(uint droid)
        {
            return _reader.GetControllerItem(droid);
        }

        /// <summary>
        /// Updates the controller-backed snapshot for an item currently equipped by a droid.
        /// </summary>
        /// <param name="droid">The droid wearing the item.</param>
        /// <param name="item">The equipped item to serialize.</param>
        public void UpdateEquippedItemSnapshot(uint droid, uint item)
        {
            if (!IsDroid(droid) || !GetIsObjectValid(item))
                return;

            var controller = GetControllerItem(droid);
            if (!GetIsObjectValid(controller))
                return;

            var slot = _itemInventory.GetItemSlot(droid, item);
            if (slot == InventorySlot.Invalid)
                return;

            var constructedDroid = LoadConstructedDroid(controller);
            if (!constructedDroid.EquippedItems.ContainsKey(slot))
                return;

            constructedDroid.EquippedItems[slot] = ObjectPlugin.Serialize(item);
            SaveConstructedDroid(controller, constructedDroid);
        }

        /// <summary>
        /// Loads item property details from a droid's controller item.
        /// </summary>
        /// <param name="controller">The controller item to read from.</param>
        /// <returns>Droid item property details.</returns>
        public DroidItemPropertyDetails LoadDroidItemPropertyDetails(uint controller) => _reader.LoadDroidItemPropertyDetails(controller);

        private static void AddResistanceBonus(IDictionary<ResistanceType, int> resistances, ResistanceType type, int value) =>
            DroidControllerReader.AddResistanceBonus(resistances, type, value);

        /// <summary>
        /// Loads item property details from a droid part item.
        /// </summary>
        /// <param name="item">The part item to read from</param>
        /// <returns>Droid part item property details</returns>
        public DroidPartItemPropertyDetails LoadDroidPartItemPropertyDetails(uint item)
        {
            var details = new DroidPartItemPropertyDetails();
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                var type = GetItemPropertyType(ip);

                if (type == ItemPropertyType.DroidStat)
                {
                    var subType = (DroidStatSubType)GetItemPropertySubType(ip);
                    var value = GetItemPropertyCostTableValue(ip);

                    switch (subType)
                    {
                        case DroidStatSubType.Tier:
                            details.Tier = Math.Clamp(value, 1, 5);
                            break;
                        case DroidStatSubType.AISlots:
                            details.AISlots += value;
                            break;
                        case DroidStatSubType.HP:
                            details.HP += value;
                            break;
                        case DroidStatSubType.STM:
                            details.STM += value;
                            break;
                        case DroidStatSubType.MGT:
                            details.MGT += value;
                            break;
                        case DroidStatSubType.PER:
                            details.PER += value;
                            break;
                        case DroidStatSubType.VIT:
                            details.VIT += value;
                            break;
                        case DroidStatSubType.WIL:
                            details.WIL += value;
                            break;
                        case DroidStatSubType.AGI:
                            details.AGI += value;
                            break;
                        case DroidStatSubType.SOC:
                            details.SOC += value;
                            break;
                        case DroidStatSubType.Armor:
                            details.Armor += value;
                            break;
                        case DroidStatSubType.ResistanceFire:
                            AddResistanceBonus(details.Resistances, ResistanceType.Fire, value);
                            break;
                        case DroidStatSubType.ResistancePoison:
                            AddResistanceBonus(details.Resistances, ResistanceType.Poison, value);
                            break;
                        case DroidStatSubType.ResistanceElectrical:
                            AddResistanceBonus(details.Resistances, ResistanceType.Electrical, value);
                            break;
                        case DroidStatSubType.ResistanceIce:
                            AddResistanceBonus(details.Resistances, ResistanceType.Ice, value);
                            break;
                        case DroidStatSubType.ResistanceMind:
                            AddResistanceBonus(details.Resistances, ResistanceType.Mind, value);
                            break;
                        case DroidStatSubType.ResistanceMobility:
                            AddResistanceBonus(details.Resistances, ResistanceType.Mobility, value);
                            break;
                        case DroidStatSubType.ResistanceTrauma:
                            AddResistanceBonus(details.Resistances, ResistanceType.Trauma, value);
                            break;
                        case DroidStatSubType.ResistanceDisruption:
                            AddResistanceBonus(details.Resistances, ResistanceType.Disruption, value);
                            break;
                        case DroidStatSubType.Vibroblade:
                            details.Vibroblade += value;
                            break;
                        case DroidStatSubType.Vibroknife:
                            details.Vibroknife += value;
                            break;
                        // Droids cannot use saber weapons. Parts built before the skills were removed may still carry them.
                        case DroidStatSubType.Lightsaber:
                        case DroidStatSubType.Saberstaff:
                            break;
                        case DroidStatSubType.HeavyVibroblade:
                            details.HeavyVibroblade += value;
                            break;
                        case DroidStatSubType.Spear:
                            details.Spear += value;
                            break;
                        case DroidStatSubType.TwinBlade:
                            details.TwinBlade += value;
                            break;
                        case DroidStatSubType.Katar:
                            details.Katar += value;
                            break;
                        case DroidStatSubType.Staff:
                            details.Staff += value;
                            break;
                        case DroidStatSubType.Pistol:
                            details.Pistol += value;
                            break;
                        case DroidStatSubType.Rifle:
                            details.Rifle += value;
                            break;
                        case DroidStatSubType.Throwing:
                            details.Throwing += value;
                            break;
                        case DroidStatSubType.Unarmed:
                            details.Unarmed += value;
                            break;
                        case DroidStatSubType.TwinPistol:
                            details.TwinPistol += value;
                            break;
                        default:
                            throw new ArgumentOutOfRangeException();
                    }
                }

                else if (type == ItemPropertyType.DroidPart)
                {
                    details.PartType = (DroidPartItemPropertySubType)GetItemPropertySubType(ip);
                }
            }
            details.Level = _reader.GetLevelOfTier(details.Tier);

            return details;
        }

        /// <summary>
        /// Retrieves the droid assigned to a player.
        /// Returns OBJECT_INVALID if a droid is not assigned.
        /// </summary>
        /// <param name="player">The player to retrieve from</param>
        /// <returns>The droid object or OBJECT_INVALID.</returns>
        public uint GetDroid(uint player)
        {
            var droid = GetLocalObject(player, DroidObjectVariable);

            return droid;
        }

        public string GetPendingItemRestoreKey(InventorySlot slot, string id) => PendingItemRestorePrefix + (int)slot + ":" + id;

        /// <summary>
        /// Loads constructed droid information stored as a local variable on the controller item.
        /// If this doesn't exist, a new object will be returned.
        /// </summary>
        /// <param name="controller">The controller item to read from.</param>
        /// <returns>A ConstructedDroid object.</returns>
        public ConstructedDroid LoadConstructedDroid(uint controller) => _reader.LoadConstructedDroid(controller);

        /// <summary>
        /// Saves constructed droid information onto a local variable on the controller item.
        /// </summary>
        /// <param name="controller">The controller item to write to.</param>
        /// <param name="constructedDroid">The constructed droid data to save.</param>
        public void SaveConstructedDroid(uint controller, ConstructedDroid constructedDroid)
        {
            var serialized = JsonConvert.SerializeObject(constructedDroid);
            SetLocalString(controller, ConstructedDroidVariable, serialized);
        }

        public void SaveInstructions(uint controller, ConstructedDroid constructedDroid)
        {
            // JSON is the authoritative loadout; properties mirror it for item inspection.
            var properties = new List<SWLOR.NWN.API.Engine.ItemProperty>();
            for (var property = GetFirstItemProperty(controller); GetIsItemPropertyValid(property); property = GetNextItemProperty(controller))
                if (GetItemPropertyType(property) == ItemPropertyType.DroidInstruction)
                    properties.Add(property);
            foreach (var property in properties)
                RemoveItemProperty(controller, property);
            foreach (var instruction in constructedDroid.ActivePerks)
                AddItemProperty(DurationType.Permanent,
                    ItemPropertyCustom(ItemPropertyType.DroidInstruction, (int)instruction.Perk, instruction.Level), controller);
            SaveConstructedDroid(controller, constructedDroid);
        }

    }
}
