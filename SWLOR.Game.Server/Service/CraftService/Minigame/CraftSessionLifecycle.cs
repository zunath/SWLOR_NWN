using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.EdictService;
using SWLOR.Game.Server.Service.SkillService;

namespace SWLOR.Game.Server.Service.CraftService.Minigame;

/// <summary>
/// The life of one item craft, from the moment its materials are committed to its success, failure or abandonment. The
/// committed materials are saved on the player, so a logout, death, window close or server restart still settles the attempt
/// as a failure under the loss rule in <see cref="CraftOutcomeRules"/>.
/// <para>
/// Crash safety. The player record saves at once, but the inventory is in the character file, which is written only on an export that
/// follows the change by a moment. A crash in between leaves a record and a file that disagree about where the items are. The craft
/// file sequence settles which is current: every transfer between the record and the inventory advances it
/// (<see cref="ICraftSessionWorld.AdvanceFileSequence"/>), and the character file carries the value it was written at. After a crash the
/// file's value tells whether it holds a transfer.
/// </para>
/// <list type="bullet">
/// <item>A debit (<see cref="Start"/>) saves its sequence on the session (<see cref="CraftSessionRecord.DebitSequence"/>). A login whose file
/// is below it finds the components, enhancements and blueprint charge still in the file, so the session is discarded and nothing is returned.</item>
/// <item>A credit (a refund, a held item given back, the finished item) is written to <see cref="Player.PendingCraftReturns"/> with its sequence
/// in the same record save that removes it from its source, so the record always accounts for the items in one place or the other. A login whose
/// file is below the entry's sequence gives the items again; a file at or above it drops the entry. The redo is stored as a new entry, so it is
/// itself protected until a file holds it. Entries are also dropped while playing once an export has covered them.</item>
/// <item>A login compares every entry and the debit with the one sequence the file loaded with, before anything advances it, so each transfer
/// ends up applied once: a file at or above a sequence holds the transfer, and a file below it lacks every effect of it.</item>
/// <item>A credit is only made after the debit it draws on is in the file: <see cref="Fail"/> and <see cref="Succeed"/> flush the character first
/// when the export of the debit has not run, so a file below a credit's sequence always still lacks what the credit gives.</item>
/// <item>Records saved before the sequence existed read as 0, which no file is below, so they settle as they always did.</item>
/// </list>
/// </summary>
public sealed class CraftSessionLifecycle
{
    public const string HeldItemsMessage =
        "Your inventory is full. Items from your craft wait for you; make room, then open a crafting station again.";

    private readonly ICraftSessionWorld _world;
    private readonly IMinigameRandom _random;

    public CraftSessionLifecycle(ICraftSessionWorld world, IMinigameRandom random)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    /// <summary>True when the saved craft is the one the session describes.</summary>
    public static bool IsActive(Player dbPlayer, CraftSession session) =>
        session != null && dbPlayer.ActiveCraftSession != null && dbPlayer.ActiveCraftSession.SessionId == session.SessionId;

