namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// What the performance windows service asks of the watching window's view model.
    /// </summary>
    public interface IPerformanceWatchingWindow
    {
        /// <summary>
        /// Shows <paramref name="view"/> in the open watching window.
        /// </summary>
        void ShowView(PerformanceWatchView view);
    }
}
