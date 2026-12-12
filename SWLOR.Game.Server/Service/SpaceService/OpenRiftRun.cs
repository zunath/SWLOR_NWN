namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// A Rift Run whose key is saved as spent and that has not been cleared or failed yet, saved so a restart or crash that
    /// empties the pocket gives the key back (<see cref="RiftRunRules.RefundInterruptedRuns"/>).
    /// </summary>
    public class OpenRiftRun
    {
        /// <summary>The run's id (<see cref="RiftRun.Id"/>).</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The persistent id of the player whose key opened the pocket.</summary>
        public string KeyUserId { get; set; } = string.Empty;

        /// <summary>The spent key's resref, which a refund gives back.</summary>
        public string KeyResref { get; set; } = string.Empty;

        /// <summary>The spent key's name, for the refund message.</summary>
        public string KeyName { get; set; } = string.Empty;

        /// <summary>When the pocket opened.</summary>
        public DateTime OpenedAt { get; set; }
    }
}
