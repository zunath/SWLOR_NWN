namespace SWLOR.Game.Server.Service.StationService
{
    /// <summary>What bringing a Capital construction job up to now changed (<see cref="CapitalConstructionRules.Advance"/>).</summary>
    public class CapitalConstructionAdvance
    {
        /// <summary>Paid days that ended and added their progress.</summary>
        public int DaysWorked { get; set; }

        /// <summary>Days that started and were charged from the escrow.</summary>
        public int DaysCharged { get; set; }

        /// <summary>The credits those days took from the escrow.</summary>
        public long Charged { get; set; }

        /// <summary>A day could not be paid, so the job paused.</summary>
        public bool Paused { get; set; }

        /// <summary>The last work-day ended: the deed is ready to claim.</summary>
        public bool Completed { get; set; }

        /// <summary>True when anything on the job changed and it needs saving.</summary>
        public bool Changed => DaysWorked > 0 || DaysCharged > 0 || Paused || Completed;
    }
}
