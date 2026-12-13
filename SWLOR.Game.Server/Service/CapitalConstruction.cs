using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.CraftService.Research;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// Capital hulls built over several days at a station Shipyard (space revamp, capital construction): the jobs a Capital deed's craft
    /// starts, their escrow and deposits, claiming the finished deed, cancelling, a lost Shipyard, and the login check. Rules:
    /// <see cref="CapitalConstructionRules"/>.
    /// <para>
    /// Crash safety follows the crafting sessions (<see cref="CraftSessionLifecycle"/>), on the same craft file sequence:
    /// </para>
    /// <list type="bullet">
    /// <item>A job is created with its craft's debit sequence (<see cref="CapitalConstructionJob.StartSequence"/>). A login whose character
    /// file predates it still holds the materials, so the job is discarded.</item>
    /// <item>A deposit takes the credits at once but waits on the depositor's record (<see cref="Player.PendingConstructionDeposits"/>) with
    /// the sequence of the payment; the escrow takes it, once, after a character file holds the payment. A login whose file predates it
    /// got the credits back with the file, so the deposit is dropped.</item>
    /// <item>A claim or cancel stamps the job with the sequence of its hand-back, writes the character file and only then deletes the job
    /// (the research jobs' <c>FinishDelivery</c>). A login whose file lacks the hand-back keeps the job, to be claimed or cancelled again.</item>
    /// </list>
    /// </summary>
    public static class CapitalConstruction
    {
        private static NwnCraftSessionWorld Files => NwnCraftSessionWorld.Instance;

        // Lookups

        /// <summary>The player's construction job, or null. A character has at most one.</summary>
        public static CapitalConstructionJob GetJob(string playerId) => GetJobs(playerId).FirstOrDefault();

        private static List<CapitalConstructionJob> GetJobs(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
                return new List<CapitalConstructionJob>();

            var query = new DBQuery<CapitalConstructionJob>()
                .AddFieldSearch(nameof(CapitalConstructionJob.PlayerId), playerId, false);
            var count = (int)DB.SearchCount(query);
            return count <= 0 ? new List<CapitalConstructionJob>() : DB.Search(query.AddPaging(count, 0)).ToList();
        }

        /// <summary>Every job at the Shipyard building, oldest first.</summary>
        public static List<CapitalConstructionJob> GetJobsAt(string buildingId)
        {
            if (string.IsNullOrWhiteSpace(buildingId))
                return new List<CapitalConstructionJob>();

            var query = new DBQuery<CapitalConstructionJob>()
                .AddFieldSearch(nameof(CapitalConstructionJob.ShipyardBuildingId), buildingId, false);
            var count = (int)DB.SearchCount(query);
            return count <= 0
                ? new List<CapitalConstructionJob>()
                : DB.Search(query.AddPaging(count, 0)).OrderBy(x => x.StartedUtc).ToList();
        }

        /// <summary>Why the player cannot start a Capital hull's craft now, or an empty string: one construction per character.</summary>
        public static string GetStartProblem(uint player)
        {
            var job = GetJob(GetObjectUUID(player));
            return job == null
                ? string.Empty
                : $"You already have a Capital hull under construction (the {job.HullName}). Claim or cancel it before you start another.";
        }

        /// <summary>Whether the deed recipe builds an Advanced hull.</summary>
        public static bool IsAdvanced(RecipeType recipe) =>
            RevampShipCatalog.Hulls.FirstOrDefault(x => x.RecipeType == recipe)?.Advanced ?? false;

        /// <summary>The build speed the droid assigned to the job's Shipyard adds to a day, in percent; 0 without a Shipyard or droid.</summary>
        public static int GetDroidPercent(CapitalConstructionJob job)
        {
            if (job == null || string.IsNullOrEmpty(job.ShipyardBuildingId))
                return 0;

            var state = DB.Get<StationBuildingState>(StationBuildingState.KeyFor(job.ShipyardBuildingId));
            return state == null ? 0 : StationBuildings.GetDroidPercent(state);
        }

        // Settling

        /// <summary>Brings the job up to now (<see cref="CapitalConstructionRules.Advance"/>) and saves it when anything changed.</summary>
        public static CapitalConstructionAdvance Settle(CapitalConstructionJob job)
        {
            var result = CapitalConstructionRules.Advance(job, DateTime.UtcNow, GetDroidPercent(job));
            if (result.Changed)
            {
                DB.Set(job);
                Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - job {job.Id} ({job.HullName}, builder {job.PlayerId}): " +
                                             $"{result.DaysWorked} day(s) worked, {result.DaysCharged} day(s) charged ({result.Charged} credits); " +
                                             $"progress {job.Progress}/{job.RequiredProgress}, escrow {job.Escrow}, {job.Status}.");
            }

            return result;
        }

        /// <summary>Settles every job at the Shipyard. Run it before the Shipyard's droid changes, so the days before keep their speed.</summary>
        public static void SettleShipyard(string buildingId)
        {
            foreach (var job in GetJobsAt(buildingId))
                Settle(job);
        }

        // Starting

        /// <summary>
        /// Saves a construction job for a Capital deed whose craft just succeeded, at the Shipyard the craft started at. The job's id is the
        /// craft session's, so the craft's settlement can tell that the session was built. A Shipyard lost during the craft leaves the job
        /// unassigned, to be resumed at another.
        /// </summary>
        public static void Begin(uint player, Player dbPlayer, CraftSessionRecord record, RecipeDetail recipe, string serializedDeed, int successXp)
        {
            var building = string.IsNullOrEmpty(record.ShipyardBuildingId) ? null : DB.Get<WorldProperty>(record.ShipyardBuildingId);
            var station = StationBuildings.GetStation(building);
            var job = new CapitalConstructionJob
            {
                Id = record.SessionId,
                PlayerId = dbPlayer.Id,
                ShipyardBuildingId = station == null ? string.Empty : building.Id,
                StationId = station?.Id ?? string.Empty,
                StationName = station?.CustomName ?? string.Empty,
                BuilderName = GetName(player),
                Recipe = record.Recipe,
                HullName = CapitalConstructionRules.HullName(Craft.GetRecipeName(recipe)),
                SerializedDeed = serializedDeed,
                StartSequence = record.DebitSequence,
                SuccessXp = Math.Max(0, successXp),
            };
            CapitalConstructionRules.Initialize(job, IsAdvanced(record.Recipe), DateTime.UtcNow);
            DB.Set(job);

            var days = CapitalConstructionRules.WorkDays(job.Advanced);
            var where = station == null ? "Its Shipyard is gone, so resume it at any Shipyard that admits you." : $"It waits at the {station.CustomName} Shipyard.";
            SendMessageToPC(player, ColorToken.Green(
                $"Construction of the {job.HullName} has begun: {days} work-days at {job.DailyCharge:N0} credits each. {where} " +
                "Work starts once its escrow at the Shipyard console covers a day."));
            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - {PlayerName.GetAuditName(player)} began job {job.Id} ({job.HullName}, {(job.Advanced ? "Advanced" : "Standard")}) " +
                                         $"at Shipyard {job.ShipyardBuildingId} on station '{job.StationName}' ({job.StationId}).");
        }

        // Deposits

        /// <summary>
        /// Deposits credits toward a job's escrow. Anyone may, up to what the hull still needs; the credits are destroyed. Returns the reason
        /// when nothing was deposited. The escrow takes the deposit once the character file holds the payment (<see cref="CreditDeposits"/>).
        /// </summary>
        public static string Deposit(uint player, string jobId, int amount)
        {
            var job = string.IsNullOrEmpty(jobId) ? null : DB.Get<CapitalConstructionJob>(jobId);
            if (job != null)
                Settle(job);

            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (dbPlayer == null)
                return "Your character could not be loaded.";

            // A deposit already credited (its refund awaiting the character file) is in the escrow, not in flight.
            var inFlight = dbPlayer.PendingConstructionDeposits?.Where(x => x.JobId == jobId && x.RefundSequence == 0).Sum(x => (long)x.Amount) ?? 0;
            var problem = CapitalConstructionRules.GetDepositProblem(job, amount, inFlight, GetGold(player));
            if (!string.IsNullOrEmpty(problem))
                return problem;

            AssignCommand(player, () => TakeGoldFromCreature(amount, player, true));
            dbPlayer.PendingConstructionDeposits ??= new List<PendingConstructionDeposit>();
            var deposit = new PendingConstructionDeposit
            {
                Id = Guid.NewGuid().ToString(),
                JobId = job.Id,
                Amount = amount,
                Sequence = Files.AdvanceFileSequence(player),
            };
            dbPlayer.PendingConstructionDeposits.Add(deposit);
            DB.Set(dbPlayer);
            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - {PlayerName.GetAuditName(player)} deposited {amount} credits toward job {job.Id} ({job.HullName}, builder {job.PlayerId}); deposit {deposit.Id}, sequence {deposit.Sequence}.");

            // The gold leaves when this script ends, so the file is written after it; the escrow takes the deposit once that file holds it.
            Files.FlushCharacterAfterScript(player, () => CreditDeposits(player));
            return string.Empty;
        }

        /// <summary>
        /// Adds to their jobs' escrow every deposit of the player that a character file holds, each once. While playing that is a deposit at
        /// or below the exported sequence; at login (<paramref name="atLogin"/>) one at or below the loaded file's, and a deposit above it is
        /// dropped, because the crash that lost its payment gave the credits back. A deposit whose job is gone, or what is over what its hull
        /// still needs, goes back to the player: the deposit is kept with the sequence of that refund until a character file holds it, and
        /// a login whose file lacks the refund gives it again. Returns whether any deposit was settled.
        /// </summary>
        public static bool CreditDeposits(uint player, bool atLogin = false)
        {
            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            var pending = dbPlayer?.PendingConstructionDeposits;
            if (pending == null || pending.Count == 0)
                return false;

            var held = atLogin ? Files.LoadedSequence(player) : Files.ExportedSequence(player);
            var settled = false;
            var refunds = new List<PendingConstructionDeposit>();
            var released = new List<PendingConstructionDeposit>();
            foreach (var deposit in pending.ToList())
            {
                if (deposit.RefundSequence > 0)
                {
                    // Credited, and its refund given: forgotten once a file holds the refund; given again when the loaded file lacks it.
                    if (deposit.RefundSequence <= held)
                    {
                        pending.Remove(deposit);
                        released.Add(deposit);
                        settled = true;
                    }
                    else if (atLogin)
                    {
                        refunds.Add(deposit);
                        settled = true;
                        Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - refund of {deposit.Refund} credits for deposit {deposit.Id} by {PlayerName.GetAuditName(player)} given again: the character file (sequence {held}) predates it (sequence {deposit.RefundSequence}).");
                    }

                    continue;
                }

                if (deposit.Sequence <= held)
                {
                    long refund;
                    var job = DB.Get<CapitalConstructionJob>(deposit.JobId);
                    if (job == null || job.DeliverySequence > 0)
                    {
                        // An ended job (or one whose claim or cancel already handed its escrow over) takes nothing more. One that
                        // credited the deposit first keeps it (on its receipt once gone): only what its escrow did not take comes back.
                        var credited = job?.CreditedDeposits ??
                                       DB.Get<CapitalConstructionReceipt>(CapitalConstructionReceipt.KeyFor(deposit.JobId))?.CreditedDeposits;
                        if (credited != null && credited.TryGetValue(deposit.Id, out var excess))
                        {
                            refund = excess;
                            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - deposit {deposit.Id} of {deposit.Amount} credits by {PlayerName.GetAuditName(player)} settled against ended job {deposit.JobId}: it took {deposit.Amount - excess}, {excess} returned.");
                        }
                        else
                        {
                            refund = deposit.Amount;
                            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - deposit {deposit.Id} of {deposit.Amount} credits by {PlayerName.GetAuditName(player)} returned: job {deposit.JobId} no longer exists.");
                        }
                    }
                    else if (CapitalConstructionRules.CreditDeposit(job, deposit.Id, deposit.Amount, DateTime.UtcNow, GetDroidPercent(job), out refund))
                    {
                        // The job saves the credit and its excess under the deposit's id before the player's record changes, so a stop in
                        // between neither credits it twice nor loses what it returns.
                        DB.Set(job);
                        Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - job {job.Id} took deposit {deposit.Id} ({deposit.Amount - refund} of {deposit.Amount} credits); escrow {job.Escrow}, {job.Status}.");
                    }

                    settled = true;
                    if (refund > 0)
                    {
                        deposit.Refund = (int)refund;
                        refunds.Add(deposit);
                    }
                    else
                    {
                        pending.Remove(deposit);
                        released.Add(deposit);
                    }
                }
                else if (atLogin)
                {
                    pending.Remove(deposit);
                    settled = true;
                    Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - deposit {deposit.Id} of {deposit.Amount} credits by {PlayerName.GetAuditName(player)} dropped: the character file (sequence {held}) predates its payment (sequence {deposit.Sequence}).");
                }
            }

            if (refunds.Count > 0)
            {
                var total = refunds.Sum(x => (long)x.Refund);
                GiveGoldToCreature(player, (int)total);
                var sequence = Files.AdvanceFileSequence(player);
                foreach (var deposit in refunds)
                    deposit.RefundSequence = sequence;

                DB.Set(dbPlayer);
                SendMessageToPC(player, $"{total:N0} credits of your Shipyard deposit were returned: the hull did not need them.");
                // Once the file holds the refund, the next pass forgets the deposits.
                Files.FlushCharacterAfterScript(player, () => CreditDeposits(player));
            }
            else if (settled)
            {
                DB.Set(dbPlayer);
            }

            foreach (var deposit in released)
                ReleaseCredit(deposit);

            return settled;
        }

        /// <summary>
        /// Forgets a deposit's credit on its job, or on the receipt of a job that ended, once its depositor's record has let go of the
        /// deposit; an emptied receipt is deleted. A stop before this only leaves the id behind, which nothing will ask for again.
        /// </summary>
        private static void ReleaseCredit(PendingConstructionDeposit deposit)
        {
            var job = DB.Get<CapitalConstructionJob>(deposit.JobId);
            if (job != null)
            {
                if (job.CreditedDeposits?.Remove(deposit.Id) == true)
                    DB.Set(job);
                return;
            }

            var receipt = DB.Get<CapitalConstructionReceipt>(CapitalConstructionReceipt.KeyFor(deposit.JobId));
            if (receipt?.CreditedDeposits == null || !receipt.CreditedDeposits.Remove(deposit.Id))
                return;

            if (receipt.CreditedDeposits.Count == 0)
                DB.Delete<CapitalConstructionReceipt>(receipt.Id);
            else
                DB.Set(receipt);
        }

        /// <summary>
        /// Deletes a claimed, cancelled or overflowed job. The deposits it credited whose depositors still hold them are kept on a receipt
        /// first (<see cref="CapitalConstructionReceipt"/>), so their settling never returns what the escrow took.
        /// </summary>
        private static void EndJob(CapitalConstructionJob job)
        {
            if (job.CreditedDeposits is { Count: > 0 })
            {
                DB.Set(new CapitalConstructionReceipt
                {
                    Id = CapitalConstructionReceipt.KeyFor(job.Id),
                    CreditedDeposits = new Dictionary<string, long>(job.CreditedDeposits),
                });
            }

            DB.Delete<CapitalConstructionJob>(job.Id);
        }

        // Claiming, cancelling and resuming

        /// <summary>
        /// Gives the builder the finished deed at the Shipyard that built it, with any credits left in escrow, and ends the job. Returns the
        /// reason when it cannot.
        /// </summary>
        public static string Claim(uint player, string jobId, string buildingId)
        {
            var job = string.IsNullOrEmpty(jobId) ? null : DB.Get<CapitalConstructionJob>(jobId);
            if (job == null)
                return "That construction no longer exists.";
            if (job.PlayerId != GetObjectUUID(player))
                return "Only its builder can claim this hull.";

            Settle(job);
            if (job.Status != CapitalConstructionStatus.Complete)
                return "The hull is not finished yet.";
            if (job.ShipyardBuildingId != buildingId)
                return "Claim the hull at the Shipyard that built it.";
            if (job.DeliverySequence > 0)
                return "That hull was already claimed.";

            var deed = ObjectPlugin.Deserialize(job.SerializedDeed);
            if (!GetIsObjectValid(deed))
            {
                Log.Write(LogGroup.Error, $"CAPITAL CONSTRUCTION - the deed of job {job.Id} ({job.HullName}) could not be restored.", true);
                return "The deed could not be restored. Please report this to staff.";
            }

            if (!Item.TryAcquireItem(player, deed))
                return $"{Item.InventoryFullShortMessage} Make room for the deed.";

            var refund = job.Escrow;
            if (refund > 0)
                GiveGoldToCreature(player, (int)refund);

            FinishDelivery(player, job);
            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - {PlayerName.GetAuditName(player)} claimed the {job.HullName} deed of job {job.Id}" +
                                         (refund > 0 ? $" and {refund} credits of escrow." : "."));
            SendMessageToPC(player, ColorToken.Green($"The {job.HullName} is built. Its deed is in your inventory." +
                                                     (refund > 0 ? $" {refund:N0} credits left in its escrow were returned to you." : string.Empty)));
            return string.Empty;
        }

        /// <summary>
        /// Ends an unfinished job at its builder's request: the credits left in escrow come back, while the paid days (the day in progress
        /// among them) and the materials are lost. Returns the reason when it cannot.
        /// </summary>
        public static string Cancel(uint player, string jobId)
        {
            var job = string.IsNullOrEmpty(jobId) ? null : DB.Get<CapitalConstructionJob>(jobId);
            if (job == null)
                return "That construction no longer exists.";
            if (job.PlayerId != GetObjectUUID(player))
                return "Only its builder can cancel this hull.";

            Settle(job);
            if (job.Status == CapitalConstructionStatus.Complete)
                return "The hull is finished: claim it instead.";
            if (job.DeliverySequence > 0)
                return "That construction was already cancelled.";

            var refund = job.Escrow;
            if (refund > 0)
                GiveGoldToCreature(player, (int)refund);

            FinishDelivery(player, job);
            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - {PlayerName.GetAuditName(player)} cancelled job {job.Id} ({job.HullName}) at progress " +
                                         $"{job.Progress}/{job.RequiredProgress} after {job.TotalCharged} credits charged; {refund} credits of escrow returned.");
            SendMessageToPC(player, $"Construction of the {job.HullName} was cancelled." +
                                    (refund > 0 ? $" {refund:N0} credits left in its escrow were returned to you." : string.Empty));
            return string.Empty;
        }

        /// <summary>
        /// Moves the builder's unassigned job to the Shipyard they stand at, when it admits them, with no second fee. Returns the reason
        /// when it cannot.
        /// </summary>
        public static string Resume(uint player, string jobId, string buildingId)
        {
            var job = string.IsNullOrEmpty(jobId) ? null : DB.Get<CapitalConstructionJob>(jobId);
            if (job == null)
                return "That construction no longer exists.";
            if (job.PlayerId != GetObjectUUID(player))
                return "Only its builder can move this hull.";
            if (job.Status != CapitalConstructionStatus.Unassigned)
                return "This hull already has a Shipyard.";

            var building = string.IsNullOrEmpty(buildingId) ? null : DB.Get<WorldProperty>(buildingId);
            var station = StationBuildings.GetStation(building);
            if (station == null || building.StructureType != StructureType.Shipyard)
                return "This Shipyard is gone.";

            var error = StationBuildings.GetShipyardAccessError(player, building);
            if (!string.IsNullOrEmpty(error))
                return error;

            var state = DB.Get<StationBuildingState>(StationBuildingState.KeyFor(building.Id));
            CapitalConstructionRules.Resume(job, building.Id, station.Id, station.CustomName, DateTime.UtcNow,
                state == null ? 0 : StationBuildings.GetDroidPercent(state));
            DB.Set(job);
            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - {PlayerName.GetAuditName(player)} resumed job {job.Id} ({job.HullName}) at Shipyard {building.Id} on station '{station.CustomName}' ({station.Id}); {job.Status}.");
            return string.Empty;
        }

        /// <summary>
        /// Stamps the job with the sequence of what the builder was just given (the deed, the escrow), saves it, writes the character file
        /// and only then deletes the job. A stop before the file is written leaves the job for the next login to restore.
        /// </summary>
        private static void FinishDelivery(uint player, CapitalConstructionJob job)
        {
            job.DeliverySequence = Files.AdvanceFileSequence(player);
            DB.Set(job);
            Files.FlushCharacter(player);
            EndJob(job);
        }

        // A lost Shipyard

        /// <summary>
        /// A Shipyard is being deleted (retrieved, or its station lost). Each of its jobs is brought up to now; an unfinished one becomes
        /// unassigned and paused, its day in progress returned to its escrow, and a finished one's deed goes to its builder's /overflow.
        /// </summary>
        public static void OnShipyardDeleted(WorldProperty building)
        {
            foreach (var job in GetJobsAt(building.Id))
            {
                Settle(job);
                if (job.DeliverySequence > 0)
                {
                    // A claim or cancel still waits on its builder's character file: the next login finishes it, or undoes it and,
                    // the Shipyard being gone, sends a finished deed to /overflow then (RecoverAtLogin). The deed never goes twice.
                    if (job.Status == CapitalConstructionStatus.Complete)
                        job.ShipyardBuildingId = string.Empty;
                    else
                        CapitalConstructionRules.Unassign(job);
                    DB.Set(job);
                    Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - job {job.Id} ({job.HullName}, builder {job.PlayerId}) lost Shipyard {building.Id} with its claim or cancel waiting on the builder's character file (sequence {job.DeliverySequence}).");
                    continue;
                }

                if (job.Status == CapitalConstructionStatus.Complete)
                {
                    SendDeedToOverflow(job);
                    continue;
                }

                CapitalConstructionRules.Unassign(job);
                DB.Set(job);
                Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - job {job.Id} ({job.HullName}, builder {job.PlayerId}) lost Shipyard {building.Id}: unassigned at progress {job.Progress}/{job.RequiredProgress}, escrow {job.Escrow}.");
            }
        }

        private static bool ShipyardExists(string buildingId) =>
            !string.IsNullOrEmpty(buildingId) && DB.Get<WorldProperty>(buildingId) is { StructureType: StructureType.Shipyard, IsQueuedForDeletion: false };

        /// <summary>
        /// Moves a finished job's deed to its builder's overflow store and ends the job. The overflow record's id comes from the job, so a
        /// stop between the two writes the same record again.
        /// </summary>
        private static void SendDeedToOverflow(CapitalConstructionJob job)
        {
            var recipe = Craft.RecipeExists(job.Recipe) ? Craft.GetRecipe(job.Recipe) : null;
            DB.Set(new OverflowItem
            {
                Id = "capital-deed:" + job.Id,
                PlayerId = job.PlayerId,
                Name = recipe == null ? job.HullName : Craft.GetRecipeName(recipe),
                Resref = recipe?.Resref ?? string.Empty,
                Tag = recipe?.Resref ?? string.Empty,
                Quantity = 1,
                Data = job.SerializedDeed,
            });
            EndJob(job);
            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - the finished {job.HullName} deed of job {job.Id} went to player {job.PlayerId}'s overflow store: its Shipyard was lost.");
        }

        // Login

        /// <summary>
        /// Settles the player's construction against the character file just loaded, credits or drops their deposits, brings their job up to
        /// now and tells them where it stands.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void CheckConstructionAtLogin()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player))
                return;

            RecoverAtLogin(player);
            CreditDeposits(player, atLogin: true);

            var job = GetJob(GetObjectUUID(player));
            if (job == null)
                return;

            Settle(job);
            SendMessageToPC(player, DescribeForBuilder(job));
        }

        /// <summary>
        /// Compares the player's jobs with the character file they loaded (<see cref="CapitalConstructionRules.AtLogin"/>): a job whose craft
        /// debit the file predates is discarded, a claim or cancel the file holds is finished, and one it lacks is undone. Call it once at login.
        /// </summary>
        public static void RecoverAtLogin(uint player)
        {
            var playerId = GetObjectUUID(player);
            var loaded = Files.LoadedSequence(player);
            foreach (var job in GetJobs(playerId))
            {
                switch (CapitalConstructionRules.AtLogin(job, loaded))
                {
                    case ResearchJobFileState.StartNotInFile:
                        // No receipt: the hull never existed, so a deposit still settling against it comes back whole.
                        DB.Delete<CapitalConstructionJob>(job.Id);
                        Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - {PlayerName.GetAuditName(player)} had job {job.Id} ({job.HullName}) discarded: the character file (sequence {loaded}) predates its craft (sequence {job.StartSequence}); escrow {job.Escrow}.");
                        break;
                    case ResearchJobFileState.DeliveredInFile:
                        EndJob(job);
                        break;
                    case ResearchJobFileState.DeliveryNotInFile:
                        job.DeliverySequence = 0;
                        DB.Set(job);
                        Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - {PlayerName.GetAuditName(player)} had job {job.Id} ({job.HullName}) restored: the character file (sequence {loaded}) predates its claim or cancel.");
                        // A finished hull whose Shipyard was lost meanwhile cannot be claimed again: its deed goes to /overflow.
                        if (job.Status == CapitalConstructionStatus.Complete && !ShipyardExists(job.ShipyardBuildingId))
                        {
                            SendDeedToOverflow(job);
                            SendMessageToPC(player, ColorToken.Green($"The {job.HullName}'s Shipyard is gone: its deed is in your /overflow."));
                        }
                        break;
                }
            }
        }

        /// <summary>The builder's view of their job in one message.</summary>
        public static string DescribeForBuilder(CapitalConstructionJob job)
        {
            var droid = GetDroidPercent(job);
            var where = string.IsNullOrEmpty(job.ShipyardBuildingId) ? "with no Shipyard" : $"at the {job.StationName} Shipyard";
            var text = $"Capital construction: the {job.HullName} {where}, " +
                       $"{CapitalConstructionRules.FormatWorkDays(job.Progress)} of {CapitalConstructionRules.FormatWorkDays(job.RequiredProgress)} work-days done. " +
                       CapitalConstructionRules.DescribeStatus(job, droid) +
                       (job.Status == CapitalConstructionStatus.Complete ? string.Empty : $" Escrow: {job.Escrow:N0} credits.");
            return job.Status switch
            {
                CapitalConstructionStatus.Complete => ColorToken.Green(text),
                CapitalConstructionStatus.Building => ColorToken.Cyan(text),
                _ => ColorToken.Red(text),
            };
        }

        // Test servers

        /// <summary>
        /// Test servers: moves the player's job clock back <paramref name="days"/> days and settles it through the real rules. Returns what
        /// happened, for the caller.
        /// </summary>
        public static string ShiftForTest(uint player, int days)
        {
            var job = GetJob(GetObjectUUID(player));
            if (job == null)
                return "You have no Capital hull under construction.";

            Settle(job);
            if (!CapitalConstructionRules.ShiftBack(job, days))
                return $"Your {job.HullName} has no paid day in progress. {CapitalConstructionRules.DescribeStatus(job, GetDroidPercent(job))}";

            DB.Set(job);
            var result = Settle(job);
            Log.Write(LogGroup.Property, $"CAPITAL CONSTRUCTION - test command: {PlayerName.GetAuditName(player)} moved job {job.Id} back {days} day(s): {result.DaysWorked} worked, {result.DaysCharged} charged.");
            return $"Moved {days} day(s): {result.DaysWorked} worked, {result.DaysCharged} charged ({result.Charged:N0} credits). {DescribeForBuilder(job)}";
        }
    }
}
