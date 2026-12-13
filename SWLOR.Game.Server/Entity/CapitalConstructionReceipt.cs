using System.Collections.Generic;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// The deposits an ended Capital construction job (<see cref="CapitalConstructionJob"/>, claimed, cancelled or sent to overflow)
    /// had credited whose depositors' records still held them when it ended (a stop between the two saves, or a refund awaiting its
    /// character file). Its id comes from the job's (<see cref="KeyFor"/>). Such a deposit gets back only what the escrow did not take,
    /// never the whole deposit again, and the receipt is deleted once no deposit is left on it.
    /// </summary>
    public class CapitalConstructionReceipt : EntityBase
    {
        /// <summary>The receipt's id for a job's id; entities share one key space, so it cannot be the job's id itself.</summary>
        public static string KeyFor(string jobId) => "capital-receipt:" + jobId;

        /// <summary>Each credited deposit's id with the credits the escrow did not need and returned to its depositor.</summary>
        public Dictionary<string, long> CreditedDeposits { get; set; } = new();
    }
}
