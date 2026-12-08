namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// The conversation window. The window, its payload and its view model are content, so the conversation service reaches
    /// them through this port, which the conversation window content answers.
    /// </summary>
    public interface IConversationWindow
    {
        /// <summary>The session the conversation window open on <paramref name="player"/>'s screen shows, or null.</summary>
        IConversationSession FindOpenSession(uint player);

        /// <summary>
        /// Opens the conversation window for <paramref name="player"/> on <paramref name="session"/>, tethered to
        /// <paramref name="tetherObject"/> and shown on <paramref name="uiTarget"/>.
        /// </summary>
        void Open(uint player, IConversationSession session, uint tetherObject, uint uiTarget);

        /// <summary>Closes the conversation window <paramref name="player"/> has open on <paramref name="uiTarget"/>.</summary>
        void Close(uint player, uint uiTarget);

        /// <summary>Takes the conversation window off <paramref name="player"/>'s screen without ending its session.</summary>
        void DetachForReload(uint player);
    }
}
