using System.Collections.Immutable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SWLOR.Game.Server.Entity;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using Node = SWLOR.Game.Server.Domain.Foundation.StoredObjectData.Node;
using Field = SWLOR.Game.Server.Domain.Foundation.StoredObjectData.Field;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// A saved character file (.bic) and its player record, upgraded together outside the engine at boot.
/// Player migrations change both through this object on worker threads, so nothing here calls NWScript,
/// NWNX, the engine or the database: lookups come from <see cref="ISavedCharacterDataService"/>.
/// </summary>
public sealed class SavedCharacter
{
    /// <summary>Inventory grid of a character, in item cells: six pages of six rows, and no item spans two pages.</summary>
    internal const int InventoryWidth = 10;
    internal const int InventoryHeight = 36;
    internal const int InventoryPageHeight = 6;

    private readonly ISavedCharacterDataService _characterData;
    private readonly StoredObjectData _file;
    /// <summary>
    /// Items that had no room, held apart from the file until the upgrade ends. Later migrations still convert
    /// them, as they converted items the login-time path stowed in a recovery bag.
    /// </summary>
    private readonly Field _overflowList = StoredObjectData.MakeField(15, "OverflowList", children: new List<Node>());

    internal SavedCharacter(ISavedCharacterDataService characterData, byte[] data, Player record)
    {
        _characterData = characterData;
        _file = new StoredObjectData(data);
        if (_file.FileType != "BIC ")
            throw new InvalidDataException($"Unsupported character file type '{_file.FileType}'.");
        Record = record;
    }

    internal Node Root => _file.Root;

    public Player Record { get; }

    /// <summary>
    /// True while the running migration's effects on the record are not yet saved in it. A retried file whose
    /// record already holds them still gets the file changes, but must not change the record a second time.
    /// </summary>
    public bool AppliesRecordEffects { get; internal set; } = true;

    /// <summary>Items that had no room in the character's inventory, as overflow storage keeps them.</summary>
    public IReadOnlyList<SavedOverflowItem> Overflow => _overflowList.Children.Select(node => SavedOverflowItem.From(_characterData, node)).ToList();

    /// <summary>Messages for the player about changes they should know of, delivered at their next login.</summary>
    public List<string> Notices { get; } = new();

    public string Id => ReadString("UUID");

    public byte[] Serialize() => _file.SerializeBytes();

    public int ReadInteger(string name) => StoredObjectData.ReadInteger(Root, name);

    /// <summary>Writes a root scalar, keeping an existing field's GFF type or adding one of <paramref name="type"/>.</summary>
    public void WriteInteger(string name, int value, uint type = 5) => SavedGff.WriteScalar(Root, name, type, value);

    public string ReadString(string name)
    {
        var field = Root.Fields.SingleOrDefault(x => x.Name == name && x.Type == 10);
        return field == null ? string.Empty : Encoding.UTF8.GetString(field.Data.AsSpan(4));
    }

    // ---- Character -----------------------------------------------------------------------------------

    private static readonly ImmutableArray<string> AbilityFields = ImmutableArray.Create<string>("Str", "Dex", "Con", "Int", "Wis", "Cha");

    public int GetRawAbilityScore(AbilityType ability) => ReadInteger(AbilityFields[(int)ability]);

    public void SetRawAbilityScore(AbilityType ability, int value) => WriteInteger(AbilityFields[(int)ability], value, 0);

    /// <summary>Feats in the character's feat list, in saved order.</summary>
    public IReadOnlyList<FeatType> Feats =>
        SavedGff.List(Root, "FeatList", false)?.Children.Select(x => (FeatType)StoredObjectData.ReadInteger(x, "Feat")).ToList()
        ?? new List<FeatType>();

    public bool HasFeat(FeatType feat) => Feats.Contains(feat);

    /// <summary>NWNX RemoveFeat: removes the feat from the feat list; the levels that granted it keep their record.</summary>
    public void RemoveFeat(FeatType feat) =>
        SavedGff.List(Root, "FeatList", false)?.Children.RemoveAll(x => StoredObjectData.ReadInteger(x, "Feat") == (int)feat);

