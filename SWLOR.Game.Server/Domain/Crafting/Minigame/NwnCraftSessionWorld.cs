using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Domain.Crafting.Minigame;

/// <summary>The game-engine side of a craft session. The rules it carries out are in <see cref="CraftSessionLifecycle"/>.</summary>
public sealed class NwnCraftSessionWorld : ICraftSessionWorld
{
    private readonly ICraftEnhancementPropertyService _craftEnhancementProperty;
    private readonly IDBService _db;
    private readonly IItemInventoryService _itemInventory;
    private readonly INamedAnimationService _namedAnimation;
    private readonly ISkillXPService _skillXP;
    private readonly ICraftEnhancementReaderService _craftEnhancementReader;
    private readonly ICraftService _craft;

    /// <summary>The one world of the generation: <see cref="SWLOR.Game.Server.Domain.Crafting.CraftService"/> builds and owns it, because it keeps the properties of the item being crafted.</summary>
    public NwnCraftSessionWorld(
        ICraftEnhancementPropertyService craftEnhancementProperty,
        IDBService db,
        IItemInventoryService itemInventory,
        INamedAnimationService namedAnimation,
        ISkillXPService skillXP,
        ICraftEnhancementReaderService craftEnhancementReader,
        ICraftService craft)
    {
        _craftEnhancementProperty = craftEnhancementProperty;
        _db = db;
        _itemInventory = itemInventory;
        _namedAnimation = namedAnimation;
        _skillXP = skillXP;
        _craftEnhancementReader = craftEnhancementReader;
        _craft = craft;
    }

    /// <summary>The craft file sequence each character file carried when a player logged in with it, until they enter the module.</summary>
    public LoadedCraftFileSequences LoadedFileSequences { get; } = new();

    private readonly BlueprintBonuses BlueprintBonusPicker = new();

    /// <summary>
    /// The properties a finished item will carry, settled in memory while the craft applies its enhancements and blueprint bonuses and
    /// written once in <see cref="PrepareUnits"/> (see <see cref="SWLOR.Game.Server.Domain.Crafting.CraftService.MergeCraftedItemProperty"/> for why the item is never edited
    /// in place).
    /// </summary>
    private readonly Dictionary<uint, List<ItemProperty>> _craftedProperties = new();

    private const string StationAnimationVariable = "CRAFT_STATION_ANIMATION";
    private const string PersistPendingVariable = "CRAFT_PERSIST_PENDING";
    private const float PersistDelaySeconds = 0.1f;

    public DateTime UtcNow => Clock.UtcNow;

    public RecipeDetail GetRecipe(RecipeType recipe) => _craft.GetRecipe(recipe);

    public bool CanCraft(uint player, RecipeType recipe) => _craft.CanPlayerCraftRecipe(player, recipe);

    public string ValidateBlueprint(uint player, uint blueprintItem, RecipeType recipe)
    {
        if (!GetIsObjectValid(blueprintItem) || GetItemPossessor(blueprintItem) != player)
            return "The blueprint must be in your inventory.";

        var details = _craft.GetBlueprintDetails(blueprintItem);
        if (details.Recipe != recipe)
            return "The blueprint is for a different recipe.";

        if (details.LicensedRuns <= 0)
            return "No licensed runs remaining!";

        if (GetGold(player) < _craft.CalculateBlueprintCraftCreditCost(blueprintItem))
            return "Insufficient credits!";

        return string.Empty;
    }

    public BlueprintDetail ChargeBlueprint(uint player, uint blueprintItem)
    {
        var cost = _craft.CalculateBlueprintCraftCreditCost(blueprintItem);
        AssignCommand(player, () => TakeGoldFromCreature(cost, player, true));

        var details = _craft.GetBlueprintDetails(blueprintItem);
        details.LicensedRuns--;
        _craft.SetBlueprintDetails(blueprintItem, details);
        SendMessageToPC(player, $"Remaining licensed runs: {details.LicensedRuns}");

        return details;
    }