    /// <summary>
    /// Commits the recipe's components, the selected enhancements and the blueprint, charging the blueprint's credits and one
    /// licensed run as the original crafting window did, and a station Shipyard's fee for a Capital hull. Nothing is taken when any
    /// step is refused.
    /// </summary>
    public CraftSessionStartResult Start(uint player, Player dbPlayer, CraftSessionStartRequest request)
    {
        DropExportedReturns(player, dbPlayer);
        if (dbPlayer.ActiveCraftSession != null)
            Fail(player, dbPlayer, CraftSessionEndReason.Replaced);

        // A recipe this build does not register is refused before anything is taken (UnavailableRecipeRules).
        if (!_world.RecipeExists(request.Recipe))
            return CraftSessionStartResult.Refused(UnavailableRecipeRules.RecipeMessage);

        if (!_world.CanCraft(player, request.Recipe))
        {
            // A requirement of the recipe's own says what is missing in its own words (a planet identity recipe says where to craft it).
            var problem = _world.GetRequirementProblem(player, request.Recipe);
            return CraftSessionStartResult.Refused(string.IsNullOrWhiteSpace(problem) ? "Recipe requirements not met!" : problem);
        }

        var recipe = _world.GetRecipe(request.Recipe);

        // A Capital hull deed starts a construction at the Shipyard, and a character has one at a time.
        var constructionProblem = _world.GetConstructionProblem(player, recipe);
        if (!string.IsNullOrEmpty(constructionProblem))
            return CraftSessionStartResult.Refused(constructionProblem);

        if (request.HasBlueprint)
        {
            var problem = _world.ValidateBlueprint(player, request.BlueprintItem, request.Recipe);
            if (!string.IsNullOrEmpty(problem))
                return CraftSessionStartResult.Refused(problem);
        }

        // A station Shipyard's fee (space revamp) must be payable beside the blueprint's credits.
        var feeProblem = _world.ValidateStationFee(player, recipe, request.HasBlueprint ? request.BlueprintItem : OBJECT_INVALID);
        if (!string.IsNullOrEmpty(feeProblem))
            return CraftSessionStartResult.Refused(feeProblem);

        // Every check runs before anything is taken, so a refusal never has items to give back.
        if (request.EnhancementItems.Any(item => item != OBJECT_INVALID && !_world.HasEnhancement(player, item)))
            return CraftSessionStartResult.Refused("An enhancement is no longer in your inventory.");

        var components = new List<string>();
        if (!_world.TryTakeComponents(player, recipe, components))
            return CraftSessionStartResult.Refused("Missing components!");

        var enhancements = request.EnhancementItems
            .Select(item => item == OBJECT_INVALID ? string.Empty : _world.TakeEnhancement(player, item))
            .ToList();

        var blueprint = request.HasBlueprint ? _world.ChargeBlueprint(player, request.BlueprintItem) : null;
        var stationFee = _world.ChargeStationFee(player, recipe);
        var sessionId = Guid.NewGuid().ToString();

        // The components, enhancements and blueprint charge are out of the inventory in memory; the file still has them until it is written.
        var debitSequence = _world.AdvanceFileSequence(player);
        dbPlayer.ActiveCraftSession = new CraftSessionRecord
        {
            DebitSequence = debitSequence,
            SessionId = sessionId,
            Recipe = request.Recipe,
            Skill = recipe.Skill,
            HasBlueprint = blueprint != null,
            BlueprintLevel = blueprint?.Level ?? 0,
            StartedUtc = _world.UtcNow,
            Components = components,
            Enhancements = enhancements,
            StationFee = stationFee?.Fee ?? 0,
            StationFeePropertyId = stationFee?.PropertyId,
            ShipyardBuildingId = _world.GetShipyardBuildingId(player, recipe),
            CityId = _world.GetStationCityId(player),
            WorkshopBonus = _world.GetWorkshopBonus(player, recipe.Skill)
        };
        _world.SaveRecord(dbPlayer);
        _world.PersistCharacter(player);
        _world.BeginStationWork(player);
        _world.PlayStationWork(player, recipe.Skill);

        return CraftSessionStartResult.Started(new CraftSession(sessionId, request.Recipe, blueprint));
    }

