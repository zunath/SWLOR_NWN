namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// Credits a player deposited toward a Capital hull under construction (<see cref="CapitalConstructionJob"/>) that its escrow has not
    /// taken yet. The credits leave the player at once, but the character file holds the payment only from <see cref="Sequence"/> on, so
    /// the escrow takes them once a file holds it; a crash that rolls the credits back drops the deposit at the next login.
    /// </summary>
    public class PendingConstructionDeposit
    {
        /// <summary>The deposit's id; the job records it once credited (<see cref="CapitalConstructionJob.CreditedDeposits"/>).</summary>
        public string Id { get; set; }

        public string JobId { get; set; }

        public int Amount { get; set; }

        /// <summary>The craft file sequence the credits left the player at. A character file whose sequence is at least this holds the payment.</summary>
        public int Sequence { get; set; }

        /// <summary>Credits of the deposit given back to the player: what its hull did not need, or all of it when its job was gone.</summary>
        public int Refund { get; set; }

        /// <summary>
        /// The craft file sequence <see cref="Refund"/> was given at; 0 while the deposit is not credited. The record stays until a character
        /// file holds the refund, so a stop before that file gives it again at the next login.
        /// </summary>
        public int RefundSequence { get; set; }
    }
}
