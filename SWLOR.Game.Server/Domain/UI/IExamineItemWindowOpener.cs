namespace SWLOR.Game.Server.Domain.UI
{
    /// <summary>
    /// Opens the item examine window. The window's view model is content, so the GUI service reaches it through this port.
    /// </summary>
    public interface IExamineItemWindowOpener
    {
        /// <summary>
        /// Replaces the native item examine panel for <paramref name="viewer"/> with the SWLOR examine window for <paramref name="item"/>.
        /// </summary>
        void ShowExamineWindow(uint viewer, uint item);
    }
}
