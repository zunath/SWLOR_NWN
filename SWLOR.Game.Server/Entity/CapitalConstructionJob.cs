using System.Collections.Generic;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.StationService;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// A Capital hull under construction at a station Shipyard (space revamp, capital construction). The Capital deed's craft
    /// finished it, with its traits, enhancements and blueprint bonuses, and it waits here serialized while the hull is built:
    /// each UTC day paid from the job's escrow adds a work-day of progress (plus the Shipyard droid's percent), and the builder
    /// claims the deed once every work-day is done. Rules: <see cref="CapitalConstructionRules"/>; the engine side:
    /// <c>CapitalConstruction</c>.
    /// </summary>
    public class CapitalConstructionJob : EntityBase
    {
        /// <summary>The builder: the character whose craft started the job. One job per character.</summary>
        [Indexed]
        public string PlayerId { get; set; }

        /// <summary>The Shipyard building (a structure property) the hull is built at; empty while <see cref="CapitalConstructionStatus.Unassigned"/>.</summary>
        [Indexed]
        public string ShipyardBuildingId { get; set; } = string.Empty;

        /// <summary>The station of the Shipyard, for messages after it is gone.</summary>
        public string StationId { get; set; } = string.Empty;

        public string StationName { get; set; } = string.Empty;

        public string BuilderName { get; set; } = string.Empty;

        public RecipeType Recipe { get; set; }

        /// <summary>The hull's name, as the deed recipe gives it.</summary>
        public string HullName { get; set; } = string.Empty;

        /// <summary>An Advanced hull: more work-days at a higher daily charge.</summary>
        public bool Advanced { get; set; }

        /// <summary>The finished deed, as <c>ObjectPlugin.Serialize</c> writes it.</summary>
        public string SerializedDeed { get; set; } = string.Empty;

        /// <summary>The progress the hull needs, in hundredths of a work-day.</summary>
        public int RequiredProgress { get; set; }

        /// <summary>The credits one work-day of progress is charged.</summary>
        public int DailyCharge { get; set; }

        /// <summary>The progress of the days already done, in hundredths of a work-day. The day in progress adds <see cref="DayCredit"/> when it ends.</summary>
        public int Progress { get; set; }

        public CapitalConstructionStatus Status { get; set; }

        /// <summary>Credits deposited and not yet charged. They are refunded to the builder on a cancel or a claim.</summary>
        public long Escrow { get; set; }

        /// <summary>The UTC date the paid day in progress started; it ends at the next UTC midnight. Used while <see cref="CapitalConstructionStatus.Building"/>.</summary>
        public DateTime DayStartedUtc { get; set; }

        /// <summary>The progress the day in progress adds when it ends: 100 plus the droid's percent when it started, less at the end.</summary>
        public int DayCredit { get; set; }

        /// <summary>The credits the day in progress took from the escrow. A lost Shipyard returns them to the escrow.</summary>
        public long DayCharge { get; set; }

        /// <summary>Every credit charged so far, the day in progress included.</summary>
        public long TotalCharged { get; set; }

        public DateTime StartedUtc { get; set; }

        /// <summary>When the last work-day ended, or null while the hull is unfinished.</summary>
        public DateTime? CompletedUtc { get; set; }

        /// <summary>
        /// The craft file sequence of the craft's debit (its components, enhancements, blueprint charge and fee). A character file below it
        /// still holds them, so a login with that file discards the job.
        /// </summary>
        public int StartSequence { get; set; }

        /// <summary>
        /// The XP the deed's craft earned, saved with the job so a stop before the save that ends the craft still grants it, once
        /// (<c>CraftSessionLifecycle</c> ends such a session from the job).
        /// </summary>
        public int SuccessXp { get; set; }

        /// <summary>The craft file sequence of the claim or cancel that hands the deed or the escrow to the builder; 0 until one is made.</summary>
        public int DeliverySequence { get; set; }

        /// <summary>
        /// The deposits already added to <see cref="Escrow"/>, each with the credits the escrow did not need and returned to its depositor,
        /// so a retry after a stop never adds one twice and still knows what to return.
        /// </summary>
        public Dictionary<string, long> CreditedDeposits { get; set; } = new();
    }
}