    public bool TryTakeComponents(uint player, RecipeDetail recipe, List<string> taken)
    {
        var stacks = new List<uint>();
        for (var item = GetFirstItemInInventory(player); GetIsObjectValid(item); item = GetNextItemInInventory(player))
        {
            if (recipe.Components.ContainsKey(GetResRef(item)))
                stacks.Add(item);
        }

        // Plan from the last stack to the first; nothing is touched until every component is found.
        var remaining = recipe.Components.ToDictionary(x => x.Key, y => y.Value);
        var plan = new List<(uint Stack, int Quantity)>();
        for (var index = stacks.Count - 1; index >= 0; index--)
        {
            var resref = GetResRef(stacks[index]);
            if (!remaining.TryGetValue(resref, out var needed))
                continue;

            var quantity = Math.Min(GetItemStackSize(stacks[index]), needed);
            plan.Add((stacks[index], quantity));

            if (needed - quantity <= 0)
                remaining.Remove(resref);
            else
                remaining[resref] = needed - quantity;
        }

        if (remaining.Count > 0)
            return false;

        foreach (var (stack, quantity) in plan)
        {
            var stackSize = GetItemStackSize(stack);
            if (quantity < stackSize)
            {
                SetItemStackSize(stack, quantity);
                taken.Add(ObjectPlugin.Serialize(stack));
                SetItemStackSize(stack, stackSize - quantity);
            }
            else
            {
                taken.Add(ObjectPlugin.Serialize(stack));
                DestroyObject(stack);
            }
        }

        return true;
    }

    public bool HasEnhancement(uint player, uint item) => GetIsObjectValid(item) && GetItemPossessor(item) == player;

    public string TakeEnhancement(uint player, uint item)
    {
        var serialized = ObjectPlugin.Serialize(item);
        DestroyObject(item);
        return serialized;
    }

    public bool TryReturnItem(uint player, string serialized)
    {
        var item = ObjectPlugin.Deserialize(serialized);
        if (GetIsObjectValid(item))
            return _itemInventory.TryAcquireItem(player, item);

        // Data that no longer loads can never be returned; dropping it keeps the player from being told about it forever.
        Log.Write(LogGroup.Error, $"A saved craft item for {GetObjectUUID(player)} could not be restored and was dropped.", true);
        return true;
    }

    public void BeginStationWork(uint player)
    {
        var effect = TagEffect(EffectCutsceneImmobilize(), PlayerActivityEffectTag.CraftingImmobilize);
        ApplyEffectToObject(DurationType.Permanent, effect, player);

        // Separate from the immobilize: the engine rejects a ghost on a ghosted player, and a linked immobilize with it.
        PlayerTemporaryEffectsService.ApplyCutsceneGhostToPlayer(player);
    }

    public void PlayStationWork(uint player, SkillType skill)
    {
        // A second craft at the station replaces the first one's loop instead of stacking on it.
        StopStationAnimation(player);

        var clip = WorkAnimation.ForStation(skill);
        if (clip == null || !_namedAnimation.CanLoop(player))
            return;

        var token = _namedAnimation.Play(player, clip, WorkAnimation.StationLoopSeconds);
        if (!string.IsNullOrEmpty(token))
            SetLocalString(player, StationAnimationVariable, token);
    }

    /// <summary>True while a station work clip started by <see cref="PlayStationWork"/> is the player's.</summary>
    public bool IsStationWorkPlaying(uint player) => !string.IsNullOrEmpty(GetLocalString(player, StationAnimationVariable));

    public void EndStationWork(uint player)
    {
        RemoveEffectByTag(player, PlayerActivityEffectTag.CraftingImmobilize);
        StopStationAnimation(player);
    }

    private void StopStationAnimation(uint player)
    {
        var token = GetLocalString(player, StationAnimationVariable);
        if (string.IsNullOrEmpty(token))
            return;

        DeleteLocalString(player, StationAnimationVariable);
        _namedAnimation.StopIfCurrent(player, token);
    }