    public void ClearFeats() => SavedGff.List(Root, "FeatList", false)?.Children.Clear();

    /// <summary>NWNX AddFeat: adds a feat to the feat list only, once.</summary>
    public void AddFeat(FeatType feat)
    {
        if (!HasFeat(feat))
            SavedGff.List(Root, "FeatList", true).Children.Add(new Node { Type = 1, Fields = new List<Field> { SavedGff.Scalar(2, "Feat", (int)feat) } });
    }

    /// <summary>NWNX AddFeatByLevel: adds a feat to the feat list and to the given level's feats, each once.</summary>
    public void AddFeatByLevel(FeatType feat, int level)
    {
        if (!HasFeat(feat))
            SavedGff.List(Root, "FeatList", true).Children.Add(new Node { Type = 1, Fields = new List<Field> { SavedGff.Scalar(2, "Feat", (int)feat) } });
        var levels = SavedGff.List(Root, "LvlStatList", false)?.Children;
        if (levels == null || level < 1 || level > levels.Count)
            return;
        var levelFeats = SavedGff.List(levels[level - 1], "FeatList", true);
        if (levelFeats.Children.All(x => StoredObjectData.ReadInteger(x, "Feat") != (int)feat))
            levelFeats.Children.Add(new Node { Fields = new List<Field> { SavedGff.Scalar(2, "Feat", (int)feat) } });
    }

    /// <summary>NWNX SetSkillRank: the character's total rank in a native skill.</summary>
    public void SetSkillRank(int skill, int rank)
    {
        var skills = SavedGff.List(Root, "SkillList", false)?.Children;
        if (skills != null && skill >= 0 && skill < skills.Count)
            SavedGff.WriteScalar(skills[skill], "Rank", 0, rank);
    }

    /// <summary>The class in a class row (1-based position, as GetClassByPosition counts).</summary>
    public ClassType GetClassByPosition(int position)
    {
        var rows = SavedGff.List(Root, "ClassList", false)?.Children;
        return rows == null || position < 1 || position > rows.Count
            ? ClassType.Invalid
            : (ClassType)StoredObjectData.ReadInteger(rows[position - 1], "Class");
    }

    /// <summary>NWNX SetClassByPosition (0-based): changes a class row and the levels taken in its old class.</summary>
    public void SetClassByPosition(int position, ClassType @class)
    {
        var rows = SavedGff.List(Root, "ClassList", false)?.Children;
        if (rows == null || position < 0 || position >= rows.Count)
            return;
        var previous = StoredObjectData.ReadInteger(rows[position], "Class");
        SavedGff.WriteScalar(rows[position], "Class", 5, (int)@class);
        foreach (var level in SavedGff.List(Root, "LvlStatList", false)?.Children ?? new List<Node>())
            if (StoredObjectData.ReadInteger(level, "LvlStatClass") == previous)
                SavedGff.WriteScalar(level, "LvlStatClass", 0, (int)@class);
    }

    /// <summary>Native skills in a saved skill list.</summary>
    private const int SkillCount = 28;

    /// <summary>Sets a body part, saving the byte-sized and extended fields as the engine does.</summary>
    public void SetCreatureBodyPart(string label, int value) => StoredObjectData.WritePart(Root, label, value);

    /// <summary>The record's active beast, loaded for perk requirements that check it.</summary>
    public Beast ActiveBeast { get; internal set; }

    // ---- Quickbar item buttons -----------------------------------------------------------------------
    // An item button names a worn item by its slot bit (QBItemInvSlot), or a carried item by its inventory cell
    // (QBItemReposX/Y), inside a container at QBContReposX/Y (255 when carried directly).

    private IEnumerable<Node> ItemButtons() =>
        SavedGff.List(Root, "QBList", false)?.Children.Where(button =>
            StoredObjectData.ReadInteger(button, "QBObjectType") == (int)SWLOR.Game.Server.Core.NWNX.Enum.QuickBarSlotType.Item)
        ?? Enumerable.Empty<Node>();

