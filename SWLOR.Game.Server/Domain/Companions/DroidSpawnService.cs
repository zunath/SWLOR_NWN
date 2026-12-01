using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Summoning a droid: creates the creature from its controller item and gives it its stats, skin properties, perks, AI profile and
    /// event scripts. The saved equipment, inventory, appearance and the closing steps are restored by <see cref="IDroidRestoreService"/>;
    /// the controller data and the personality table are on the stay-part <see cref="DroidService"/>.
    /// </summary>
    public class DroidSpawnService : IDroidSpawnService
    {
        private readonly IGuiService _gui;
        private readonly ICreatureStatService _stat;
        private readonly IResistanceService _resistance;
        private readonly IPerkGrantedFeatService _perkGrantedFeat;
        private readonly IAIService _ai;
        private readonly IDroidService _droid;
        private readonly IDroidRestoreService _restore;

        public DroidSpawnService(
            IGuiService gui,
            ICreatureStatService stat,
            IResistanceService resistance,
            IPerkGrantedFeatService perkGrantedFeat,
            IAIService ai,
            IDroidService droid,
            IDroidRestoreService restore)
        {
            _gui = gui;
            _stat = stat;
            _resistance = resistance;
            _perkGrantedFeat = perkGrantedFeat;
            _ai = ai;
            _droid = droid;
            _restore = restore;
        }

        /// <summary>
        /// Spawns a droid NPC based on details found on the controller item.
        /// </summary>
        /// <param name="player">The player spawning the droid.</param>
        /// <param name="controller">The controller item</param>
        public void SpawnDroid(uint player, uint controller)
        {
            // Close AI programming if open.
            if (_gui.IsWindowOpen(player, GuiWindowType.DroidAI))
            {
                _gui.CloseWindow(player, GuiWindowType.DroidAI, player);
            }

            var details = _droid.LoadDroidItemPropertyDetails(controller);

            var droid = CreateObject(ObjectType.Creature, DroidService.DroidResref, GetLocation(player), true);
            SetLocalBool(droid, DroidService.DroidIsSpawning, true);
            var personality = _droid.GetPersonality(details.PersonalityType);

            var skin = GetItemInSlot(InventorySlot.CreatureArmor, droid);

            SetName(droid, string.IsNullOrWhiteSpace(details.CustomName)
                ? "Droid"
                : details.CustomName);

            // Raw stats
            CreaturePlugin.SetRawAbilityScore(droid, AbilityType.Might, details.MGT);
            CreaturePlugin.SetRawAbilityScore(droid, AbilityType.Perception, details.PER);
            CreaturePlugin.SetRawAbilityScore(droid, AbilityType.Vitality, details.VIT);
            CreaturePlugin.SetRawAbilityScore(droid, AbilityType.Willpower, details.WIL);
            CreaturePlugin.SetRawAbilityScore(droid, AbilityType.Agility, details.AGI);
            CreaturePlugin.SetRawAbilityScore(droid, AbilityType.Social, details.SOC);
            // Controller HP is the base contribution. Preserve the native Vitality
            // bonus in the final skin budget used by spawning and equipment changes.
            var maxHP = details.HP + GetAbilityModifier(AbilityType.Vitality, droid) * GetHitDice(droid);
            _stat.SetNPCMaxHitPoints(droid, maxHP, true);
            CreaturePlugin.SetBaseAC(droid, 10);
            CreaturePlugin.SetBaseAttackBonus(droid, 1);

            // Skin item properties
            var levelIP = ItemPropertyCustom(ItemPropertyType.NPCLevel, -1, details.Level);
            var hpIP = ItemPropertyCustom(ItemPropertyType.NPCHP, -1, maxHP);
            var stmIP = ItemPropertyCustom(ItemPropertyType.Stamina, -1, details.STM);

            BiowareXP2.IPSafeAddItemProperty(skin, levelIP, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, true);
            BiowareXP2.IPSafeAddItemProperty(skin, hpIP, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, true);
            BiowareXP2.IPSafeAddItemProperty(skin, stmIP, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, true);

            foreach (var (resistance, value) in details.Resistances)
            {
                var resistanceIP = ItemPropertyCustom(
                    ItemPropertyType.Resistance,
                    (int)resistance,
                    _resistance.EncodeItemPropertyCostTableValue(value));
                BiowareXP2.IPSafeAddItemProperty(skin, resistanceIP, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, false);
            }

            // Skin skills
            foreach (var (skill, level) in details.Skills)
            {
                var skillIP = ItemPropertyCustom(ItemPropertyType.NPCSkill, (int)skill, level);
                BiowareXP2.IPSafeAddItemProperty(skin, skillIP, 0.0f, AddItemPropertyPolicy.ReplaceExisting,  true, false);
            }

            // Perks
            foreach (var (perk, level) in details.Perks)
            {
                _perkGrantedFeat.SyncGrantedFeats(droid, perk, level, false);
            }

            _ai.SetAIProfile(droid, AIProfileType.DroidCompanion);

            // Scripts
            SetEventScript(droid, EventScript.Creature_OnBlockedByDoor, ScriptName.OnDroidBlocked);
            SetEventScript(droid, EventScript.Creature_OnEndCombatRound, ScriptName.OnDroidRoundEnd);
            SetEventScript(droid, EventScript.Creature_OnDialogue, ScriptName.OnDroidConversation);
            SetEventScript(droid, EventScript.Creature_OnDamaged, ScriptName.OnDroidDamaged);
            SetEventScript(droid, EventScript.Creature_OnDeath, ScriptName.OnDroidDeath);
            SetEventScript(droid, EventScript.Creature_OnDisturbed, ScriptName.OnDroidDisturbed);
            SetEventScript(droid, EventScript.Creature_OnHeartbeat, ScriptName.OnDroidHeartbeat);
            SetEventScript(droid, EventScript.Creature_OnMeleeAttacked, ScriptName.OnDroidAttacked);
            SetEventScript(droid, EventScript.Creature_OnRested, ScriptName.OnDroidRest);
            SetEventScript(droid, EventScript.Creature_OnSpawnIn, ScriptName.OnDroidSpawn);
            SetEventScript(droid, EventScript.Creature_OnSpellCastAt, ScriptName.OnDroidSpellCast);
            SetEventScript(droid, EventScript.Creature_OnUserDefined, ScriptName.OnDroidUserDefined);

            AssignCommand(droid, () => SpeakString(personality.GreetingPhrase()));

            AddHenchman(player, droid);
            SetLocalObject(player, DroidService.DroidObjectVariable, droid);
            SetLocalObject(player, DroidService.DroidControlItemVariable, controller);
            SetLocalObject(droid, DroidService.DroidControlItemVariable, controller);

            // Inventory / Equipment
            var constructedDroid = _droid.LoadConstructedDroid(controller);

            _restore.RestoreInventory(droid, player, controller, constructedDroid);
            _restore.RestoreAppearance(droid, controller, constructedDroid);
            _restore.FinishSpawn(droid);
        }
    }
}
