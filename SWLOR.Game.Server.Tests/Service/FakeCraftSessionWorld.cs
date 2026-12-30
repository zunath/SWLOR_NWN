using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.SkillService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// An in-memory stand-in for the game engine. Items are strings: a component stack is "resref xN", an enhancement is the
/// name it was given. Every engine call is also written to <see cref="Events"/> so a test can check order.
/// </summary>
internal sealed class FakeCraftSessionWorld : ICraftSessionWorld
{
    public const uint PlayerHandle = 1;
    public const uint FirstEnhancement = 100;
    public const uint SecondEnhancement = 101;
    public const uint Blueprint = 200;
    private uint _nextItem = 1000;

    public Dictionary<RecipeType, RecipeDetail> Recipes { get; } = new();
    public Dictionary<string, int> Inventory { get; } = new();
    public Dictionary<uint, string> Enhancements { get; } = new();
    public bool MeetsRequirements { get; set; } = true;
    public string BlueprintProblem { get; set; } = string.Empty;
    public BlueprintDetail BlueprintAfterCharge { get; set; } = new() { Recipe = RecipeType.Invalid, Level = 2, LicensedRuns = 4 };

    /// <summary>The number of returned items the inventory can still take.</summary>
    public int Room { get; set; } = int.MaxValue;

    public List<string> Events { get; } = new();
    public List<string> Returned { get; } = new();

    /// <summary>The finished items the player carries, by their serialized form.</summary>
    public List<string> Crafted { get; } = new();
    public List<string> Messages { get; } = new();

    /// <summary>The skills whose station work clip was started, in order. Kept apart from <see cref="Events"/> so ordering tests stay as they are.</summary>
    public List<SkillType> StationAnimations { get; } = new();
    public List<(SkillType Skill, int Xp)> XpGiven { get; } = new();
    public List<string> AppliedEnhancements { get; } = new();
    public List<(int Seconds, int Charges)> FoodBonuses { get; } = new();
    public List<int> VendorValues { get; } = new();
    public int BlueprintBonusCalls { get; private set; }
    public int SaveCount { get; private set; }

    /// <summary>How often the character file was asked to be written, and the saves the record had had by then.</summary>
    public List<int> PersistedAtSave { get; } = new();

    /// <summary>The clock the lifecycle reads. It only moves when a test advances it.</summary>
    public DateTime UtcNow { get; set; } = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public void Advance(double seconds) => UtcNow = UtcNow.AddSeconds(seconds);

    /// <summary>Moves the clock as far as a craft of <paramref name="actions"/> actions takes at the modeled pace.</summary>
    public void AdvanceByActions(int actions) => Advance(actions * CraftMinigameXp.ActionSeconds);

    public RecipeDetail GetRecipe(RecipeType recipe) => Recipes[recipe];

    public bool RecipeExists(RecipeType recipe) => Recipes.ContainsKey(recipe);

    public bool CanCraft(uint player, RecipeType recipe) => MeetsRequirements;

    /// <summary>What the fake says a failing requirement of the recipe is, in its own words. Empty for a plain refusal.</summary>
    public string RequirementProblem { get; set; } = string.Empty;

    public string GetRequirementProblem(uint player, RecipeType recipe) => RequirementProblem;

    public string ValidateBlueprint(uint player, uint blueprintItem, RecipeType recipe) => BlueprintProblem;

    public BlueprintDetail ChargeBlueprint(uint player, uint blueprintItem)
    {
        Events.Add("charge-blueprint");
        return BlueprintAfterCharge;
    }

    /// <summary>The station fee a craft owes (a Shipyard's, space revamp); 0 for none.</summary>
    public int StationFee { get; set; }

    /// <summary>The player's credits, read by the station fee check. They are in the character file, so a crash restores the file's.</summary>
    public int Gold { get; set; } = int.MaxValue;

    /// <summary>The station whose Shipyard takes the fee.</summary>
    public const string StationId = "station-1";

    /// <summary>The station fees taken from the player, in order.</summary>
    public List<int> StationFeesPaid { get; } = new();

    /// <summary>The station's treasury, in the database: a crash does not roll it back.</summary>
    public long Treasury { get; private set; }

    /// <summary>The fee ids the treasury has credited (the station's ledger).</summary>
    public HashSet<string> CreditedFees { get; } = new();

    /// <summary>Every credit request, including ones the ledger refused as already credited.</summary>
    public int CreditRequests { get; private set; }

    /// <summary>True to stop the server right after the treasury's save, before the player's save forgets the fee.</summary>
    public bool StopAfterTreasuryCredit { get; set; }