    private IEnumerable<Node> QuickBarReferences(SavedItem item)
    {
        var buttons = ItemButtons();
        if (item.IsEquipped)
            return buttons.Where(button => (uint)StoredObjectData.ReadInteger(button, "QBItemInvSlot") == item.Node.Type);
        // Items waiting for overflow storage have no inventory position; their buttons were cleared when they left.
        if (ReferenceEquals((item.Container ?? item).List, _overflowList))
            return Enumerable.Empty<Node>();
        var (x, y) = (StoredObjectData.ReadInteger(item.Node, "Repos_PosX"), StoredObjectData.ReadInteger(item.Node, "Repos_Posy"));
        var (containerX, containerY) = item.Container == null
            ? (byte.MaxValue, byte.MaxValue)
            : (StoredObjectData.ReadInteger(item.Container.Node, "Repos_PosX"), StoredObjectData.ReadInteger(item.Container.Node, "Repos_Posy"));
        if (item.Container?.Container != null)
            return Enumerable.Empty<Node>();
        return buttons.Where(button => (uint)StoredObjectData.ReadInteger(button, "QBItemInvSlot") == uint.MaxValue &&
            StoredObjectData.ReadInteger(button, "QBItemReposX") == x && StoredObjectData.ReadInteger(button, "QBItemReposY") == y &&
            StoredObjectData.ReadInteger(button, "QBContReposX") == containerX && StoredObjectData.ReadInteger(button, "QBContReposY") == containerY);
    }

    // A weapon-set button also names a second item, worn or carried directly: QBSecItemInvSlot (its slot bit, or
    // 0xFFFFFFFF when carried) and QBSecItemReposX/Y.
    private IEnumerable<Node> SecondaryQuickBarReferences(SavedItem item)
    {
        var buttons = ItemButtons().Where(button => button.Fields.Any(field => field.Name == "QBSecItemInvSlot"));
        if (item.IsEquipped)
            return buttons.Where(button => (uint)StoredObjectData.ReadInteger(button, "QBSecItemInvSlot") == item.Node.Type);
        if (item.Container != null || ReferenceEquals(item.List, _overflowList))
            return Enumerable.Empty<Node>();
        var (x, y) = (StoredObjectData.ReadInteger(item.Node, "Repos_PosX"), StoredObjectData.ReadInteger(item.Node, "Repos_Posy"));
        return buttons.Where(button => (uint)StoredObjectData.ReadInteger(button, "QBSecItemInvSlot") == uint.MaxValue &&
            StoredObjectData.ReadInteger(button, "QBSecItemReposX") == x && StoredObjectData.ReadInteger(button, "QBSecItemReposY") == y);
    }

    private void ClearQuickBarReferences(SavedItem item)
    {
        foreach (var button in QuickBarReferences(item).ToList())
            ClearQuickBarButton(button);
        foreach (var button in SecondaryQuickBarReferences(item).ToList())
            RemoveSecondaryItem(button);
    }

    private static void PointSecondaryAtInventory(Node button, int x, int y)
    {
        SavedGff.WriteScalar(button, "QBSecItemInvSlot", 4, -1);
        SavedGff.WriteScalar(button, "QBSecItemReposX", 0, x);
        SavedGff.WriteScalar(button, "QBSecItemReposY", 0, y);
    }

    /// <summary>A weapon-set button whose second item is gone keeps its first item, as the engine leaves it.</summary>
    private static void RemoveSecondaryItem(Node button) =>
        button.Fields.RemoveAll(field => field.Name is "QBSecItemInvSlot" or "QBSecItemReposX" or "QBSecItemReposY");

    private static void PointQuickBarAtInventory(Node button, int x, int y, int containerX, int containerY)
    {
        SavedGff.WriteScalar(button, "QBItemInvSlot", 4, -1);
        SavedGff.WriteScalar(button, "QBItemReposX", 0, x);
        SavedGff.WriteScalar(button, "QBItemReposY", 0, y);
        SavedGff.WriteScalar(button, "QBContReposX", 0, containerX);
        SavedGff.WriteScalar(button, "QBContReposY", 0, containerY);
    }

