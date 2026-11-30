namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// The band music a listener hears: which band covers each area, and which song each player in an area should be
    /// sent. The audience service implements it; the watching services reach it through
    /// <see cref="IPerformanceWatchingService"/> so the two do not depend on each other.
    /// </summary>
    public interface IPerformanceBandMusic
    {
        /// <summary>Rebuilds the bands of the area from the live sessions.</summary>
        void RebuildAreaBands(uint area);

        /// <summary>Sends the player the song of the band they should hear, or hands back their own music.</summary>
        void UpdateBandMusic(uint player);
    }
}