    public uint CreateCraftedItem(uint player, RecipeDetail recipe)
    {
        var item = CreateItemOnObject(recipe.Resref, player, recipe.Quantity);
        SetLocalBool(item, Domain.Items.ItemService.PlayerProducedItemVariable, true);
        return item;
    }

    public uint CreateFinishedItem(RecipeDetail recipe)
    {
        var item = CreateItemOnObject(recipe.Resref, GetObjectByTag("TEMP_ITEM_STORAGE"), Math.Max(1, recipe.Quantity));
        SetLocalBool(item, Domain.Items.ItemService.PlayerProducedItemVariable, true);
        return item;
    }

    public List<CraftedUnit> PrepareUnits(uint player, uint item, RecipeDetail recipe)
    {
        var units = new List<CraftedUnit>();
        if (!GetIsObjectValid(item))
        {
            Log.Write(LogGroup.Error, $"The finished item '{recipe.Resref}' for {GetObjectUUID(player)} could not be created.", true);
            return units;
        }

        item = WriteCraftedProperties(item);
        var made = new List<uint> { item };
        var stacks = StringToInt(Get2DAString("baseitems", "Stacking", (int)GetBaseItemType(item))) > 1;
        if (!stacks)
        {
            var storage = GetObjectByTag("TEMP_ITEM_STORAGE");
            for (var unit = 1; unit < Math.Max(1, recipe.Quantity); unit++)
                made.Add(CopyItem(item, storage, true));
        }

        // A copy that could not be made stands as the finished item's serialized form, to be held.
        var serialized = ObjectPlugin.Serialize(item);
        foreach (var unit in made)
            units.Add(new CraftedUnit(unit, GetIsObjectValid(unit) ? ObjectPlugin.Serialize(unit) : serialized));

        return units;
    }

    public bool DeliverUnit(uint player, CraftedUnit unit)
    {
        if (!GetIsObjectValid(unit.Item))
            return false;

        // The engine will not acquire an item that the temporary storage holds, even into an empty inventory, so the unit is
        // delivered as a copy made from the serialized form the record lists, which nothing holds.
        DestroyObject(unit.Item);
        return _itemInventory.TryAcquireItem(player, ObjectPlugin.Deserialize(unit.Serialized));
    }

    public void ApplyVendorValue(uint item, int addGoldPiece) => ItemPlugin.SetAddGoldPieceValue(item, addGoldPiece);

    public void ApplyEnhancement(uint item, string serializedEnhancement, RecipeDetail recipe)
    {
        var enhancement = ObjectPlugin.Deserialize(serializedEnhancement);
        if (!GetIsObjectValid(enhancement))
            return;

        var reading = _craftEnhancementReader.Read(enhancement, recipe);
        DestroyObject(enhancement);

        var properties = CraftedProperties(item);
        foreach (var property in reading.Properties)
            _craftEnhancementProperty.MergeCraftedItemProperty(properties, property);
    }

    /// <summary>The properties the finished item will carry, starting from the ones its template gave it.</summary>
    private List<ItemProperty> CraftedProperties(uint item)
    {
        if (_craftedProperties.TryGetValue(item, out var properties))
            return properties;

        properties = new List<ItemProperty>();
        for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            properties.Add(ip);
        _craftedProperties[item] = properties;
        return properties;
    }

    /// <summary>
    /// Writes the settled properties onto the finished item without removing any: the item is remade from its own saved form with an
    /// empty property list, so everything else it carries (locals, description, charges, vendor value) is kept, and each settled
    /// property is added once. Returns the item to deliver, which is the same item when the craft changed no property.
    /// </summary>
    private uint WriteCraftedProperties(uint item)
    {
        if (!_craftedProperties.Remove(item, out var properties))
            return item;

        var storage = GetObjectByTag("TEMP_ITEM_STORAGE");
        var saved = ObjectToJson(item, true);
        var list = JsonParse("{\"type\":\"list\",\"value\":[]}");
        var remade = JsonToObject(JsonObjectSet(saved, "PropertiesList", list), GetLocation(storage), storage, true);
        if (!GetIsObjectValid(remade))
        {
            Log.Write(LogGroup.Error, $"The finished item '{GetResRef(item)}' could not be remade with its crafted properties.", true);
            return item;
        }

        foreach (var property in properties)
            AddItemProperty(DurationType.Permanent, property, remade);

        DestroyObject(item);
        return remade;
    }

