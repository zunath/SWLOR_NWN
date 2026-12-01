using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// What the extra hotbars window service asks of an extra hotbar window's view model: placing the bar when bars are
    /// locked, unlocked and when the screen changes.
    /// </summary>
    public interface IExtraHotbarWindow : IGuiViewModel
    {
        /// <summary>
        /// Drops the title bar so the bar is saved where its slots sit when locked.
        /// </summary>
        void ApplyLockedGeometry();

        /// <summary>
        /// Moves the bar off the bars numbered below it, which stay where they are.
        /// </summary>
        void KeepClearOfLowerBars();

        /// <summary>
        /// Moves the bar off the bars numbered below it after a screen change, keeping the spot the player chose.
        /// </summary>
        void KeepClearOfLowerBarsAfterScreenChange();

        /// <summary>
        /// True when the game window or UI scale changed since the bar's spot was worked out.
        /// </summary>
        bool HasScreenChanged();

        /// <summary>
        /// Moves the bar with the screen edges it sits nearest after a screen change.
        /// </summary>
        void FollowScreen();
    }
}