    /// <summary>Each call that passed the committed components on to a finished item: the recipe and the components.</summary>
    public List<(uint Item, RecipeType Recipe, List<string> Components)> ComponentTraitCalls { get; } = new();

    /// <summary>The finishing steps that stamp the item, in order: "component-traits" and "blueprint-bonuses".</summary>
    public List<string> StampOrder { get; } = new();

    public string ValidateStationFee(uint player, RecipeDetail recipe, uint blueprintItem) =>
        StationFee > 0 && Gold < StationFee ? $"The Shipyard fee is {StationFee} credits!" : string.Empty;

    public StationFeeCharge ChargeStationFee(uint player, RecipeDetail recipe)
    {
        if (StationFee <= 0)
            return null;

        Gold -= StationFee;
        StationFeesPaid.Add(StationFee);
        Events.Add("station-fee");
        return new StationFeeCharge(StationId, StationFee);
    }

    public void CreditStationFee(uint player, PendingStationFee fee)
    {
        CreditRequests++;
        if (!CreditedFees.Add(fee.Id))
            return;

        Treasury += fee.Fee;
        Events.Add("treasury-credit");
        if (StopAfterTreasuryCredit)
        {
            StopAfterTreasuryCredit = false;
            throw new ServerStoppedException();
        }
    }

    public void ApplyComponentTraits(uint item, RecipeType recipeType, RecipeDetail recipe, IReadOnlyList<string> components)
    {
        ComponentTraitCalls.Add((item, recipeType, components.ToList()));
        StampOrder.Add("component-traits");
    }

    public bool TryTakeComponents(uint player, RecipeDetail recipe, List<string> taken)
    {
        foreach (var (resref, quantity) in recipe.Components)
        {
            if (!Inventory.TryGetValue(resref, out var have) || have < quantity)
                return false;
        }

        foreach (var (resref, quantity) in recipe.Components)
        {
            Inventory[resref] -= quantity;
            taken.Add($"{resref} x{quantity}");
        }

        Events.Add("take-components");
        return true;
    }

    public bool HasEnhancement(uint player, uint item) => Enhancements.ContainsKey(item);

    public string TakeEnhancement(uint player, uint item)
    {
        Enhancements.Remove(item, out var serialized);
        Events.Add($"take-enhancement:{serialized}");
        return serialized;
    }

    public bool TryReturnItem(uint player, string serialized)
    {
        if (Returned.Count >= Room)
            return false;

        Returned.Add(serialized);
        return true;
    }

    public void BeginStationWork(uint player) => Events.Add("begin-work");

    public void PlayStationWork(uint player, SkillType skill) => StationAnimations.Add(skill);

    public void EndStationWork(uint player) => Events.Add("end-work");

    public uint CreateFinishedItem(RecipeDetail recipe)
    {
        Events.Add($"create:{recipe.Resref}");
        var item = _nextItem++;
        _craftedNames[item] = $"crafted {recipe.Resref}";
        Crafted.Add(_craftedNames[item]);
        return item;
    }

    private readonly Dictionary<uint, string> _craftedNames = new();

    /// <summary>Resrefs whose template does not stack, so a multi-unit recipe's extra units are made as copies.</summary>
    public HashSet<string> NonStackingResrefs { get; } = new();

    /// <summary>How many of the finished units fit the inventory; the rest are held.</summary>
    public int OutputRoom { get; set; } = int.MaxValue;

    /// <summary>True to model an inventory with no room for any unit of the output.</summary>
    public bool OutputLost { get; set; }

    /// <summary>True to stop the server as the first unit of a finished craft would reach the inventory.</summary>
    public bool StopBeforeDelivery { get; set; }

    public List<CraftedUnit> PrepareUnits(uint player, uint item, RecipeDetail recipe)
    {
        Events.Add("finish");
        _deliveredThisCraft = 0;
        var result = new List<CraftedUnit>();
        var units = NonStackingResrefs.Contains(recipe.Resref) ? System.Math.Max(1, recipe.Quantity) : 1;
        var original = _craftedNames[item];
        Crafted.Remove(original);

        for (var unit = 0; unit < units; unit++)
        {
            var made = item;
            if (unit > 0)
            {
                Events.Add($"copy:{recipe.Resref}");
                made = _nextItem++;
                _craftedNames[made] = $"{original} copy {unit}";
            }

            // An output that never reached the inventory stands as the finished item's own form, as a copy that could not be made does.
            result.Add(OutputLost ? new CraftedUnit(0, original) : new CraftedUnit(made, _craftedNames[made]));
        }

        return result;
    }