    public void ApplyFoodBonus(uint item, int durationSeconds, int bonusCharges)
    {
        if (durationSeconds > 0)
        {
            SetLocalInt(item, CraftOutcomeRules.FoodDurationBonusSecondsVariable, durationSeconds);
            SetDescription(item, FoodDurationText.AppendTo(GetDescription(item), durationSeconds));
        }

        if (bonusCharges > 0)
            SetItemCharges(item, GetItemCharges(item) + bonusCharges);
    }

    public void ApplyBlueprintBonuses(uint player, uint item, RecipeDetail recipe, BlueprintDetail blueprint)
    {
        for (var currentBonus = 1; currentBonus <= blueprint.ItemBonuses; currentBonus++)
        {
            var tier = currentBonus;

            // Stat pool tier is based on the recipe level.
            // This ensures top-end stats don't get applied to a low-tier weapon, for balancing purposes.
            if (recipe.Level >= 0 && recipe.Level <= 20 && tier > 1)
                tier = 1;
            else if (recipe.Level >= 21 && recipe.Level <= 40 && tier > 2)
                tier = 2;

            var bonus = BlueprintBonusPicker.PickBonus(recipe.EnhancementType, tier, recipe.IsItemIntendedForCrafting);
            if (bonus == null)
                continue;

            foreach (var ip in _craftEnhancementProperty.BuildItemPropertiesForEnhancement(bonus.Type, bonus.Amount, bonus.DamageType))
                _craftEnhancementProperty.MergeCraftedItemProperty(CraftedProperties(item), ip);

            var subTypeDetail = _craft.GetEnhancementSubType(bonus.Type);
            var bonusName = bonus.DamageType != CombatDamageType.Invalid &&
                            !bonus.DamageType.IsPhysicalDamageType()
                ? $"{subTypeDetail.Name} - {bonus.DamageType}"
                : subTypeDetail.Name;
            SendMessageToPC(player, ColorToken.Green($"Blueprint Bonus applied: {bonusName} +{bonus.Amount}"));
        }

        var properties = CraftedProperties(item);
        foreach (var ip in blueprint.GuaranteedBonuses)
            _craftEnhancementProperty.MergeCraftedItemProperty(properties, ip);

        // Identify the blueprint level on the finished item, replacing any it already names.
        properties.RemoveAll(property => GetItemPropertyType(property) == ItemPropertyType.Blueprint &&
                                         GetItemPropertySubType(property) == (int)BlueprintSubType.Level);
        properties.Add(ItemPropertyCustom(ItemPropertyType.Blueprint, (int)BlueprintSubType.Level, blueprint.Level));
    }

    public bool AwardPendingXp(uint player, Player dbPlayer, SkillType skill, int xp)
    {
        // The same guards SkillXP.GiveSkillXP returns on before it loads the record: the entitlement stays until an award can run.
        if (!GetIsPC(player) || GetIsDM(player) || GetIsDead(player) || GetCurrentHitPoints(player) <= 0)
            return false;

        // GiveSkillXP loads the record through DB.Get, which returns this frame's cached instance, and saves it. The removal is made on
        // that instance, so the save that holds the award also holds the removal.
        var record = _db.Get<Player>(dbPlayer.Id) ?? dbPlayer;
        record.PendingCraftXp?.Remove(skill);
        if (!ReferenceEquals(record, dbPlayer))
            dbPlayer.PendingCraftXp?.Remove(skill);

        if (xp > 0)
            _skillXP.GiveSkillXP(player, skill, xp, false, false);

        // GiveSkillXP does not save when the XP changed nothing (a capped skill with no debt); this save then records the removal.
        _db.Set(record);
        return true;
    }