    /// <summary>An empty quickbar button, as the engine leaves one whose item is gone.</summary>
    private static void ClearQuickBarButton(Node button)
    {
        button.Fields.Clear();
        button.Fields.Add(SavedGff.Scalar(0, "QBObjectType", 0));
    }

    /// <summary>The saved quickbar (QBList), one entry per slot.</summary>
    public IReadOnlyList<SavedQuickBarSlot> QuickBar =>
        SavedGff.List(Root, "QBList", false)?.Children.Select(slot => new SavedQuickBarSlot(
            (SWLOR.Game.Server.Core.NWNX.Enum.QuickBarSlotType)StoredObjectData.ReadInteger(slot, "QBObjectType"),
            StoredObjectData.ReadInteger(slot, "QBINTParam1"))).ToList() ?? new List<SavedQuickBarSlot>();

    // ---- Items ---------------------------------------------------------------------------------------

    public IEnumerable<SavedItem> Equipped
    {
        get
        {
            var list = SavedGff.List(Root, "Equip_ItemList", false);
            return list == null ? Enumerable.Empty<SavedItem>() : list.Children.ToArray().Select(node => new SavedItem(_characterData, node, list, null));
        }
    }

    /// <summary>
    /// Items in the character's own inventory and those waiting for overflow storage, not counting container contents.
    /// </summary>
    public IEnumerable<SavedItem> Carried
    {
        get
        {
            var list = SavedGff.List(Root, "ItemList", false);
            var carried = list == null ? Enumerable.Empty<SavedItem>() : list.Children.ToArray().Select(node => new SavedItem(_characterData, node, list, null));
            return carried.Concat(_overflowList.Children.ToArray().Select(node => new SavedItem(_characterData, node, _overflowList, null)));
        }
    }

    /// <summary>Carried items and everything inside carried containers, outer items first.</summary>
    public IEnumerable<SavedItem> CarriedRecursive => Carried.SelectMany(Expand);

    private static IEnumerable<SavedItem> Expand(SavedItem item) => new[] { item }.Concat(item.Contents.SelectMany(Expand));

    public SavedItem GetEquipped(InventorySlot slot) => Equipped.FirstOrDefault(x => x.Slot == slot);

    /// <summary>Removes an item (and its contents) from the character, as destroying it does.</summary>
    public void Destroy(SavedItem item)
    {
        ClearQuickBarReferences(item);
        Detach(item);
    }

    private static void Detach(SavedItem item)
    {
        if (!item.List.Children.Remove(item.Node))
            throw new InvalidOperationException("The saved item is no longer in its inventory list.");
    }

    /// <summary>
    /// Moves an equipped item into the character's inventory, or into overflow storage when no inventory
    /// cell fits it. Returns false when it went to overflow storage. Quickbar buttons for the item follow it
    /// into the inventory, as unequipping does; a button for an item sent to overflow storage is cleared.
    /// </summary>
    public bool Unequip(SavedItem item)
    {
        if (!item.IsEquipped)
            throw new InvalidOperationException("Only equipped items can be unequipped.");
        var references = QuickBarReferences(item).ToList();
        var secondary = SecondaryQuickBarReferences(item).ToList();
        Detach(item);
        var kept = AddToInventory(item.Node);
        var (x, y) = (StoredObjectData.ReadInteger(item.Node, "Repos_PosX"), StoredObjectData.ReadInteger(item.Node, "Repos_Posy"));
        foreach (var button in references)
        {
            if (kept)
                PointQuickBarAtInventory(button, x, y, byte.MaxValue, byte.MaxValue);
            else
                ClearQuickBarButton(button);
        }
        foreach (var button in secondary)
        {
            if (kept)
                PointSecondaryAtInventory(button, x, y);
            else
                RemoveSecondaryItem(button);
        }
        return kept;
    }

    /// <summary>The current position of an item node: equipped, carried, or inside a carried container.</summary>
    internal SavedItem Locate(Node node) =>
        Equipped.Concat(CarriedRecursive).FirstOrDefault(item => ReferenceEquals(item.Node, node));