    public bool DeliverUnit(uint player, CraftedUnit unit)
    {
        if (StopBeforeDelivery)
            throw new ServerStoppedException();

        Events.Add("deliver");
        if (unit.Item == 0 || _deliveredThisCraft >= OutputRoom)
            return false;

        _deliveredThisCraft++;
        Crafted.Add(unit.Serialized);
        return true;
    }

    private int _deliveredThisCraft;

    public void ApplyVendorValue(uint item, int addGoldPiece) => VendorValues.Add(addGoldPiece);

    public void ApplyEnhancement(uint item, string serializedEnhancement, RecipeDetail recipe)
    {
        Events.Add("enhance");
        AppliedEnhancements.Add(serializedEnhancement);
    }

    public void ApplyFoodBonus(uint item, int durationSeconds, int bonusCharges) =>
        FoodBonuses.Add((durationSeconds, bonusCharges));

    public void ApplyBlueprintBonuses(uint player, uint item, RecipeDetail recipe, BlueprintDetail blueprint)
    {
        BlueprintBonusCalls++;
        StampOrder.Add("blueprint-bonuses");
    }

    /// <summary>False while the player is dead: no skill XP can be given.</summary>
    public bool PlayerAlive { get; set; } = true;

    /// <summary>True stops the server at the moment the lifecycle asks whether XP can be given: the record is saved, the award never runs.</summary>
    public bool StopBeforeXpGrant { get; set; }

    /// <summary>The city the player's station stands in, which a craft records when it starts.</summary>
    public string StationCityId { get; set; } = string.Empty;

    /// <summary>The points Artisans' Charter adds at settlement, for a craft made in <see cref="CharterCityId"/>.</summary>
    public int CharterPoints { get; set; }

    /// <summary>The city whose citizens the charter pays; a craft made anywhere else gets nothing.</summary>
    public string CharterCityId { get; set; } = string.Empty;

    public string GetStationCityId(uint player) => StationCityId;

    /// <summary>The Workshop bonus the house the player stands in gives a craft that starts now.</summary>
    public int WorkshopBonus { get; set; }

    public int GetWorkshopBonus(uint player, SkillType skill) => WorkshopBonus;

    public int GetCraftXpBonusPoints(Player dbPlayer, string craftCityId) =>
        !string.IsNullOrEmpty(craftCityId) && craftCityId == CharterCityId ? CharterPoints : 0;

    public bool CanReceiveXp(uint player)
    {
        if (StopBeforeXpGrant)
            throw new ServerStoppedException();

        return PlayerAlive;
    }

    /// <summary>What the saved record held at each save: whether a craft was still active and the XP entitlement it carried.</summary>
    public List<(bool SessionActive, Dictionary<SkillType, int> PendingXp)> SavedRecords { get; } = new();

    /// <summary>For each XP award, the entitlement the last saved record still held when the award ran.</summary>
    public List<Dictionary<SkillType, int>> SavedPendingAtXp { get; } = new();

    public bool AwardPendingXp(uint player, Player dbPlayer, SkillType skill, int xp)
    {
        Events.Add("xp");
        SavedPendingAtXp.Add(SavedRecords.Count > 0 ? SavedRecords[^1].PendingXp : new Dictionary<SkillType, int>());
        XpGiven.Add((skill, xp));

        // The award and the removal are one save.
        dbPlayer.PendingCraftXp?.Remove(skill);
        SaveRecord(dbPlayer);
        return true;
    }

    public void SaveRecord(Player dbPlayer)
    {
        SaveCount++;
        Events.Add("save");
        SavedRecords.Add((dbPlayer.ActiveCraftSession != null, new Dictionary<SkillType, int>(dbPlayer.PendingCraftXp ?? new Dictionary<SkillType, int>())));
    }

    public void PersistCharacter(uint player)
    {
        PersistedAtSave.Add(SaveCount);
        ExportQueued = true;
    }

    public string SerializeItem(uint item) => _craftedNames[item];

    /// <summary>The craft file sequence in memory: what the next character file written will carry.</summary>
    public int Sequence { get; private set; }

    /// <summary>The craft file sequence in the character file on disk.</summary>
    public int FileSequenceOnDisk { get; private set; }

    private int _exported;

    public int FileSequence(uint player) => Sequence;

    public int AdvanceFileSequence(uint player) => ++Sequence;

    public int ExportedSequence(uint player) => _exported;

    // Before any simulated reload the login sees the sequence held in memory, as a login straight after a clean export would.
    private int? _loaded;
    public int LoadedSequence(uint player) => _loaded ?? Sequence;