    /// <summary>
    /// Finishes a craft: creates the item, applies the enhancements whose slot thresholds the quality meets, the food and
    /// blueprint bonuses and the vendor value, records the recipe as crafted and grants XP. Returns null when the session is no
    /// longer the player's saved craft, so a repeated request cannot create a second item.
    /// <para>
    /// The XP is held to the pace the minigame's XP multipliers assume (<see cref="CraftMinigameXp.PaceShare"/>): it is the full amount
    /// when the <paramref name="actionsTaken"/> actions took at least <see cref="CraftMinigameXp.ActionSeconds"/> each since the craft began,
    /// and less in proportion when they were resolved faster.
    /// </para>
    /// </summary>
    public CraftSessionSuccess Succeed(uint player, Player dbPlayer, CraftSession session, MinigameMeter quality, int actionsTaken)
    {
        if (!IsActive(dbPlayer, session))
            return null;

        var record = dbPlayer.ActiveCraftSession;
        DropExportedReturns(player, dbPlayer);
        FlushDebit(player, record);
        var recipe = _world.GetRecipe(record.Recipe);
        var firstTime = !dbPlayer.CraftedRecipes.ContainsKey(record.Recipe);
        var blueprintLevel = session.Blueprint?.Level ?? 0;
        var filledSlots = FilledSlots(record);

        var outcome = CraftOutcomeRules.CalculateSuccess(
            quality,
            recipe.Level,
            PacedBaseXp(dbPlayer, record, recipe, GetRank(dbPlayer, recipe), actionsTaken),
            firstTime,
            blueprintLevel,
            recipe.Category == RecipeCategoryType.Food,
            filledSlots);

        var item = _world.CreateFinishedItem(recipe);
        _world.ApplyVendorValue(item, outcome.VendorValueBonus);

        foreach (var transfer in outcome.Enhancements)
        {
            if (transfer.Transfers)
            {
                _world.ApplyEnhancement(item, record.Enhancements[transfer.Slot - 1], recipe);
                _world.Message(player, ColorToken.Green("Enhancement applied successfully."));
            }
            else
            {
                _world.Message(player, ColorToken.Red(
                    $"Enhancement failed to apply: quality did not reach {transfer.ThresholdPercent}%."));
            }
        }

        if (recipe.Category == RecipeCategoryType.Food)
            _world.ApplyFoodBonus(item, outcome.FoodDurationBonusSeconds, outcome.FoodBonusCharges);

        // What the committed components pass on (ship component traits) is stamped before the blueprint's bonuses, which add to it.
        _world.ApplyComponentTraits(item, record.Recipe, recipe, record.Components);

        if (session.HasBlueprint)
            _world.ApplyBlueprintBonuses(player, item, recipe, session.Blueprint);

        if (firstTime)
            dbPlayer.CraftedRecipes[record.Recipe] = DateTime.UtcNow;

        // The output is listed as a pending return in the save that ends the session, before any of it reaches the inventory: a stop
        // after that save leaves a return the next login gives again, and a stop before it leaves the session to settle as unfinished.
        // The XP the craft earned is entitled in the same save, so a stop between this save and the award loses neither.
        var units = _world.PrepareUnits(player, item, recipe);
        if (_world.IsShipyardRecipe(recipe))
            return SucceedIntoConstruction(player, dbPlayer, record, recipe, item, outcome, units);

        var output = units.Count > 0 ? RecordReturn(player, dbPlayer, units.Select(unit => unit.Serialized).ToList()) : null;
        dbPlayer.ActiveCraftSession = null;
        QueueStationFee(dbPlayer, record);
        if (outcome.Xp > 0)
            AddPendingXp(dbPlayer, recipe.Skill, outcome.Xp);
        _world.SaveRecord(dbPlayer);
        CreditStationFees(player, dbPlayer);

        // The full quantity stays accounted for: units in the inventory stay in the return, the rest move to the held items until there is room.
        var held = units.Where(unit => !_world.DeliverUnit(player, unit)).Select(unit => unit.Serialized).ToList();
        if (held.Count > 0)
        {
            foreach (var serialized in held)
                output.Items.Remove(serialized);
            if (output.Items.Count == 0)
                dbPlayer.PendingCraftReturns.Remove(output);

            dbPlayer.HeldCraftItems ??= new List<string>();
            dbPlayer.HeldCraftItems.AddRange(held);
            _world.SaveRecord(dbPlayer);
            _world.Message(player, HeldItemsMessage);
        }

        _world.PersistCharacter(player);
        _world.EndStationWork(player);

        // XP last, from the entitlement the settlement saved: it is cleared and saved before it is given.
        GrantPendingXp(player, dbPlayer);
        _world.LogCraft(player, $"successfully crafted '{recipe.Resref}'.");

        return new CraftSessionSuccess(item, outcome);
    }