    public bool CanReceiveXp(uint player) => !GetIsDead(player) && GetCurrentHitPoints(player) > 0;

    public void SaveRecord(Player dbPlayer) => _db.Set(dbPlayer);

    public string SerializeItem(uint item) => ObjectPlugin.Serialize(item);

    /// <summary>
    /// Sets the player's craft locals from the sequence their character file loaded with, when that load is still waiting to be applied
    /// (see <see cref="LoadedCraftFileSequences"/>). Every read of the craft locals below calls it first.
    /// </summary>
    public void ApplyLoadedSequence(uint player) =>
        LoadedFileSequences.Apply(GetObjectUUID(player), name => GetLocalInt(player, name), (name, value) => SetLocalInt(player, name, value));

    public int FileSequence(uint player)
    {
        ApplyLoadedSequence(player);
        return GetLocalInt(player, CraftSessionFileSequence.Variable);
    }

    public int AdvanceFileSequence(uint player)
    {
        ApplyLoadedSequence(player);
        var next = GetLocalInt(player, CraftSessionFileSequence.Variable) + 1;
        SetLocalInt(player, CraftSessionFileSequence.Variable, next);
        return next;
    }

    public int LoadedSequence(uint player)
    {
        ApplyLoadedSequence(player);
        return GetLocalInt(player, CraftSessionFileSequence.LoadedVariable);
    }

    public int ExportedSequence(uint player)
    {
        ApplyLoadedSequence(player);
        return GetLocalInt(player, CraftSessionFileSequence.ExportedVariable);
    }

    public void FlushCharacter(uint player)
    {
        if (IsExportable(player))
            ExportAndRecord(player);
    }

    private void ExportAndRecord(uint player)
    {
        // The sequence is read at the moment of the export: the file written carries the value the local has now.
        ApplyLoadedSequence(player);
        var sequence = GetLocalInt(player, CraftSessionFileSequence.Variable);
        ExportSingleCharacter(player);
        SetLocalInt(player, CraftSessionFileSequence.ExportedVariable, sequence);
    }

    public void PersistCharacter(uint player)
    {
        if (!IsExportable(player) || GetLocalBool(player, PersistPendingVariable))
            return;

        // A destroyed item is only gone once the current script ends, so the export waits for it; one export covers every change
        // made in the meantime.
        SetLocalBool(player, PersistPendingVariable, true);
        AssignCommand(player, () => DelayCommand(PersistDelaySeconds, () =>
        {
            if (!GetIsObjectValid(player))
                return;

            DeleteLocalBool(player, PersistPendingVariable);
            if (IsExportable(player))
                ExportAndRecord(player);
        }));
    }

    /// <summary>
    /// When a hot reload has activated a new build: a character export the old build had scheduled (and so marked pending) is made now.
    /// The scheduled export was a closure the reload dropped, and while the mark stays every later <see cref="PersistCharacter"/> returns
    /// early, so no craft, performance or research result would reach the character file for the rest of the session.
    /// <see cref="SWLOR.Game.Server.Domain.Crafting.CraftService"/> runs it as the reload hook, because the container resolves a hook's
    /// owner from the services it registers.
    /// </summary>
    public void ExportPendingCharacters(IReadOnlyList<uint> players)
    {
        foreach (var player in players)
        {
            if (!GetLocalBool(player, PersistPendingVariable))
                continue;

            DeleteLocalBool(player, PersistPendingVariable);
            if (IsExportable(player))
                ExportAndRecord(player);
        }
    }

    private static bool IsExportable(uint player) =>
        GetIsObjectValid(player) && GetIsPC(player) && !GetIsDM(player) && !GetIsDMPossessed(player);

    public void Message(uint player, string text) => SendMessageToPC(player, text);

    public void LogCraft(uint player, string text) =>
        Log.Write(LogGroup.Crafting, $"{GetName(player)} ({GetObjectUUID(player)}) {text}");
}
