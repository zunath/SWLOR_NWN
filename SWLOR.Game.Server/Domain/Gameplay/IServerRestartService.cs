namespace SWLOR.Game.Server.Domain.Gameplay
{
    /// <summary>
    /// The player side of a planned server restart. Static callers reach the container's instance of this interface through
    /// <c>GameServices.ServerRestart</c>.
    /// </summary>
    public interface IServerRestartService
    {
        /// <summary>
        /// True from the moment a planned restart starts booting players until the server stops.
        /// </summary>
        bool IsRestarting { get; }

        /// <summary>
        /// Starts a planned restart: saves the stances that survive it, then exports and boots every player with a message.
        /// </summary>
        /// <param name="message">What the booted players are told.</param>
        void BootAllPlayers(string message);
    }
}
