namespace SWLOR.Game.Server.Service.StationService
{
    /// <summary>Where a Capital hull under construction at a station Shipyard stands (<see cref="Entity.CapitalConstructionJob"/>).</summary>
    public enum CapitalConstructionStatus
    {
        Invalid = 0,

        /// <summary>No day is paid: the escrow holds less than the next day's charge. A deposit that covers a day starts one.</summary>
        Paused = 1,

        /// <summary>A day is paid and in progress; it adds its progress at the next UTC midnight.</summary>
        Building = 2,

        /// <summary>Every work-day is done: the deed waits for its builder to claim it at the Shipyard.</summary>
        Complete = 3,

        /// <summary>The Shipyard or its station was lost: paused until the builder resumes it at a Shipyard that admits them.</summary>
        Unassigned = 4,
    }
}