    /// <summary>
    /// Finishes a Capital hull deed's craft (a Shipyard recipe): the finished deed, its traits, enhancements and blueprint bonuses applied,
    /// goes into a construction job at the Shipyard instead of the inventory, and the hull is built over the following days
    /// (<c>CapitalConstruction</c>). The XP and the Shipyard fee settle as any craft's.
    /// <para>
    /// The job is saved before the save that ends the session: a stop between the two leaves a session whose settlement finds the job
    /// (<see cref="ICraftSessionWorld.HasConstruction"/>) and ends it without a refund, never a job beside returned materials.
    /// </para>
    /// </summary>
    private CraftSessionSuccess SucceedIntoConstruction(uint player, Player dbPlayer, CraftSessionRecord record, RecipeDetail recipe,
        uint item, CraftOutcome outcome, List<CraftedUnit> units)
    {
        var deed = units.Count > 0 ? units[0].Serialized : string.Empty;
        _world.DiscardUnits(units);
        if (!string.IsNullOrEmpty(deed))
            _world.BeginConstruction(player, dbPlayer, record, recipe, deed, outcome.Xp);

        dbPlayer.ActiveCraftSession = null;
        QueueStationFee(dbPlayer, record);
        if (outcome.Xp > 0)
            AddPendingXp(dbPlayer, recipe.Skill, outcome.Xp);
        _world.SaveRecord(dbPlayer);
        CreditStationFees(player, dbPlayer);
        _world.EndStationWork(player);

        // XP last, from the entitlement the settlement saved.
        GrantPendingXp(player, dbPlayer);
        _world.LogCraft(player, $"successfully crafted '{recipe.Resref}' and began its construction at Shipyard '{record.ShipyardBuildingId}'.");

        return new CraftSessionSuccess(item, outcome, !string.IsNullOrEmpty(deed));
    }

    /// <summary>
    /// Ends a session whose construction job is already saved (<see cref="SucceedIntoConstruction"/> stopped before the save that ends it):
    /// nothing is returned, since the materials are in the job's deed, and the Shipyard fee settles as any craft's. The XP that success
    /// earned, saved with the job, is entitled in the save that ends the session and given once.
    /// </summary>
    private void EndBuiltSession(uint player, Player dbPlayer, CraftSessionRecord record)
    {
        // The file holds the debit (and the fee paid with it) before the fee reaches the treasury.
        FlushDebit(player, record);
        var xp = _world.ConstructionSuccessXp(record.SessionId);
        dbPlayer.ActiveCraftSession = null;
        QueueStationFee(dbPlayer, record);
        if (xp > 0)
            AddPendingXp(dbPlayer, SkillOf(record), xp);
        _world.SaveRecord(dbPlayer);
        CreditStationFees(player, dbPlayer);
        _world.EndStationWork(player);
        GrantPendingXp(player, dbPlayer);
        _world.LogCraft(player, $"had the craft of '{record.Recipe}' ended without a refund: its construction job {record.SessionId} was already saved.");
    }

