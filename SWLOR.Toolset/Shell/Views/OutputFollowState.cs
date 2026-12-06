namespace SWLOR.Toolset.Shell.Views
{
    /// <summary>
    /// Decides whether the Output panel should keep following new lines. It follows until the user
    /// scrolls up to read, and resumes when they scroll back to the bottom. Only the offset moving
    /// counts as the user scrolling: growth of the list (the extent changing) and resizing the panel
    /// (the viewport changing) never do, so neither a burst of lines nor a resize stops following.
    /// </summary>
    public sealed class OutputFollowState
    {
        /// <summary>Distance from the end, in pixels, still treated as "at the bottom".</summary>
        public const double BottomTolerance = 2;

        public bool IsFollowing { get; private set; } = true;

        /// <summary>
        /// Records a scroll-viewer change. <paramref name="extentChanged"/> is true when the content
        /// size changed, <paramref name="offsetChanged"/> when the scroll position moved.
        /// </summary>
        public void OnScrollChanged(double offset, double extent, double viewport, bool extentChanged, bool offsetChanged)
        {
            if (extentChanged || !offsetChanged)
                return;

            IsFollowing = offset + viewport >= extent - BottomTolerance;
        }
    }
}