    /// <summary>Equips a carried item into an empty slot, along with its quickbar buttons.</summary>
    public SavedItem Equip(SavedItem item, InventorySlot slot)
    {
        if (GetEquipped(slot) != null)
            throw new InvalidOperationException($"Equipment slot {slot} is occupied.");
        foreach (var button in QuickBarReferences(item).ToList())
            SavedGff.WriteScalar(button, "QBItemInvSlot", 4, 1 << (int)slot);
        foreach (var button in SecondaryQuickBarReferences(item).ToList())
            SavedGff.WriteScalar(button, "QBSecItemInvSlot", 4, 1 << (int)slot);
        Detach(item);
        item.Node.Fields.RemoveAll(x => x.Name is "Repos_PosX" or "Repos_Posy");
        item.Node.Type = 1u << (int)slot;
        var list = SavedGff.List(Root, "Equip_ItemList", true);
        list.Children.Add(item.Node);
        return new SavedItem(_characterData, item.Node, list, null);
    }

    /// <summary>
    /// Places an item node in the first inventory cell range that fits it, scanning rows top to bottom as the
    /// engine's repository does, or keeps it for overflow storage. Returns false when it went to overflow storage.
    /// </summary>
    internal bool AddToInventory(Node item)
    {
        var list = SavedGff.List(Root, "ItemList", true);
        if (Place(list, InventoryWidth, InventoryHeight, item, InventoryPageHeight))
            return true;
        _overflowList.Children.Add(item);
        return false;
    }