    /// <summary>
    /// Ends the saved craft as a failure: each committed component stack and enhancement comes back on a roll above the loss
    /// chance, and the attempt still grants 15% of the base XP. Items that do not fit the inventory are held on the player until
    /// there is room. Does nothing when no craft is saved.
    /// <para>
    /// The XP is held to the modeled pace as <see cref="Succeed"/> holds it, on every path: a window passes its engine's
    /// <paramref name="actionsTaken"/>, and a settlement with no window (a death, a login, a restart, a craft replaced by a new one)
    /// passes null and uses the count the craft saved (<see cref="RecordActions"/>). A craft with no actions earns no XP, so ending one
    /// another way never pays more than closing its window.
    /// </para>
    /// </summary>
    public CraftSettlement Fail(uint player, Player dbPlayer, CraftSessionEndReason reason, int? actionsTaken = null)
    {
        var record = dbPlayer.ActiveCraftSession;
        if (record == null)
            return CraftSettlement.None;

        if (_world.HasConstruction(record.SessionId))
        {
            EndBuiltSession(player, dbPlayer, record);
            return CraftSettlement.None;
        }

        DropExportedReturns(player, dbPlayer);
        FlushDebit(player, record);

        // A craft saved with a recipe this build does not register (a rollback that kept the database) settles under the same loss
        // rule as any other; its XP comes from the recipe's level, which this build does not know, so it earns none.
        var recipe = _world.RecipeExists(record.Recipe) ? _world.GetRecipe(record.Recipe) : null;
        var enhancements = record.Enhancements.Where(e => !string.IsNullOrEmpty(e)).ToList();
        var failure = CraftOutcomeRules.RollFailure(
            _random,
            enhancements.Count,
            record.Components.Count,
            recipe == null ? 0 : PacedBaseXp(dbPlayer, record, recipe, GetRank(dbPlayer, recipe), actionsTaken ?? record.ActionsTaken),
            record.BlueprintLevel);

        var kept = new List<string>();
        for (var index = 0; index < enhancements.Count; index++)
        {
            if (failure.EnhancementsKept[index])
                kept.Add(enhancements[index]);
        }

        for (var index = 0; index < record.Components.Count; index++)
        {
            if (failure.ComponentsKept[index])
                kept.Add(record.Components[index]);
        }

        var total = enhancements.Count + record.Components.Count;
        dbPlayer.HeldCraftItems ??= new List<string>();
        dbPlayer.HeldCraftItems.AddRange(kept);
        dbPlayer.ActiveCraftSession = null;
        QueueStationFee(dbPlayer, record);

        // The failure's XP is entitled on the record, saved with the settlement it belongs to. It is given after the save (at once for a
        // living player), and stays there while the player is dead or when the server stops before it is given.
        if (failure.Xp > 0)
            AddPendingXp(dbPlayer, recipe?.Skill ?? record.Skill, failure.Xp);

        _world.SaveRecord(dbPlayer);
        CreditStationFees(player, dbPlayer);
        _world.EndStationWork(player);

        // Returns what fits, and exports the character when it did. When nothing comes back the file already lacks the committed
        // materials (the start exported it), so the record and the file agree.
        ReturnHeldItems(player, dbPlayer);

        if (reason != CraftSessionEndReason.Broken)
        {
            _world.Message(player, ColorToken.Red(
                $"Your unfinished craft failed. {total - kept.Count} of {total} items were lost."));
        }

        // XP last, from the entitlement the settlement saved.
        GrantPendingXp(player, dbPlayer);
        _world.LogCraft(player, $"failed to craft '{record.Recipe}' ({reason}).");

        return new CraftSettlement(true, total - kept.Count, kept.Count, failure.Xp);
    }

    /// <summary>
    /// Saves the actions the craft has resolved on its record, so a settlement with no window (<see cref="Fail"/> with no count) holds the
    /// XP to the same pace as the window would. Does nothing when the session is no longer the player's saved craft.
    /// </summary>
    public void RecordActions(Player dbPlayer, CraftSession session, int actionsTaken)
    {
        if (!IsActive(dbPlayer, session))
            return;

        dbPlayer.ActiveCraftSession.ActionsTaken = actionsTaken;
        _world.SaveRecord(dbPlayer);
    }

