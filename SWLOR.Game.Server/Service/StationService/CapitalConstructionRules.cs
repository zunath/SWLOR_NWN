using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.CraftService.Research;

namespace SWLOR.Game.Server.Service.StationService
{
    /// <summary>
    /// The rules of a Capital hull built at a station Shipyard (space revamp, capital construction; numbers in
    /// <see cref="StationTuning"/>, from tools/SpaceRevampBalance/stations.py). No engine calls, so tests run them directly.
    /// <list type="bullet">
    /// <item>A Standard hull needs 7 work-days of progress and an Advanced 10, counted in hundredths of a work-day.</item>
    /// <item>Days are UTC calendar days. A day is charged from the job's escrow when it starts and adds its progress when it ends, at
    /// the next UTC midnight: 100 plus the Shipyard droid's build speed percent read at its start, never more than the hull still
    /// needs. Each work-day of progress costs the hull's daily charge, so a day's charge is in proportion to the progress it adds
    /// and a droid shortens the calendar time but not the total.</item>
    /// <item>A day the escrow cannot pay pauses the job; the next deposit that covers a day starts one at once.</item>
    /// <item>Days count while the server is down and while the builder is offline: a job is brought up to now
    /// (<see cref="Advance"/>) whenever it is read.</item>
    /// </list>
    /// </summary>
    public static class CapitalConstructionRules
    {
        /// <summary>Progress is counted in hundredths of a work-day.</summary>
        public const int HundredthsPerWorkDay = 100;

        public static int WorkDays(bool advanced) =>
            advanced ? StationTuning.CapitalAdvancedWorkDays : StationTuning.CapitalStandardWorkDays;

        public static int DailyCharge(bool advanced) =>
            advanced ? StationTuning.CapitalAdvancedDailyCharge : StationTuning.CapitalStandardDailyCharge;

        /// <summary>The credits a whole build is charged: every work-day at the daily charge.</summary>
        public static long TotalCharge(bool advanced) => (long)WorkDays(advanced) * DailyCharge(advanced);

        /// <summary>
        /// Sets up a new job for a hull of the class: no progress, nothing in escrow, paused until a deposit covers a day. A job with no
        /// Shipyard (it was lost during the craft) starts unassigned.
        /// </summary>
        public static void Initialize(CapitalConstructionJob job, bool advanced, DateTime nowUtc)
        {
            job.Advanced = advanced;
            job.RequiredProgress = WorkDays(advanced) * HundredthsPerWorkDay;
            job.DailyCharge = DailyCharge(advanced);
            job.Progress = 0;
            job.Escrow = 0;
            job.DayCredit = 0;
            job.DayCharge = 0;
            job.TotalCharged = 0;
            job.StartedUtc = nowUtc;
            job.CompletedUtc = null;
            job.Status = string.IsNullOrEmpty(job.ShipyardBuildingId)
                ? CapitalConstructionStatus.Unassigned
                : CapitalConstructionStatus.Paused;
        }

        /// <summary>The progress a day that starts now adds: 100 plus the droid's percent, at most what the hull still needs.</summary>
        public static int DayCredit(CapitalConstructionJob job, int droidPercent) =>
            Math.Max(0, Math.Min(HundredthsPerWorkDay + Math.Max(0, droidPercent), job.RequiredProgress - job.Progress));

        /// <summary>The credits <paramref name="credit"/> hundredths of a work-day cost at the daily charge.</summary>
        public static long ChargeFor(int dailyCharge, int credit) => (long)dailyCharge * credit / HundredthsPerWorkDay;

        /// <summary>The progress no paid day covers yet: what is left after the days done and the day in progress.</summary>
        public static int UnpaidProgress(CapitalConstructionJob job) =>
            Math.Max(0, job.RequiredProgress - job.Progress - (job.Status == CapitalConstructionStatus.Building ? job.DayCredit : 0));

        /// <summary>The credits the hull's unpaid progress will still be charged.</summary>
        public static long RemainingCharge(CapitalConstructionJob job) =>
            job.Status == CapitalConstructionStatus.Complete ? 0 : ChargeFor(job.DailyCharge, UnpaidProgress(job));

        /// <summary>The most anyone may deposit now: the remaining charge less what the escrow already holds.</summary>
        public static long StillNeeded(CapitalConstructionJob job) => Math.Max(0, RemainingCharge(job) - job.Escrow);