    /// <summary>
    /// Places an item node in the first free cell range of an inventory grid, scanning rows top to bottom, where
    /// the item stays within one page of <paramref name="pageHeight"/> rows (the whole grid by default); false
    /// when none fits.
    /// </summary>
    internal bool Place(Field list, int width, int height, Node item, int pageHeight = 0)
    {
        if (pageHeight <= 0)
            pageHeight = height;
        item.Fields.RemoveAll(x => x.Name is "Repos_PosX" or "Repos_Posy");
        var size = _characterData.GetInventorySize(StoredObjectData.ReadBaseItem(item));
        var occupied = new bool[width, height];
        foreach (var carried in list.Children)
        {
            var x = StoredObjectData.ReadInteger(carried, "Repos_PosX");
            var y = StoredObjectData.ReadInteger(carried, "Repos_Posy");
            var cells = _characterData.GetInventorySize(StoredObjectData.ReadBaseItem(carried));
            for (var dx = 0; dx < cells.Width; dx++)
            for (var dy = 0; dy < cells.Height; dy++)
                if (x + dx < width && y + dy < height)
                    occupied[x + dx, y + dy] = true;
        }
        for (var y = 0; y + size.Height <= height; y++)
        for (var x = 0; x + size.Width <= width; x++)
        {
            if (y % pageHeight + size.Height > pageHeight)
                continue;
            var fits = true;
            for (var dx = 0; dx < size.Width && fits; dx++)
            for (var dy = 0; dy < size.Height && fits; dy++)
                fits = !occupied[x + dx, y + dy];
            if (!fits) continue;
            item.Type = 0;
            item.Fields.Add(SavedGff.Scalar(2, "Repos_PosX", x));
            item.Fields.Add(SavedGff.Scalar(2, "Repos_Posy", y));
            list.Children.Add(item);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Moves carried items whose saved cells overlap an earlier item or run past their grid, as a migration that changes
    /// an item's base item (and so its size) can leave them. Loading such a file, the engine moves a misplaced item in the
    /// inventory but drops an item in a bag. Items in place keep their cells; a misplaced item moves to free cells in its
    /// grid, an item from a bag then to the inventory, and an item with no room to overflow storage. Quickbar buttons
    /// follow it. Returns whether anything moved.
    /// </summary>
    public bool RepairPlacement()
    {
        var inventory = SavedGff.List(Root, "ItemList", false);
        if (inventory == null)
            return false;
        var moved = false;
        foreach (var bag in inventory.Children.ToArray().Select(node => new SavedItem(_characterData, node, inventory, null)))
        {
            var list = SavedGff.List(bag.Node, "ItemList", false);
            if (list == null)
                continue;
            var misplaced = Misplaced(list, _characterData.ContainerWidth, _characterData.ContainerHeight, 0);
            if (misplaced.Count == 0)
                continue;
            var references = misplaced.ToDictionary(node => node, node => QuickBarReferences(new SavedItem(_characterData, node, list, bag)).ToList());
            list.Children.RemoveAll(misplaced.Contains);
            var (bagX, bagY) = (StoredObjectData.ReadInteger(bag.Node, "Repos_PosX"), StoredObjectData.ReadInteger(bag.Node, "Repos_Posy"));
            foreach (var node in misplaced)
            {
                var inBag = Place(list, _characterData.ContainerWidth, _characterData.ContainerHeight, node);
                var kept = inBag || AddToInventory(node);
                var (x, y) = (StoredObjectData.ReadInteger(node, "Repos_PosX"), StoredObjectData.ReadInteger(node, "Repos_Posy"));
                foreach (var button in references[node])
                {
                    if (!kept)
                        ClearQuickBarButton(button);
                    else if (inBag)
                        PointQuickBarAtInventory(button, x, y, bagX, bagY);
                    else
                        PointQuickBarAtInventory(button, x, y, byte.MaxValue, byte.MaxValue);
                }
            }
            StoredObjectData.NumberListElements(list);
            moved = true;
        }

        var misplacedCarried = Misplaced(inventory, InventoryWidth, InventoryHeight, InventoryPageHeight);
        // Buttons name an item by its cells, and an item in a bag also by the bag's cells: find them all before anything
        // moves. Every misplaced item leaves before any is placed, so none blocks the cells another one needs.
        var moves = misplacedCarried.Select(node =>
        {
            var item = new SavedItem(_characterData, node, inventory, null);
            var contents = SavedGff.List(node, "ItemList", false);
            var contentButtons = contents == null
                ? new List<(Node Content, List<Node> Buttons)>()
                : contents.Children.Select(child => (child, QuickBarReferences(new SavedItem(_characterData, child, contents, item)).ToList())).ToList();
            return (Node: node, Buttons: QuickBarReferences(item).ToList(), Secondary: SecondaryQuickBarReferences(item).ToList(), Contents: contentButtons);
        }).ToList();
        inventory.Children.RemoveAll(misplacedCarried.Contains);
        foreach (var move in moves)
        {
            var kept = AddToInventory(move.Node);
            var (x, y) = (StoredObjectData.ReadInteger(move.Node, "Repos_PosX"), StoredObjectData.ReadInteger(move.Node, "Repos_Posy"));
            foreach (var button in move.Buttons)
            {
                if (kept)
                    PointQuickBarAtInventory(button, x, y, byte.MaxValue, byte.MaxValue);
                else
                    ClearQuickBarButton(button);
            }
            foreach (var button in move.Secondary)
            {
                if (kept)
                    PointSecondaryAtInventory(button, x, y);
                else
                    RemoveSecondaryItem(button);
            }
            foreach (var (content, buttons) in move.Contents)
            {
                var (contentX, contentY) = (StoredObjectData.ReadInteger(content, "Repos_PosX"), StoredObjectData.ReadInteger(content, "Repos_Posy"));
                foreach (var button in buttons)
                {
                    if (kept)
                        PointQuickBarAtInventory(button, contentX, contentY, x, y);
                    else
                        ClearQuickBarButton(button);
                }
            }
            moved = true;
        }
        return moved;
    }

    /// <summary>Items whose cells run past the grid (or a page of it) or overlap an item earlier in the list.</summary>
    private List<Node> Misplaced(Field list, int width, int height, int pageHeight)
    {
        if (pageHeight <= 0)
            pageHeight = height;
        var occupied = new bool[width, height];
        var misplaced = new List<Node>();
        foreach (var node in list.Children)
        {
            var x = StoredObjectData.ReadInteger(node, "Repos_PosX");
            var y = StoredObjectData.ReadInteger(node, "Repos_Posy");
            var size = _characterData.GetInventorySize(StoredObjectData.ReadBaseItem(node));
            var fits = x >= 0 && y >= 0 && x + size.Width <= width && y + size.Height <= height && y % pageHeight + size.Height <= pageHeight;
            for (var dx = 0; dx < size.Width && fits; dx++)
            for (var dy = 0; dy < size.Height && fits; dy++)
                fits = !occupied[x + dx, y + dy];
            if (!fits)
            {
                misplaced.Add(node);
                continue;
            }
            for (var dx = 0; dx < size.Width; dx++)
            for (var dy = 0; dy < size.Height; dy++)
                occupied[x + dx, y + dy] = true;
        }
        return misplaced;
    }

    // ---- Record effects ------------------------------------------------------------------------------

    /// <summary>Adds or removes every stat an equipped item grants, as <see cref="Feature.EquipmentStats.ApplyItemStats"/> does.</summary>
    public void ApplyItemStats(SavedItem item, bool isAdding)
    {
        for (var copy = 0; copy < PowerGloveStatCopies.For(item.BaseItem); copy++)
            ApplyOneHandItemStats(item, isAdding);
    }

    /// <summary>Adds or removes one hand's share of an equipped item's stats; a Power Glove has two.</summary>
    public void ApplyOneHandItemStats(SavedItem item, bool isAdding)
    {
        if (!AppliesRecordEffects) return;
        foreach (var property in item.Properties)
            _characterData.ApplyEquipmentStats(this, item, property.Type, property.Subtype, property.CostValue, isAdding);
    }

    /// <summary>Adds or removes one amount of a stat for an equipped item, as <see cref="Feature.EquipmentStats.ApplyStatAmount"/> does.</summary>
    public void ApplyStatAmount(SavedItem item, ItemPropertyType type, int subtype, int amount, bool isAdding)
    {
        if (!AppliesRecordEffects || amount <= 0) return;
        for (var copy = 0; copy < PowerGloveStatCopies.For(item.BaseItem); copy++)
            _characterData.ApplyEquipmentStats(this, item, type, subtype, amount, isAdding);
    }

    /// <summary>Saved-data <see cref="Domain.Character.IStatService.RefreshCombatReadinessEquipment"/>: the record holds the equipped total.</summary>
    public void RefreshCombatReadinessEquipment()
    {
        if (!AppliesRecordEffects) return;
        Record.CombatReadiness = Equipped.Sum(item => item.Properties
            .Where(property => property.Type == ItemPropertyType.CombatReadiness)
            .Sum(property => property.CostValue) * PowerGloveStatCopies.For(item.BaseItem));
    }

    /// <summary>
    /// Saved-data <see cref="Domain.Character.IStatService.AdjustPlayerMaxHP"/>: changes the record's maximum and spreads it over the
    /// character's native levels, at least one HP per level and at most 255.
    /// </summary>
    public void AdjustPlayerMaxHP(int adjustBy)
    {
        // A record that already holds this change still has its maximum written to the file's levels.
        if (AppliesRecordEffects)
            Record.MaxHP += adjustBy;
        ApplyMaxHitPointsToLevels();
    }

    /// <summary>
    /// Writes the record's maximum HP into the native level hit dice, as AdjustPlayerMaxHP does. A living character
    /// is saved at full HP for its new maximum (<see cref="SetSavedHitPointsToMaximum"/>).
    /// </summary>
    public void ApplyMaxHitPointsToLevels()
    {
        const int MaxHPPerLevel = 254;
        var levels = SavedGff.List(Root, "LvlStatList", false)?.Children ?? new List<Node>();
        var levelCount = NativeLevelCount;
        var hpToApply = Record.MaxHP;
        for (var level = 0; level < levelCount && level < levels.Count; level++)
        {
            hpToApply--;
            SavedGff.WriteScalar(levels[level], "LvlStatHitDie", 0, 1);
        }
        for (var level = 0; hpToApply > 0 && level < levelCount && level < levels.Count; level++)
        {
            if (hpToApply > MaxHPPerLevel)
            {
                SavedGff.WriteScalar(levels[level], "LvlStatHitDie", 0, 255);
                hpToApply -= MaxHPPerLevel;
            }
            else
            {
                SavedGff.WriteScalar(levels[level], "LvlStatHitDie", 0, hpToApply + 1);
                break;
            }
        }
        SetSavedHitPointsToMaximum();
    }

    /// <summary>The character's native level total across its class rows.</summary>
    public int NativeLevelCount =>
        (SavedGff.List(Root, "ClassList", false)?.Children ?? new List<Node>()).Take(3).Sum(row => StoredObjectData.ReadInteger(row, "ClassLevel"));

    /// <summary>
    /// The maximum HP the engine computes for the saved character: each native level adds its hit die plus the
    /// Vitality modifier, at least one, and an odd Vitality score adds one HP per two of those levels
    /// (<see cref="Native.VitalityHitPoints"/>).
    /// </summary>
    public int GetMaxHitPoints()
    {
        var vitality = SavedEquipmentStats.GetAbilityScore(this, AbilityType.Vitality);
        var modifier = (int)Math.Floor((vitality - 10) / 2.0);
        var dice = (SavedGff.List(Root, "LvlStatList", false)?.Children ?? new List<Node>())
            .Take(NativeLevelCount).Select(level => StoredObjectData.ReadInteger(level, "LvlStatHitDie")).ToList();
        var eligible = modifier < 0 ? dice.Count(die => die + modifier >= 1) : dice.Count;
        return dice.Sum(die => Math.Max(1, die + modifier)) + Native.VitalityHitPoints.CalculateOddScoreBonus(vitality, eligible);
    }

    /// <summary>Whether the character was saved dead: its saved current HP is 0 or less.</summary>
    public bool IsDead => ReadInteger("PregameCurrent") <= 0;

    /// <summary>
    /// The current HP a migration reads after it set the character to full HP: the maximum, or the saved current
    /// HP of a dead character, which SetCurrentHitPoints cannot revive.
    /// </summary>
    public int GetCurrentHitPoints() => IsDead ? ReadInteger("PregameCurrent") : GetMaxHitPoints();

    /// <summary>
    /// Saves a living character at full HP for its maximum: no damage taken (CurrentHitPoints equal to HitPoints),
    /// with the saved maximum and pregame HP the engine writes beside them. Login then sets the character's HP from
    /// its record (<see cref="Feature.PersistentHitPoints.LoadHP"/>), so the record holds the HP a migration keeps;
    /// a character loaded at full HP is never below it. A dead character keeps its saved HP.
    /// </summary>
    public void SetSavedHitPointsToMaximum()
    {
        if (IsDead)
            return;
        var maximum = GetMaxHitPoints();
        WriteInteger("CurrentHitPoints", ReadInteger("HitPoints"), 3);
        WriteInteger("MaxHitPoints", maximum, 3);
        WriteInteger("PregameCurrent", maximum, 3);
    }

}

/// <summary>A saved quickbar slot: its object type and first integer parameter (a feat for feat slots).</summary>
public readonly record struct SavedQuickBarSlot(SWLOR.Game.Server.Core.NWNX.Enum.QuickBarSlotType Type, int IntParameter);

/// <summary>An item a saved-character upgrade could not keep in the character's inventory.</summary>
public sealed class SavedOverflowItem
{
    /// <summary>The item as a standalone UTI, base64 encoded as <c>ObjectPlugin.Serialize</c> writes items.</summary>
    public string Data { get; init; }
    public string Name { get; init; }
    public string Resref { get; init; }
    public string Tag { get; init; }
    public int Quantity { get; init; }

    internal static SavedOverflowItem From(ISavedCharacterDataService characterData, Node item)
    {
        var saved = new SavedItem(characterData, item, null, null);
        return new SavedOverflowItem
        {
            Data = StoredObjectData.ItemToUti(item),
            Name = saved.Name,
            Resref = saved.ResRef,
            Tag = saved.Tag,
            Quantity = Math.Max(1, saved.StackSize),
        };
    }
}