    /// <summary>
    /// Settles a craft left over from a login, comparing the player record with the character file the player just loaded: a crash can
    /// leave a file that predates item transfers the record already counts. Gives again each credit the file lacks, discards a session
    /// whose debit the file lacks, then settles whatever craft is left as <see cref="SettleLeftover"/> does. Call it once at login, before
    /// anything changes the inventory; it is for a freshly loaded file only, because while playing the memory is current and the file is behind.
    /// </summary>
    public CraftSettlement RecoverAtLogin(uint player, Player dbPlayer, CraftSessionEndReason reason)
    {
        var file = _world.LoadedSequence(player);
        var changed = false;
        var placed = new List<string>();

        // Fees whose payment the file holds are credited (once); a fee whose payment the file predates was rolled back with the gold.
        CreditStationFees(player, dbPlayer, atLogin: true);

        var pending = dbPlayer.PendingCraftReturns;
        if (pending is { Count: > 0 })
        {
            var redo = pending.Where(entry => entry.Sequence > file).OrderBy(entry => entry.Sequence).ToList();
            pending.Clear();
            changed = true;

            foreach (var item in redo.SelectMany(entry => entry.Items))
            {
                if (_world.TryReturnItem(player, item))
                {
                    placed.Add(item);
                    continue;
                }

                dbPlayer.HeldCraftItems ??= new List<string>();
                dbPlayer.HeldCraftItems.Add(item);
            }

            if (redo.Count > 0)
                _world.LogCraft(player, $"had {redo.Sum(entry => entry.Items.Count)} craft item(s) returned again after the character file predated them (file sequence {file}).");

            // The redone items are in the inventory only in memory, so they wait in a new entry until a file holds them.
            if (placed.Count > 0)
                RecordReturn(player, dbPlayer, placed);
        }

        var record = dbPlayer.ActiveCraftSession;
        if (record != null && record.DebitSequence > file)
        {
            // The file predates the debit, so it still holds the components, the enhancements and the blueprint charge or credits.
            dbPlayer.ActiveCraftSession = null;
            changed = true;
            _world.LogCraft(player, $"had an unfinished craft of '{record.Recipe}' discarded without a refund: the character file (sequence {file}) predates its debit (sequence {record.DebitSequence}).");
        }

        if (changed)
            _world.SaveRecord(dbPlayer);
        if (placed.Count > 0)
            _world.PersistCharacter(player);

        return SettleLeftover(player, dbPlayer, reason);
    }

    /// <summary>
    /// Settles a craft left over from a logout, death or restart, then gives back any held items that now fit. Call it whenever a
    /// crafting window opens; at login call <see cref="RecoverAtLogin"/>, which ends with this.
    /// </summary>
    public CraftSettlement SettleLeftover(uint player, Player dbPlayer, CraftSessionEndReason reason)
    {
        GrantPendingXp(player, dbPlayer);
        CreditStationFees(player, dbPlayer);
        var settlement = Fail(player, dbPlayer, reason);
        if (!settlement.Settled)
            ReturnHeldItems(player, dbPlayer);

        return settlement;
    }

    /// <summary>
    /// Gives the player the XP a craft settlement entitled them to (<see cref="Player.PendingCraftXp"/>), once. Every settlement saves its XP
    /// there in the same record save that ends the craft, and then calls this, so the XP survives a stop between the settlement and the
    /// award, and a dead player's XP waits for a respawn or login. Does nothing while the player cannot receive XP. Returns whether any
    /// XP was given.
    /// <para>
    /// Each skill's XP is given and taken off the entitlement in the same player save (<see cref="ICraftSessionWorld.AwardPendingXp"/>),
    /// so a second call, a relog or a crash can neither give it twice nor lose it.
    /// </para>
    /// </summary>
    public bool GrantPendingXp(uint player, Player dbPlayer)
    {
        var pending = dbPlayer.PendingCraftXp;
        if (pending == null || pending.Count == 0 || !_world.CanReceiveXp(player))
            return false;

        // Each skill's XP is given and taken off the entitlement in one save, so a stop between them cannot lose or repeat it.
        var given = false;
        foreach (var (skill, xp) in pending.ToList())
            given |= _world.AwardPendingXp(player, dbPlayer, skill, xp);

        return given;
    }

