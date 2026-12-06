namespace SWLOR.Toolset.Shell.Views
{
    /// <summary>
    /// Decides whether the Output panel should keep following new lines. It follows until the user
    /// scrolls up to read, and resumes when they scroll back to the bottom. Growth of the list
    /// (the extent changing) never counts as the user scrolling, so a burst of lines cannot make the
    /// panel stop following by itself.
    /// </summary>
    public sealed class OutputFollowState
    {
        /// <summary>Distance from the end, in pixels, still treated as "at the bottom".</summary>
        public const double BottomTolerance = 2;

        public bool IsFollowing { get; private set; } = true;

        /// <summary>Records a scroll-viewer change. <paramref name="extentChanged"/> is true when the content size changed.</summary>
        public void OnScrollChanged(double offset, double extent, double viewport, bool extentChanged)
        {
            if (extentChanged)
                return;

            IsFollowing = offset + viewport >= extent - BottomTolerance;
        }
    }
}