        /// <summary>
        /// Brings the job up to <paramref name="nowUtc"/>, one UTC day at a time: each paid day that has ended adds its progress, the hull
        /// completes once it has every work-day, and each next day is charged from the escrow as it starts, or the job pauses. A paused
        /// job starts a day today once the escrow covers one. <paramref name="droidPercent"/> is the Shipyard droid's build speed now,
        /// which is the speed of every day this call starts (droid changes settle the job first).
        /// </summary>
        public static CapitalConstructionAdvance Advance(CapitalConstructionJob job, DateTime nowUtc, int droidPercent)
        {
            var result = new CapitalConstructionAdvance();
            var today = nowUtc.Date;

            while (true)
            {
                if (job.Status == CapitalConstructionStatus.Building)
                {
                    var dayEnd = job.DayStartedUtc.Date.AddDays(1);
                    if (dayEnd > today)
                        break;

                    job.Progress += job.DayCredit;
                    job.DayCredit = 0;
                    job.DayCharge = 0;
                    result.DaysWorked++;

                    if (job.Progress >= job.RequiredProgress)
                    {
                        job.Progress = job.RequiredProgress;
                        job.Status = CapitalConstructionStatus.Complete;
                        job.CompletedUtc = DateTime.SpecifyKind(dayEnd, DateTimeKind.Utc);
                        result.Completed = true;
                        break;
                    }

                    if (!TryStartDay(job, dayEnd, droidPercent, result))
                    {
                        job.Status = CapitalConstructionStatus.Paused;
                        result.Paused = true;
                        break;
                    }

                    continue;
                }

                if (job.Status == CapitalConstructionStatus.Paused)
                {
                    if (!TryStartDay(job, today, droidPercent, result))
                        break;

                    continue;
                }

                // Complete and unassigned jobs do not move.
                break;
            }

            return result;
        }

        /// <summary>Charges the escrow for a day that starts on <paramref name="day"/>, when it holds the day's charge.</summary>
        private static bool TryStartDay(CapitalConstructionJob job, DateTime day, int droidPercent, CapitalConstructionAdvance result)
        {
            var credit = DayCredit(job, droidPercent);
            var charge = ChargeFor(job.DailyCharge, credit);
            if (credit <= 0 || job.Escrow < charge)
                return false;

            job.Escrow -= charge;
            job.TotalCharged += charge;
            job.DayStartedUtc = DateTime.SpecifyKind(day.Date, DateTimeKind.Utc);
            job.DayCredit = credit;
            job.DayCharge = charge;
            job.Status = CapitalConstructionStatus.Building;
            result.DaysCharged++;
            result.Charged += charge;
            return true;
        }

        /// <summary>
        /// Why <paramref name="amount"/> cannot be deposited now, or an empty string. <paramref name="inFlight"/> is what the depositor has
        /// already deposited that the escrow has not taken yet.
        /// </summary>
        public static string GetDepositProblem(CapitalConstructionJob job, long amount, long inFlight, long gold)
        {
            if (job == null || job.DeliverySequence > 0)
                return "That construction no longer exists.";
            if (job.Status == CapitalConstructionStatus.Complete)
                return "That hull is finished and needs no more credits.";
            if (amount <= 0)
                return "Enter how many credits to deposit.";

            var needed = StillNeeded(job) - Math.Max(0, inFlight);
            if (needed <= 0)
                return "The escrow already holds everything this hull still needs.";
            if (amount > needed)
                return $"This hull needs at most {needed:N0} more credits.";
            if (gold < amount)
                return "You do not have that many credits.";

            return string.Empty;
        }

        /// <summary>
        /// Adds a deposit to the escrow once (a deposit id already credited adds nothing) and brings the job up to now, so a paused job
        /// starts a day when the escrow now covers one. The escrow never takes more than the hull still needs: what is over that (two
        /// deposits made at the same moment, or one for a hull that finished meanwhile) is returned in <paramref name="excess"/> for the
        /// depositor. Returns false when the deposit was already credited; <paramref name="excess"/> is then what that credit returned.
        /// </summary>
        public static bool CreditDeposit(CapitalConstructionJob job, string depositId, long amount, DateTime nowUtc, int droidPercent, out long excess)
        {
            job.CreditedDeposits ??= new();
            if (job.CreditedDeposits.TryGetValue(depositId, out excess))
                return false;

            Advance(job, nowUtc, droidPercent);
            amount = Math.Max(0, amount);
            var taken = Math.Min(amount, StillNeeded(job));
            excess = amount - taken;
            job.CreditedDeposits[depositId] = excess;
            job.Escrow += taken;
            Advance(job, nowUtc, droidPercent);
            return true;
        }

        /// <summary>
        /// The job's Shipyard is gone (retrieved, or its station lost): the day in progress is not worked and its charge goes back to the
        /// escrow, and the job waits, unassigned, until its builder resumes it at another Shipyard. Bring it up to the moment of the loss
        /// (<see cref="Advance"/>) first. A finished hull is not unassigned: its deed goes to its builder instead.
        /// </summary>
        public static void Unassign(CapitalConstructionJob job)
        {
            if (job.Status == CapitalConstructionStatus.Complete)
                return;

            if (job.Status == CapitalConstructionStatus.Building)
            {
                job.Escrow += job.DayCharge;
                job.TotalCharged -= job.DayCharge;
            }

            job.DayCredit = 0;
            job.DayCharge = 0;
            job.ShipyardBuildingId = string.Empty;
            job.Status = CapitalConstructionStatus.Unassigned;
        }