    /// <summary>Gives back held items that fit the inventory now. Returns how many are still held.</summary>
    public int ReturnHeldItems(uint player, Player dbPlayer)
    {
        var held = dbPlayer.HeldCraftItems;
        if (held == null || held.Count == 0)
            return 0;

        DropExportedReturns(player, dbPlayer);
        var remaining = new List<string>();
        var given = new List<string>();
        foreach (var serialized in held)
        {
            if (_world.TryReturnItem(player, serialized))
                given.Add(serialized);
            else
                remaining.Add(serialized);
        }

        if (given.Count > 0)
        {
            // The items leave the record in the same save that lists them as a pending return, so a crash before the export loses none.
            held.Clear();
            held.AddRange(remaining);
            RecordReturn(player, dbPlayer, given);
            _world.SaveRecord(dbPlayer);
            _world.PersistCharacter(player);
        }

        if (held.Count > 0)
            _world.Message(player, HeldItemsMessage);

        return held.Count;
    }

    /// <summary>
    /// Lists a fee a quick craft took from the player (no session holds it) for the station's treasury, at the next craft file sequence,
    /// saves the record and asks for an export. It is credited once a character file holds the payment (<see cref="CreditStationFees"/>).
    /// </summary>
    public void QueueStationFee(uint player, Player dbPlayer, StationFeeCharge charge)
    {
        if (charge == null || charge.Fee <= 0)
            return;

        dbPlayer.PendingStationFees ??= new List<PendingStationFee>();
        dbPlayer.PendingStationFees.Add(new PendingStationFee
        {
            Id = Guid.NewGuid().ToString(),
            PropertyId = charge.PropertyId,
            Fee = charge.Fee,
            Sequence = _world.AdvanceFileSequence(player)
        });
        _world.SaveRecord(dbPlayer);
        _world.PersistCharacter(player);
    }

    /// <summary>
    /// Credits the station treasury with every fee whose payment a character file holds, each once, and forgets it. While playing that is
    /// a fee at or below the exported sequence; at login (<paramref name="atLogin"/>) one at or below the loaded file's, and a fee above
    /// it is dropped uncredited, because the crash that lost the file's payment gave the player the credits back. Returns whether any
    /// fee was settled.
    /// <para>
    /// The credit and its id are saved on the station before the player's save forgets the fee, so a stop in between leaves a fee the
    /// next call finds already credited (<see cref="ICraftSessionWorld.CreditStationFee"/>): the treasury is paid exactly once.
    /// </para>
    /// </summary>
    public bool CreditStationFees(uint player, Player dbPlayer, bool atLogin = false)
    {
        var pending = dbPlayer.PendingStationFees;
        if (pending == null || pending.Count == 0)
            return false;

        var held = atLogin ? _world.LoadedSequence(player) : _world.ExportedSequence(player);
        var settled = false;
        foreach (var fee in pending.ToList())
        {
            if (fee.Sequence <= held)
            {
                _world.CreditStationFee(player, fee);
                pending.Remove(fee);
                settled = true;
            }
            else if (atLogin)
            {
                pending.Remove(fee);
                settled = true;
                _world.LogCraft(player, $"had a station fee of {fee.Fee} credits dropped uncredited: the character file (sequence {held}) predates its payment (sequence {fee.Sequence}).");
            }
        }

        if (settled)
            _world.SaveRecord(dbPlayer);

        return settled;
    }

