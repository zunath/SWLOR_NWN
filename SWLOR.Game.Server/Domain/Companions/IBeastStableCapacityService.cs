namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// How many beasts a player may own. Static callers reach the container's instance of this interface through
    /// <c>GameServices.BeastStableCapacity</c>.
    /// </summary>
    public interface IBeastStableCapacityService
    {
        /// <summary>The number of beasts this player may own, counting the active beast.</summary>
        int GetCapacity(uint player);
    }
}