        /// <summary>
        /// Moves an unassigned job to the Shipyard its builder stands at, with no second fee, and starts a day when the escrow covers one.
        /// Returns false when the job is not unassigned.
        /// </summary>
        public static bool Resume(CapitalConstructionJob job, string buildingId, string stationId, string stationName, DateTime nowUtc, int droidPercent)
        {
            if (job.Status != CapitalConstructionStatus.Unassigned || string.IsNullOrEmpty(buildingId))
                return false;

            job.ShipyardBuildingId = buildingId;
            job.StationId = stationId ?? string.Empty;
            job.StationName = stationName ?? string.Empty;
            job.Status = CapitalConstructionStatus.Paused;
            Advance(job, nowUtc, droidPercent);
            return true;
        }

        /// <summary>
        /// Test servers: moves the job's clock back <paramref name="days"/> days, so the next <see cref="Advance"/> works the days through
        /// the real rules. A paused, finished or unassigned job has no clock to move.
        /// </summary>
        public static bool ShiftBack(CapitalConstructionJob job, int days)
        {
            if (days <= 0 || job.Status != CapitalConstructionStatus.Building)
                return false;

            job.DayStartedUtc = job.DayStartedUtc.AddDays(-days);
            job.StartedUtc = job.StartedUtc.AddDays(-days);
            return true;
        }

        /// <summary>
        /// Compares the job with the character file sequence the builder loaded: a file below the craft's debit still holds the materials,
        /// so the job is discarded; a claim or cancel whose hand-back the file holds is finished, and one it lacks is undone.
        /// </summary>
        public static ResearchJobFileState AtLogin(CapitalConstructionJob job, int loadedSequence)
        {
            if (job.StartSequence > loadedSequence)
                return ResearchJobFileState.StartNotInFile;

            if (job.DeliverySequence <= 0)
                return ResearchJobFileState.Current;

            return loadedSequence >= job.DeliverySequence
                ? ResearchJobFileState.DeliveredInFile
                : ResearchJobFileState.DeliveryNotInFile;
        }

        private const string DeedNamePrefix = "Ship Deed: ";

        /// <summary>The hull's name for construction messages: its deed recipe's name without the "Ship Deed: " prefix.</summary>
        public static string HullName(string deedName)
        {
            var name = deedName ?? string.Empty;
            return name.StartsWith(DeedNamePrefix, StringComparison.Ordinal) ? name.Substring(DeedNamePrefix.Length) : name;
        }

        /// <summary>Hundredths of a work-day as work-days, with two decimals.</summary>
        public static string FormatWorkDays(int hundredths) => (hundredths / (double)HundredthsPerWorkDay).ToString("0.00");

        /// <summary>The paid days still to come at <paramref name="droidPercent"/>, the day in progress included.</summary>
        public static int DaysLeft(CapitalConstructionJob job, int droidPercent)
        {
            if (job.Status == CapitalConstructionStatus.Complete)
                return 0;

            var perDay = HundredthsPerWorkDay + Math.Max(0, droidPercent);
            var unpaid = UnpaidProgress(job);
            var days = (unpaid + perDay - 1) / perDay;
            return days + (job.Status == CapitalConstructionStatus.Building ? 1 : 0);
        }

        /// <summary>The credits the next day to start would be charged at <paramref name="droidPercent"/>.</summary>
        public static long NextDayCharge(CapitalConstructionJob job, int droidPercent) =>
            ChargeFor(job.DailyCharge, Math.Max(0, Math.Min(HundredthsPerWorkDay + Math.Max(0, droidPercent), UnpaidProgress(job))));

        /// <summary>The job's state in a sentence, for the console and the login message.</summary>
        public static string DescribeStatus(CapitalConstructionJob job, int droidPercent)
        {
            return job.Status switch
            {
                CapitalConstructionStatus.Building => "Building: today's work is paid.",
                CapitalConstructionStatus.Paused => $"Paused: the next day's work costs {NextDayCharge(job, droidPercent):N0} credits and the escrow holds {job.Escrow:N0}.",
                CapitalConstructionStatus.Complete => "Complete: the deed is ready to claim.",
                CapitalConstructionStatus.Unassigned => "Unassigned: its Shipyard was lost. Its builder can resume it at any Shipyard that admits them.",
                _ => "Unknown.",
            };
        }
    }
}