    /// <summary>
    /// Moves an ending craft's station fee to the player's pending fees, in the save that ends the craft. Its payment left the player
    /// with the craft's debit, so it waits on the debit's sequence.
    /// </summary>
    private static void QueueStationFee(Player dbPlayer, CraftSessionRecord record)
    {
        if (record.StationFee <= 0)
            return;

        dbPlayer.PendingStationFees ??= new List<PendingStationFee>();
        dbPlayer.PendingStationFees.Add(new PendingStationFee
        {
            Id = record.SessionId,
            PropertyId = record.StationFeePropertyId,
            Fee = record.StationFee,
            Sequence = record.DebitSequence
        });
    }

    /// <summary>
    /// Lists items just put in the inventory as a pending return at the next craft file sequence. The caller saves the record, in the same
    /// save that takes the items off the record, and then exports the character.
    /// </summary>
    private PendingCraftReturn RecordReturn(uint player, Player dbPlayer, List<string> items)
    {
        var entry = new PendingCraftReturn
        {
            Sequence = _world.AdvanceFileSequence(player),
            Items = items
        };
        dbPlayer.PendingCraftReturns ??= new List<PendingCraftReturn>();
        dbPlayer.PendingCraftReturns.Add(entry);
        return entry;
    }

    /// <summary>Forgets pending returns an export has since put in the character file. The next save of the record keeps the change.</summary>
    private void DropExportedReturns(uint player, Player dbPlayer)
    {
        var pending = dbPlayer.PendingCraftReturns;
        if (pending == null || pending.Count == 0)
            return;

        var exported = _world.ExportedSequence(player);
        pending.RemoveAll(entry => entry.Sequence <= exported);
    }

    /// <summary>
    /// Writes the character file first when it may not yet hold the session's debit. Items only leave the record for the inventory after the
    /// file has lost them, so a file below a later return always still lacks what the return gives.
    /// </summary>
    private void FlushDebit(uint player, CraftSessionRecord record)
    {
        if (record.DebitSequence > _world.ExportedSequence(player))
            _world.FlushCharacter(player);
    }

    /// <summary>
    /// The recipe's base XP held to the modeled pace: scaled by the share the craft's actions earned in the time since it began
    /// (<see cref="CraftMinigameXp.PaceShare"/>), by the world's clock, and then by the points the player's city adds for a craft made at
    /// a station in it (Artisans' Charter), judged now and for the city the craft recorded when it started.
    /// </summary>
    private int PacedBaseXp(Player dbPlayer, CraftSessionRecord record, RecipeDetail recipe, int rank, int actionsTaken)
    {
        var elapsedSeconds = (_world.UtcNow - record.StartedUtc).TotalSeconds;
        var paced = CraftMinigameXp.ScaleBaseXp(
            CraftMinigameXp.BaseXp(recipe, rank),
            CraftMinigameXp.PaceShare(elapsedSeconds, actionsTaken));
        return EdictBonusRules.ScaleCraftXp(paced, _world.GetCraftXpBonusPoints(dbPlayer, record.CityId));
    }

    /// <summary>The craft's skill: the registered recipe's, else the one the record saved when it started.</summary>
    private SkillType SkillOf(CraftSessionRecord record) =>
        _world.RecipeExists(record.Recipe) ? _world.GetRecipe(record.Recipe).Skill : record.Skill;

    private static void AddPendingXp(Player dbPlayer, SkillType skill, int xp)
    {
        dbPlayer.PendingCraftXp ??= new Dictionary<SkillType, int>();
        dbPlayer.PendingCraftXp[skill] = dbPlayer.PendingCraftXp.GetValueOrDefault(skill) + xp;
    }

    private static List<int> FilledSlots(CraftSessionRecord record)
    {
        var slots = new List<int>();
        for (var index = 0; index < record.Enhancements.Count; index++)
        {
            if (!string.IsNullOrEmpty(record.Enhancements[index]))
                slots.Add(index + 1);
        }

        return slots;
    }

    private static int GetRank(Player dbPlayer, RecipeDetail recipe) =>
        dbPlayer.Skills.TryGetValue(recipe.Skill, out var skill) ? skill.Rank : 0;
}