    /// <summary>True from a persist request until the delayed export runs (<see cref="RunQueuedExport"/>) or a flush writes the file.</summary>
    public bool ExportQueued { get; private set; }

    public int Flushes { get; private set; }

    public void FlushCharacter(uint player)
    {
        Flushes++;
        WriteFile();
    }

    /// <summary>The export a persist request queues, once its delay has passed.</summary>
    public void RunQueuedExport()
    {
        if (ExportQueued)
            WriteFile();
    }

    private Dictionary<string, int> _fileInventory = new();
    private int _fileGold = int.MaxValue;
    private List<string> _fileReturned = new();
    private List<string> _fileCrafted = new();

    private void WriteFile()
    {
        ExportQueued = false;
        FileSequenceOnDisk = Sequence;
        _exported = Sequence;
        _fileInventory = new Dictionary<string, int>(Inventory);
        _fileGold = Gold;
        _fileReturned = new List<string>(Returned);
        _fileCrafted = new List<string>(Crafted);
    }

    /// <summary>
    /// A process crash and the login after it: the inventory, the returned and finished items and the sequence come back from the last
    /// character file written. Nothing queued runs. The player record is not touched, as it was saved at once.
    /// </summary>
    public void CrashAndReload()
    {
        ExportQueued = false;
        Inventory.Clear();
        foreach (var (resref, quantity) in _fileInventory)
            Inventory[resref] = quantity;
        Gold = _fileGold;
        Returned.Clear();
        Returned.AddRange(_fileReturned);
        Crafted.Clear();
        Crafted.AddRange(_fileCrafted);
        Sequence = FileSequenceOnDisk;
        _exported = FileSequenceOnDisk;
        _loaded = FileSequenceOnDisk;
    }

    /// <summary>
    /// A logout (which writes the character file) and a login in the same server run, where the login's checks read
    /// <paramref name="loadedFor"/>(the sequence of the file written) as the sequence the file loaded with.
    /// </summary>
    public void LogOutAndRelog(Func<int, int> loadedFor)
    {
        WriteFile();
        CrashAndReload();
        _loaded = loadedFor(FileSequenceOnDisk);
    }

    /// <summary>Writes the character file as it stands, as a logout or an unrelated export does.</summary>
    public void ExportNow() => WriteFile();

    /// <summary>Recipes the fake treats as built at a station Shipyard (Capital hull deeds).</summary>
    public HashSet<RecipeType> ShipyardRecipes { get; } = new();

    /// <summary>The refusal a Shipyard recipe's start gets while the crafter has a construction under way.</summary>
    public string ConstructionProblem { get; set; } = string.Empty;

    public string ShipyardBuildingId { get; set; } = "shipyard-1";

    /// <summary>Construction jobs started, by session id: the deed and the debit sequence they carry.</summary>
    public Dictionary<string, (string Deed, int DebitSequence, string BuildingId)> Constructions { get; } = new();

    public List<string> DiscardedUnits { get; } = new();

    public bool IsShipyardRecipe(RecipeDetail recipe) => ShipyardRecipes.Contains(FindRecipeType(recipe));

    private RecipeType FindRecipeType(RecipeDetail recipe)
    {
        foreach (var (type, detail) in Recipes)
        {
            if (ReferenceEquals(detail, recipe))
                return type;
        }

        return RecipeType.Invalid;
    }

    public string GetConstructionProblem(uint player, RecipeDetail recipe) =>
        IsShipyardRecipe(recipe) ? ConstructionProblem : string.Empty;

    public string GetShipyardBuildingId(uint player, RecipeDetail recipe) =>
        IsShipyardRecipe(recipe) ? ShipyardBuildingId : string.Empty;

    public void BeginConstruction(uint player, Player dbPlayer, CraftSessionRecord record, RecipeDetail recipe, string serializedDeed, int successXp)
    {
        Events.Add("construction");
        Constructions[record.SessionId] = (serializedDeed, record.DebitSequence, record.ShipyardBuildingId);
        ConstructionXps[record.SessionId] = successXp;
    }

    public bool HasConstruction(string sessionId) => Constructions.ContainsKey(sessionId);

    /// <summary>The XP each construction job saved for its craft's success.</summary>
    public Dictionary<string, int> ConstructionXps { get; } = new();

    public int ConstructionSuccessXp(string sessionId) => ConstructionXps.GetValueOrDefault(sessionId);

    public void DiscardUnits(IReadOnlyList<CraftedUnit> units)
    {
        foreach (var unit in units)
            DiscardedUnits.Add(unit.Serialized);
    }

    public void Message(uint player, string text) => Messages.Add(text);

    public void LogCraft(uint player, string text)
    {
    }
}
