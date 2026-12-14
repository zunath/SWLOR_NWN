namespace SWLOR.Toolset.Shell.Views
{
    /// <summary>
    /// Decides whether the Output panel should keep following new lines. It follows until the user
    /// scrolls up to read, and resumes when they scroll back to the bottom. Only the offset moving
    /// counts as the user scrolling: growth of the list (the extent changing) and resizing the panel
    /// (the viewport changing) never do, so neither a burst of lines nor a resize stops following.
    /// When lines arrive in the same layout pass as a scroll, a move up away from the end still
    /// stops following.
    /// </summary>
    public sealed class OutputFollowState
    {
        /// <summary>Distance from the end, in pixels, still treated as "at the bottom".</summary>
        public const double BottomTolerance = 2;

        public bool IsFollowing { get; private set; } = true;

        /// <summary>
        /// Records a scroll-viewer change. <paramref name="extentDelta"/> is how much the content size
        /// changed and <paramref name="offsetDelta"/> how far the scroll position moved (negative is up).
        /// </summary>
        public void OnScrollChanged(double offset, double extent, double viewport, double extentDelta, double offsetDelta)
        {
            if (offsetDelta == 0)
                return;

            var atBottom = offset + viewport >= extent - BottomTolerance;
            if (extentDelta == 0 || atBottom)
                IsFollowing = atBottom;
            else if (offsetDelta < 0)
                IsFollowing = false;
        }
    }
}
